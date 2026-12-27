using System.Net;
using System.Text;
using SkiaSharp;

namespace Platen.Core.Scanner;

public sealed class EsclScannerClient : IDisposable {
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan ScanCreateTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan SheetReadTimeout = TimeSpan.FromMinutes(4);

    private readonly HttpClient httpClient;
    private readonly ScannerDiscovery discovery;

    private string activeHost = string.Empty;
    private string displayName = "HP ENVY 7640";
    private string modelNumber = "E4W47A";
    private string firmwareVersion = string.Empty;
    private ScannerCapabilities? cachedCapabilities;

    public EsclScannerClient(HttpMessageHandler? handler = null) {
        var resolvedHandler = handler ?? new SocketsHttpHandler {
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromSeconds(30),
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(10),
            ConnectTimeout = TimeSpan.FromSeconds(5),
            AutomaticDecompression = DecompressionMethods.None
        };

        httpClient = new HttpClient(resolvedHandler, disposeHandler: handler is null) {
            Timeout = Timeout.InfiniteTimeSpan
        };

        discovery = new ScannerDiscovery();
    }

    public string ActiveHost => activeHost;

    public async Task<ScannerSnapshot> ConnectAndProbeAsync(
        string? configuredHost,
        bool forceRefreshCapabilities,
        CancellationToken cancellationToken) {

        var candidates = await discovery.DiscoverCandidatesAsync(configuredHost, cancellationToken).ConfigureAwait(false);

        if (candidates.Count == 0) {
            return BuildOfflineSnapshot(configuredHost ?? string.Empty, "No scanner found on the network. Enter the IP address in Settings.");
        }

        string? lastError = null;

        foreach (var candidate in candidates) {
            var probe = await TryProbeHostAsync(candidate, forceRefreshCapabilities, cancellationToken).ConfigureAwait(false);

            if (probe.Connected) {
                return probe;
            }

            lastError = probe.ErrorMessage;
        }

        return BuildOfflineSnapshot(
            candidates[0].Host,
            lastError ?? $"Scanner did not respond at {candidates[0].Host}. Check power and Wi-Fi, then try Reconnect.");
    }

    public async Task<bool> ClearSpecificJobAsync(string expectedHost, string jobUri, CancellationToken cancellationToken) {
        var host = string.IsNullOrWhiteSpace(expectedHost) ? activeHost : expectedHost;
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(jobUri)) {
            return false;
        }

        if (!TryResolveValidatedJobUri(host, jobUri, out var targetUri)) {
            return false;
        }

        var status = await GetStatusWithRetryAsync(host, cancellationToken).ConfigureAwait(false);
        var stillActive = status.ActiveJobs.Any(j =>
            TryResolveValidatedJobUri(host, j.JobUri, out var activeUri) &&
            Uri.Compare(activeUri, targetUri, UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0);

        if (!stillActive) {
            return false;
        }

        return await TryDeleteJobAsync(targetUri, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScannedSheet>> ScanAsync(
        ScanRequest request,
        Action<ScannedSheet>? onSheetScanned,
        Action<string>? onProgress,
        CancellationToken cancellationToken) {

        var jobHost = activeHost;
        if (string.IsNullOrWhiteSpace(jobHost)) {
            throw new InvalidOperationException("Scanner is not connected. Reconnect before scanning.");
        }

        onProgress?.Invoke("Checking scanner status");
        var status = await GetStatusWithRetryAsync(jobHost, cancellationToken).ConfigureAwait(false);

        if (status.ActiveJobs.Count > 0) {
            throw new InvalidOperationException("Scanner has an active job. Wait for it to finish, or click Clear job to cancel it.");
        }

        var useFeeder = ResolveScanSource(request, status);

        var capabilities = cachedCapabilities ?? await FetchCapabilitiesAsync(jobHost, cancellationToken).ConfigureAwait(false);
        cachedCapabilities = capabilities;

        var effectiveDpi = EsclXmlCodec.ClampResolution(request.Dpi, useFeeder ? capabilities.Adf : capabilities.Platen, useFeeder);
        var xml = EsclXmlCodec.BuildScanSettingsXml(request, useFeeder, capabilities);
        var sourceLabel = useFeeder ? "Feeder" : "Flatbed";

        onProgress?.Invoke(useFeeder ? "Starting feeder scan" : "Starting flatbed scan");
        var validatedJobUri = await CreateScanJobAsync(jobHost, xml, cancellationToken).ConfigureAwait(false);
        var sheets = new List<ScannedSheet>();

        try {
            var sheetIndex = 0;

            while (true) {
                cancellationToken.ThrowIfCancellationRequested();
                onProgress?.Invoke(useFeeder ? $"Scanning sheet {sheetIndex + 1}" : "Scanning page");

                var sheetBytes = await FetchNextDocumentAsync(validatedJobUri, cancellationToken).ConfigureAwait(false);

                if (sheetBytes is null) {
                    break;
                }

                ValidateDecodedImage(sheetBytes);

                sheetIndex++;
                var sheet = new ScannedSheet(sheetBytes, "image/jpeg", effectiveDpi, sourceLabel, sheetIndex);
                sheets.Add(sheet);
                onSheetScanned?.Invoke(sheet);

                if (!useFeeder) {
                    break;
                }
            }
        } finally {
            await TryDeleteJobAsync(validatedJobUri, CancellationToken.None).ConfigureAwait(false);
        }

        if (sheets.Count == 0) {
            throw new InvalidOperationException("Scanner returned no pages. Check the paper placement and try again.");
        }

        return sheets;
    }

    public void Dispose() {
        httpClient.Dispose();
    }

    private static bool ResolveScanSource(ScanRequest request, ScannerStatus status) {
        var useFeeder = request.Source switch {
            ScanSourceMode.Feeder => true,
            ScanSourceMode.Platen => false,
            _ => status.IsAdfLoaded
        };

        if (useFeeder && !status.IsAdfLoaded && request.Source == ScanSourceMode.Feeder) {
            throw new InvalidOperationException("Document feeder is empty. Load paper into the feeder or switch to Flatbed.");
        }

        if (!useFeeder && request.PaperSize == PaperSizeOption.Legal) {
            throw new InvalidOperationException("US Legal paper requires the document feeder. Switch source to Feeder or choose Letter or A4.");
        }

        return useFeeder;
    }

    private async Task<ScannerSnapshot> TryProbeHostAsync(
        DiscoveredScanner candidate,
        bool forceRefreshCapabilities,
        CancellationToken cancellationToken) {

        try {
            var status = await GetStatusWithRetryAsync(candidate.Host, cancellationToken).ConfigureAwait(false);

            if (forceRefreshCapabilities || cachedCapabilities is null || !string.Equals(activeHost, candidate.Host, StringComparison.OrdinalIgnoreCase)) {
                cachedCapabilities = await FetchCapabilitiesAsync(candidate.Host, cancellationToken).ConfigureAwait(false);
            }

            var inkLevels = await TryFetchInkLevelsAsync(candidate.Host, cancellationToken).ConfigureAwait(false);

            activeHost = candidate.Host;
            displayName = candidate.DisplayName;
            modelNumber = string.IsNullOrWhiteSpace(candidate.ModelNumber) ? modelNumber : candidate.ModelNumber;
            firmwareVersion = string.IsNullOrWhiteSpace(candidate.FirmwareVersion) ? firmwareVersion : candidate.FirmwareVersion;

            return new ScannerSnapshot(
                true,
                activeHost,
                displayName,
                modelNumber,
                firmwareVersion,
                status,
                cachedCapabilities,
                inkLevels,
                null);
        } catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException) {
            if (cancellationToken.IsCancellationRequested) {
                throw;
            }

            return BuildOfflineSnapshot(
                candidate.Host,
                $"Scanner did not respond at {candidate.Host}. Check power and Wi-Fi, then try Reconnect.");
        }
    }

    private async Task<ScannerStatus> GetStatusWithRetryAsync(string host, CancellationToken cancellationToken) {
        Exception? lastException = null;

        for (var attempt = 0; attempt < 2; attempt++) {
            try {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(ProbeTimeout);

                using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri(host, "/eSCL/ScannerStatus"));
                request.Headers.ConnectionClose = true;

                using var response = await httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                var xml = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                return EsclXmlCodec.ParseStatus(xml);
            } catch (Exception ex) when (attempt == 0 && !cancellationToken.IsCancellationRequested) {
                lastException = ex;
                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
        }

        throw lastException ?? new HttpRequestException("Scanner status request failed.");
    }

    private async Task<ScannerCapabilities> FetchCapabilitiesAsync(string host, CancellationToken cancellationToken) {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(ProbeTimeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri(host, "/eSCL/ScannerCapabilities"));
        request.Headers.ConnectionClose = true;

        using var response = await httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var xml = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        return EsclXmlCodec.ParseCapabilities(xml);
    }

    private async Task<IReadOnlyList<InkLevel>> TryFetchInkLevelsAsync(string host, CancellationToken cancellationToken) {
        try {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(ProbeTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri(host, "/DevMgmt/ConsumableConfigDyn.xml"));
            request.Headers.ConnectionClose = true;

            using var response = await httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) {
                return [];
            }

            var xml = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            return EsclXmlCodec.ParseConsumables(xml);
        } catch {
            return [];
        }
    }

    private async Task<Uri> CreateScanJobAsync(string host, string scanSettingsXml, CancellationToken cancellationToken) {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(ScanCreateTimeout);

        var postUri = BuildUri(host, "/eSCL/ScanJobs");
        using var request = new HttpRequestMessage(HttpMethod.Post, postUri);
        request.Headers.ConnectionClose = true;
        request.Content = new StringContent(scanSettingsXml, Encoding.UTF8, "text/xml");

        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Conflict) {
            throw new InvalidOperationException("Scanner rejected these scan settings (409 Conflict). Check paper size, source and resolution.");
        }

        if (response.StatusCode == HttpStatusCode.ServiceUnavailable) {
            throw new InvalidOperationException("Scanner is temporarily busy (503). Wait a moment or check active jobs.");
        }

        if (response.StatusCode != HttpStatusCode.Created) {
            throw new InvalidOperationException($"Scanner did not start the job (HTTP {(int)response.StatusCode}).");
        }

        var location = response.Headers.Location?.ToString();
        if (string.IsNullOrWhiteSpace(location) || !TryResolveValidatedJobUri(host, location, out var jobUri)) {
            throw new InvalidOperationException("Scanner returned an invalid job location.");
        }

        return jobUri;
    }

    private async Task<byte[]?> FetchNextDocumentAsync(Uri validatedJobUri, CancellationToken cancellationToken) {
        var nextDocUri = BuildNextDocumentUri(validatedJobUri);

        for (var retry = 0; retry < 15; retry++) {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(SheetReadTimeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, nextDocUri);
            request.Headers.ConnectionClose = true;

            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound) {
                return null;
            }

            if (response.StatusCode == HttpStatusCode.Gone) {
                throw new InvalidOperationException("Scan job ended on the scanner before transfer completed.");
            }

            if (response.StatusCode == HttpStatusCode.ServiceUnavailable) {
                var delayMs = ComputeRetryAfterDelayMs(response.Headers.RetryAfter);
                await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
                continue;
            }

            response.EnsureSuccessStatusCode();
            var expectedLength = response.Content.Headers.ContentLength;
            var bytes = await response.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);

            if (expectedLength.HasValue && bytes.LongLength != expectedLength.Value) {
                throw new InvalidOperationException("Scanner image transfer was truncated before completion.");
            }

            return bytes;
        }

        throw new TimeoutException("Scanner stayed busy while transferring the next page.");
    }

    private async Task<bool> TryDeleteJobAsync(Uri validatedJobUri, CancellationToken cancellationToken) {
        try {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(5));

            using var request = new HttpRequestMessage(HttpMethod.Delete, validatedJobUri);
            request.Headers.ConnectionClose = true;

            using var response = await httpClient.SendAsync(request, cts.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound;
        } catch {
            return false;
        }
    }

    private static void ValidateDecodedImage(byte[] bytes) {
        if (bytes.Length < 64) {
            throw new InvalidOperationException("Scanner returned an incomplete image.");
        }

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data)
            ?? throw new InvalidOperationException("Scanner returned unreadable image data.");

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (info.Width <= 0 || info.Height <= 0) {
            throw new InvalidOperationException("Scanner returned an image with invalid dimensions.");
        }

        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());

        if (result != SKCodecResult.Success) {
            throw new InvalidOperationException($"Scanner image transfer was truncated ({result}).");
        }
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

    private ScannerSnapshot BuildOfflineSnapshot(string host, string message) {
        return new ScannerSnapshot(
            false,
            host,
            displayName,
            modelNumber,
            firmwareVersion,
            null,
            cachedCapabilities,
            [],
            message);
    }

    public static Uri BuildUri(string host, string path) {
        var cleanHost = ScannerDiscovery.NormaliseHost(host);
        var cleanPath = path.StartsWith('/') ? path : "/" + path;
        return new Uri($"http://{cleanHost}{cleanPath}");
    }

    public static bool TryResolveValidatedJobUri(string pinnedHost, string rawLocation, out Uri validatedUri) {
        validatedUri = null!;
        var basePostUri = BuildUri(pinnedHost, "/eSCL/ScanJobs");

        if (!Uri.TryCreate(basePostUri, rawLocation.Trim(), out var candidate)) {
            return false;
        }

        if (!string.Equals(candidate.Scheme, basePostUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(candidate.Host, basePostUri.Host, StringComparison.OrdinalIgnoreCase) ||
            candidate.Port != basePostUri.Port ||
            !string.IsNullOrEmpty(candidate.UserInfo) ||
            !string.IsNullOrEmpty(candidate.Fragment)) {
            return false;
        }

        var path = candidate.AbsolutePath.TrimEnd('/');
        if (!path.StartsWith("/eSCL/ScanJobs/", StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        var jobId = path["/eSCL/ScanJobs/".Length..];
        if (string.IsNullOrWhiteSpace(jobId) || jobId.Contains('/') || jobId.Contains("..", StringComparison.Ordinal)) {
            return false;
        }

        validatedUri = new UriBuilder(basePostUri.Scheme, basePostUri.Host, basePostUri.Port, path).Uri;
        return true;
    }

    public static Uri BuildNextDocumentUri(Uri validatedJobUri) {
        var trimmed = validatedJobUri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return new Uri(trimmed + "/NextDocument");
    }
}
