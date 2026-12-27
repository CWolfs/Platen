using System.Net;
using Platen.Core.Imaging;
using Platen.Core.Scanner;
using SkiaSharp;
using Xunit;

namespace Platen.Tests;

public sealed class EsclStreamingTests {
    [Fact]
    public void JpegCompletionTrackerIgnoresExifThumbnailEoiAndHandlesSplitReads() {
        using var bmp = new SKBitmap(120, 80, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var c = new SKCanvas(bmp)) {
            c.Clear(SKColors.White);
        }

        var validJpeg = SkiaHelpers.EncodeJpeg(bmp, 80, singleChannelGreyscale: true);

        // Inject an APP1 segment containing an embedded FF D9 thumbnail end marker right after SOI.
        byte[] app1WithFakeEoi = [0xFF, 0xE1, 0x00, 0x08, 0x45, 0x78, 0xFF, 0xD9, 0x00, 0x00];
        var combined = new byte[2 + app1WithFakeEoi.Length + (validJpeg.Length - 2)];
        combined[0] = validJpeg[0];
        combined[1] = validJpeg[1];
        Buffer.BlockCopy(app1WithFakeEoi, 0, combined, 2, app1WithFakeEoi.Length);
        Buffer.BlockCopy(validJpeg, 2, combined, 2 + app1WithFakeEoi.Length, validJpeg.Length - 2);

        var tracker = new JpegCompletionTracker();

        // Feed byte-by-byte to stress split marker/length states.
        for (var i = 0; i < combined.Length - 1; i++) {
            tracker.Feed(combined.AsSpan(i, 1));
            Assert.False(tracker.IsComplete, $"Completed prematurely at byte {i}");
        }

        tracker.Feed(combined.AsSpan(combined.Length - 1, 1));
        Assert.True(tracker.IsComplete);
        Assert.False(tracker.IsInvalid);
    }

    [Fact]
    public async Task EsclDocumentReaderRecoversCompleteJpegWhenStreamStallsAfterEoi() {
        using var bmp = new SKBitmap(160, 120, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var c = new SKCanvas(bmp)) {
            c.Clear(SKColors.White);
        }

        var jpegBytes = SkiaHelpers.EncodeJpeg(bmp, 85, singleChannelGreyscale: true);
        using var handler = new StallingStreamHandler(jpegBytes, stallAfterComplete: true);
        using var client = new HttpClient(handler);
        var log = new ScannerDiagnosticLog(Path.Combine(Path.GetTempPath(), $"platen-diag-{Guid.NewGuid():N}.log"));
        var reader = new EsclDocumentReader(client, log);

        var deadlines = new DocumentTransferDeadlines(
            FirstByteTimeout: TimeSpan.FromSeconds(5),
            InactivityTimeout: TimeSpan.FromSeconds(2),
            EoiGracePeriod: TimeSpan.FromMilliseconds(200),
            OverallSheetTimeout: TimeSpan.FromSeconds(10));

        var received = await reader.FetchNextDocumentAsync(
            new Uri("http://127.0.0.1/eSCL/ScanJobs/test/NextDocument"),
            300,
            1,
            isFeeder: false,
            null,
            CancellationToken.None,
            deadlines);

        Assert.NotNull(received);
        Assert.Equal(jpegBytes.Length, received!.Length);
    }

    [Fact]
    public async Task EsclDocumentReaderFailsFastWhenPartialTransferStalls() {
        byte[] partialJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];
        using var handler = new StallingStreamHandler(partialJpeg, stallAfterComplete: true);
        using var client = new HttpClient(handler);
        var log = new ScannerDiagnosticLog(Path.Combine(Path.GetTempPath(), $"platen-diag-{Guid.NewGuid():N}.log"));
        var reader = new EsclDocumentReader(client, log);

        var deadlines = new DocumentTransferDeadlines(
            FirstByteTimeout: TimeSpan.FromSeconds(2),
            InactivityTimeout: TimeSpan.FromMilliseconds(250),
            EoiGracePeriod: TimeSpan.FromMilliseconds(150),
            OverallSheetTimeout: TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<TimeoutException>(() =>
            reader.FetchNextDocumentAsync(
                new Uri("http://127.0.0.1/eSCL/ScanJobs/test/NextDocument"),
                300,
                1,
                isFeeder: false,
                null,
                CancellationToken.None,
                deadlines));
    }

    [Fact]
    public void ParseNetworkAdaptersExtractsWeakWifiAndEthernet() {
        const string wifiXml = """
            <io:Adapters xmlns:io="http://www.hp.com/schemas/imaging/con/ledm/iomgmt/2008/11/30" xmlns:dd="http://www.hp.com/schemas/imaging/con/dictionaries/1.0/" xmlns:wifi="http://www.hp.com/schemas/imaging/con/wifi/2009/06/26">
              <io:Adapter>
                <io:HardwareConfig>
                  <dd:DeviceConnectivityPortType>wifiEmbedded</dd:DeviceConnectivityPortType>
                  <io:IsCurrentRequestInterface>true</io:IsCurrentRequestInterface>
                  <io:WifiNetwork>
                    <wifi:Channel>5</wifi:Channel>
                    <io:SignalInfo>
                      <wifi:SignalStrength>1</wifi:SignalStrength>
                      <wifi:dBm>-87</wifi:dBm>
                    </io:SignalInfo>
                  </io:WifiNetwork>
                </io:HardwareConfig>
              </io:Adapter>
            </io:Adapters>
            """;

        var signal = EsclXmlCodec.ParseNetworkAdapters(wifiXml);
        Assert.NotNull(signal);
        Assert.False(signal!.IsWired);
        Assert.Equal(-87, signal.RssiDbm);
        Assert.Equal(5, signal.Channel);
        Assert.Equal(1, signal.SignalStrength);
    }

    private sealed class StallingStreamHandler(byte[] payload, bool stallAfterComplete) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            var response = new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StreamContent(new StallingReadStream(payload, stallAfterComplete))
            };
            return Task.FromResult(response);
        }
    }

    private sealed class StallingReadStream(byte[] payload, bool stallAfterPayload) : Stream {
        private int offset;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => offset; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) {
            if (offset < payload.Length) {
                var count = Math.Min(buffer.Length, payload.Length - offset);
                payload.AsMemory(offset, count).CopyTo(buffer);
                offset += count;
                return count;
            }

            if (stallAfterPayload) {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }

        public override int Read(byte[] buffer, int off, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long off, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int off, int count) => throw new NotSupportedException();
    }
}
