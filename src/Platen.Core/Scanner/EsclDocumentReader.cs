using System.Buffers;
using System.Diagnostics;
using System.Net;
using SkiaSharp;

namespace Platen.Core.Scanner;

public sealed record DocumentTransferDeadlines(
    TimeSpan FirstByteTimeout,
    TimeSpan InactivityTimeout,
    TimeSpan EoiGracePeriod,
    TimeSpan OverallSheetTimeout) {

    public static DocumentTransferDeadlines ForDpi(int dpi) {
        var firstByte = dpi switch {
            >= 1200 => TimeSpan.FromSeconds(240),
            >= 600 => TimeSpan.FromSeconds(120),
            _ => TimeSpan.FromSeconds(60)
        };

        var overall = dpi switch {
            >= 1200 => TimeSpan.FromMinutes(6),
            >= 600 => TimeSpan.FromMinutes(4),
            _ => TimeSpan.FromMinutes(3)
        };

        return new DocumentTransferDeadlines(
            FirstByteTimeout: firstByte,
            InactivityTimeout: TimeSpan.FromSeconds(15),
            EoiGracePeriod: TimeSpan.FromSeconds(3),
            OverallSheetTimeout: overall);
    }
}

public sealed class EsclDocumentReader {
    private const int BufferSize = 64 * 1024;
    private const int MaxSheetBytes = 96 * 1024 * 1024;

    private readonly HttpClient httpClient;
    private readonly ScannerDiagnosticLog log;

    public EsclDocumentReader(HttpClient httpClient, ScannerDiagnosticLog log) {
        this.httpClient = httpClient;
        this.log = log;
    }

    public async Task<byte[]?> FetchNextDocumentAsync(
        Uri nextDocUri,
        int dpi,
        int sheetNumber,
        bool isFeeder,
        Action<string>? onProgress,
        CancellationToken cancellationToken,
        DocumentTransferDeadlines? customDeadlines = null) {

        var deadlines = customDeadlines ?? DocumentTransferDeadlines.ForDpi(dpi);
        var sheetClock = Stopwatch.StartNew();

        for (var attempt = 0; attempt < 15; attempt++) {
            cancellationToken.ThrowIfCancellationRequested();

            var remainingOverall = deadlines.OverallSheetTimeout - sheetClock.Elapsed;
            if (remainingOverall <= TimeSpan.Zero) {
                throw new TimeoutException("Scanner timed out waiting for the next page.");
            }

            var headerBudget = MinDuration(deadlines.FirstByteTimeout, remainingOverall);
            using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            headerCts.CancelAfter(headerBudget);

            using var request = new HttpRequestMessage(HttpMethod.Get, nextDocUri);
            request.Headers.ConnectionClose = true;

            HttpResponseMessage response;
            try {
                response = await httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, headerCts.Token)
                    .ConfigureAwait(false);
            } catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) {
                log.Write("Transfer", $"Headers timed out after {sheetClock.Elapsed.TotalSeconds:0.1}s on {nextDocUri}");
                throw new TimeoutException("Scanner did not start sending the image in time. Check the scanner display and Wi-Fi signal.");
            }

            using (response) {
                if (response.StatusCode == HttpStatusCode.NotFound) {
                    log.Write("Transfer", $"404 NotFound (end of job) on {nextDocUri}");
                    return null;
                }

                if (response.StatusCode == HttpStatusCode.Gone) {
                    log.Write("Transfer", $"410 Gone on {nextDocUri}");
                    throw new InvalidOperationException("Scan job ended on the scanner before transfer completed.");
                }

                if (response.StatusCode == HttpStatusCode.ServiceUnavailable) {
                    var delayMs = ComputeRetryAfterDelayMs(response.Headers.RetryAfter);
                    log.Write("Transfer", $"503 Busy (attempt {attempt + 1}), waiting {delayMs}ms");
                    onProgress?.Invoke(isFeeder ? $"Waiting for sheet {sheetNumber}" : "Waiting for scanner");
                    await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                return await StreamResponseBodyAsync(response, sheetClock, deadlines, sheetNumber, isFeeder, onProgress, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        throw new TimeoutException("Scanner stayed busy while transferring the next page.");
    }

    public static void ValidateDecodedImage(byte[] bytes) {
        if (bytes.Length < 64) {
            throw new InvalidOperationException("Scanner returned an incomplete image.");
        }

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data)
            ?? throw new InvalidOperationException("Scanner returned unreadable image data.");

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > 180_000_000) {
            throw new InvalidOperationException("Scanner returned an image with invalid dimensions.");
        }

        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());

        if (result != SKCodecResult.Success) {
            throw new InvalidOperationException($"Scanner image transfer was truncated ({result}).");
        }
    }

    private async Task<byte[]> StreamResponseBodyAsync(
        HttpResponseMessage response,
        Stopwatch sheetClock,
        DocumentTransferDeadlines deadlines,
        int sheetNumber,
        bool isFeeder,
        Action<string>? onProgress,
        CancellationToken cancellationToken) {

        var expectedLength = response.Content.Headers.ContentLength;
        var transferEncoding = response.Headers.TransferEncodingChunked == true ? "chunked" : "direct";
        log.Write("Transfer", $"200 OK headers in {sheetClock.Elapsed.TotalSeconds:0.1}s, len={expectedLength?.ToString() ?? "unknown"}, encoding={transferEncoding}");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var output = new MemoryStream(expectedLength is > 0 and <= MaxSheetBytes ? (int)expectedLength.Value : 128 * 1024);

        var jpegTracker = new JpegCompletionTracker();
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        var lastProgressReport = Stopwatch.StartNew();
        var receivedAnyBytes = false;

        try {
            while (true) {
                var remainingOverall = deadlines.OverallSheetTimeout - sheetClock.Elapsed;
                if (remainingOverall <= TimeSpan.Zero) {
                    return HandleStalledStream(output, jpegTracker, expectedLength, "Overall sheet timeout reached");
                }

                var (read, recovered) = await ReadNextChunkAsync(
                    stream,
                    buffer,
                    output,
                    jpegTracker,
                    expectedLength,
                    receivedAnyBytes,
                    deadlines,
                    remainingOverall,
                    cancellationToken).ConfigureAwait(false);

                if (recovered is not null) {
                    return recovered;
                }

                if (read == 0) {
                    break;
                }

                receivedAnyBytes = true;
                if (output.Length + read > MaxSheetBytes) {
                    throw new InvalidOperationException("Scanner image exceeded maximum supported size.");
                }

                output.Write(buffer, 0, read);
                jpegTracker.Feed(buffer.AsSpan(0, read));
                ReportTransferProgress(lastProgressReport, output.Length, jpegTracker.IsComplete, isFeeder, sheetNumber, onProgress);
            }
        } finally {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        var bytes = output.ToArray();
        log.Write("Transfer", $"Transfer finished cleanly: {bytes.Length} bytes in {sheetClock.Elapsed.TotalSeconds:0.1}s");

        if (expectedLength.HasValue && bytes.LongLength != expectedLength.Value) {
            throw new InvalidOperationException("Scanner image transfer was truncated before completion.");
        }

        ValidateDecodedImage(bytes);
        return bytes;
    }

    private async Task<(int BytesRead, byte[]? RecoveredBytes)> ReadNextChunkAsync(
        Stream stream,
        byte[] buffer,
        MemoryStream output,
        JpegCompletionTracker jpegTracker,
        long? expectedLength,
        bool receivedAnyBytes,
        DocumentTransferDeadlines deadlines,
        TimeSpan remainingOverall,
        CancellationToken cancellationToken) {

        var readWindow = jpegTracker.IsComplete
            ? deadlines.EoiGracePeriod
            : (receivedAnyBytes ? deadlines.InactivityTimeout : deadlines.FirstByteTimeout);

        var stepTimeout = MinDuration(readWindow, remainingOverall);
        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        readCts.CancelAfter(stepTimeout);

        try {
            var read = await stream.ReadAsync(buffer.AsMemory(0, BufferSize), readCts.Token).ConfigureAwait(false);
            return (read, null);
        } catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) {
            var reason = jpegTracker.IsComplete
                ? "EOF did not arrive after JPEG EOI"
                : (receivedAnyBytes ? $"No bytes received for {deadlines.InactivityTimeout.TotalSeconds:0}s" : "Timed out waiting for first image byte");
            return (0, HandleStalledStream(output, jpegTracker, expectedLength, reason));
        } catch (IOException ex) when (jpegTracker.IsComplete && CanRecoverCompleteJpeg(output, expectedLength)) {
            var recovered = output.ToArray();
            ValidateDecodedImage(recovered);
            log.Write("Transfer", $"Recovered complete JPEG ({recovered.Length} bytes) after transport close: {ex.Message}");
            return (0, recovered);
        }
    }

    private static void ReportTransferProgress(
        Stopwatch lastProgressReport,
        long bytesReceived,
        bool jpegComplete,
        bool isFeeder,
        int sheetNumber,
        Action<string>? onProgress) {

        if (lastProgressReport.ElapsedMilliseconds < 250 && !jpegComplete) {
            return;
        }

        lastProgressReport.Restart();
        var kb = bytesReceived / 1024;
        var prefix = isFeeder ? $"Receiving sheet {sheetNumber}" : "Receiving image";
        onProgress?.Invoke(kb > 0 ? $"{prefix} ({kb} KB)" : prefix);
    }

    private byte[] HandleStalledStream(
        MemoryStream output,
        JpegCompletionTracker jpegTracker,
        long? expectedLength,
        string reason) {

        log.Write("Transfer", $"Stream stalled ({reason}); received={output.Length} bytes, jpegComplete={jpegTracker.IsComplete}");

        if (jpegTracker.IsComplete && CanRecoverCompleteJpeg(output, expectedLength)) {
            var recovered = output.ToArray();
            ValidateDecodedImage(recovered);
            log.Write("Transfer", $"Recovered complete JPEG ({recovered.Length} bytes) after post-EOI stall.");
            return recovered;
        }

        throw new TimeoutException(
            $"Scanner stopped sending image data ({output.Length / 1024} KB received). Check Wi-Fi signal and try again.");
    }

    private static bool CanRecoverCompleteJpeg(MemoryStream output, long? expectedLength) {
        if (output.Length < 64) {
            return false;
        }

        if (expectedLength.HasValue && output.Length < expectedLength.Value - 16) {
            return false;
        }

        return true;
    }

    private static int ComputeRetryAfterDelayMs(System.Net.Http.Headers.RetryConditionHeaderValue? retryAfter) {
        if (retryAfter?.Delta is TimeSpan delta) {
            return (int)Math.Clamp(delta.TotalMilliseconds, 500, 10000);
        }

        if (retryAfter?.Date is DateTimeOffset targetDate) {
            var remaining = targetDate - DateTimeOffset.UtcNow;
            return (int)Math.Clamp(remaining.TotalMilliseconds, 500, 10000);
        }

        return 1200;
    }

    private static TimeSpan MinDuration(TimeSpan a, TimeSpan b) {
        return a <= b ? a : b;
    }
}
