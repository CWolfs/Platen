using System.Net;
using Platen.Core.Ocr;
using Platen.Core.Scanner;
using Platen.Core.Session;
using Platen.Core.Settings;

namespace Platen.App.Api;

internal sealed class ScannerApiRoutes : IDisposable {
    private readonly EsclScannerClient scannerClient;
    private readonly DocumentSession documentSession;
    private readonly WinRtOcrService ocrService;
    private readonly Func<AppSettings> settingsProvider;
    private readonly SemaphoreSlim scanLock = new(1, 1);

    private ScannerSnapshot lastSnapshot;
    private volatile bool isScanning;
    private volatile string? scanProgress;
    private CancellationTokenSource? activeScanCts;

    public ScannerApiRoutes(
        EsclScannerClient scannerClient,
        DocumentSession documentSession,
        WinRtOcrService ocrService,
        Func<AppSettings> settingsProvider) {

        this.scannerClient = scannerClient;
        this.documentSession = documentSession;
        this.ocrService = ocrService;
        this.settingsProvider = settingsProvider;

        var host = settingsProvider().ScannerHost;
        lastSnapshot = new ScannerSnapshot(
            false,
            host,
            "Network Scanner",
            string.Empty,
            string.Empty,
            null,
            null,
            [],
            null,
            "Connecting to scanner");
    }

    public ScannerSnapshot LastSnapshot => lastSnapshot;
    public bool IsScanning => isScanning;
    public string? ScanProgress => scanProgress;

    public void CancelActiveScan() {
        activeScanCts?.Cancel();
    }

    public async Task HandleAsync(
        string method,
        string path,
        HttpListenerRequest req,
        HttpListenerResponse res,
        CancellationToken ct) {

        if (method == "GET" && path == "/api/scanner/status") {
            var force = req.QueryString["refresh"] == "1";

            if (!isScanning) {
                var host = settingsProvider().ScannerHost;
                lastSnapshot = await scannerClient
                    .ConnectAndProbeAsync(host, force, ct)
                    .ConfigureAwait(false);
            }

            await ApiJson.WriteAsync(res, 200, new { scanner = lastSnapshot, isScanning, scanProgress }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/scanner/test") {
            var body = await ApiJson.ReadAsync<TestScannerBody>(req, ct).ConfigureAwait(false);
            var probeHost = ScannerDiscovery.NormaliseHost(body.Host);
            using var tempClient = new EsclScannerClient();
            var snapshot = await tempClient.ConnectAndProbeAsync(probeHost, true, ct).ConfigureAwait(false);
            await ApiJson.WriteAsync(res, 200, new { scanner = snapshot }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/scanner/clear-jobs") {
            if (!await scanLock.WaitAsync(0, ct).ConfigureAwait(false)) {
                throw new InvalidOperationException("Cannot clear external jobs while Platen is scanning.");
            }

            try {
                var body = await ApiJson.ReadAsync<ClearJobBody>(req, ct).ConfigureAwait(false);
                var cleared = await scannerClient
                    .ClearSpecificJobAsync(body.Host, body.JobUri, ct)
                    .ConfigureAwait(false);

                lastSnapshot = await scannerClient
                    .ConnectAndProbeAsync(settingsProvider().ScannerHost, false, ct)
                    .ConfigureAwait(false);

                var msg = cleared ? "Cancelled active scanner job." : "That scanner job is no longer active.";
                await ApiJson.WriteAsync(res, 200, new { cleared, message = msg, scanner = lastSnapshot }, ct).ConfigureAwait(false);
                return;
            } finally {
                scanLock.Release();
            }
        }

        if (method == "POST" && path == "/api/scanner/cancel") {
            activeScanCts?.Cancel();
            await ApiJson.WriteAsync(res, 200, new { cancelled = true }, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/scanner/scan") {
            var body = await ApiJson.ReadAsync<ScanStartBody>(req, ct).ConfigureAwait(false);
            var added = await RunScanJobAsync(body, ct).ConfigureAwait(false);
            await ApiJson.WriteAsync(res, 200, new { addedCount = added.Count, pages = documentSession.GetSummaries() }, ct).ConfigureAwait(false);
            return;
        }

        await ApiJson.WriteAsync(res, 404, new { error = "Unknown scanner endpoint." }, ct).ConfigureAwait(false);
    }

    public void Dispose() {
        activeScanCts?.Cancel();
        scanLock.Dispose();
    }

    private async Task<List<SessionPage>> RunScanJobAsync(ScanStartBody body, CancellationToken ct) {
        if (!await scanLock.WaitAsync(0, ct).ConfigureAwait(false)) {
            throw new InvalidOperationException("A scan is already running.");
        }

        activeScanCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        isScanning = true;
        scanProgress = "Connecting to scanner";

        try {
            if (!lastSnapshot.Connected || string.IsNullOrWhiteSpace(scannerClient.ActiveHost)) {
                lastSnapshot = await scannerClient
                    .ConnectAndProbeAsync(settingsProvider().ScannerHost, false, activeScanCts.Token)
                    .ConfigureAwait(false);
            }

            var scanRequest = new ScanRequest(
                body.Source,
                body.Dpi,
                body.ColourMode,
                body.Intent,
                body.PaperSize,
                body.CustomRegion);

            var addedPages = new List<SessionPage>();

            await scannerClient.ScanAsync(
                scanRequest,
                sheet => {
                    var page = documentSession.AddPageFromBytes(
                        sheet.ImageBytes,
                        ".jpg",
                        sheet.SourceLabel,
                        sheet.Dpi,
                        body.CleanupMode,
                        body.AutoCrop,
                        body.AutoDeskew);
                    addedPages.Add(page);
                },
                progress => scanProgress = progress,
                activeScanCts.Token).ConfigureAwait(false);

            if (body.AutoOrient && ocrService.IsAvailable) {
                scanProgress = "Checking page orientation";
                foreach (var page in addedPages) {
                    if (!page.IsBlank) {
                        await documentSession.AutoOrientPageAsync(page.Id, activeScanCts.Token).ConfigureAwait(false);
                    }
                }
            }

            if (body.DuplexBacksMode && body.DuplexFrontIds is { Count: > 0 } && addedPages.Count > 0) {
                var backIds = addedPages.Select(p => p.Id).ToList();
                documentSession.InterleaveDuplexBacks(body.DuplexFrontIds, backIds, reverseBacks: true);
            }

            return addedPages;
        } finally {
            isScanning = false;
            scanProgress = null;
            activeScanCts?.Dispose();
            activeScanCts = null;
            scanLock.Release();
        }
    }
}
