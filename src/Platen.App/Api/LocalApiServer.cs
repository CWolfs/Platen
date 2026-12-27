using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Platen.Core.Export;
using Platen.Core.Ocr;
using Platen.Core.Scanner;
using Platen.Core.Session;
using Platen.Core.Settings;

namespace Platen.App.Api;

public sealed class LocalApiServer : IDisposable {
    private static readonly HashSet<string> AllowedStaticFiles = new(StringComparer.OrdinalIgnoreCase) {
        "index.html",
        "styles.css",
        "app.js"
    };

    private readonly CancellationTokenSource serverCts = new();
    private readonly string wwwrootPath;
    private readonly string sessionToken;
    private readonly DocumentSession documentSession;
    private readonly WinRtOcrService ocrService;
    private readonly ScannerApiRoutes scannerRoutes;
    private readonly SessionApiRoutes sessionRoutes;
    private readonly ExportAndSettingsRoutes exportAndSettingsRoutes;
    private readonly ConcurrentDictionary<int, Task> activeRequests = new();

    private HttpListener listener = new();
    private Task? acceptLoopTask;
    private int requestCounter;

    public LocalApiServer(
        string wwwrootPath,
        EsclScannerClient scannerClient,
        DocumentSession documentSession,
        ExportService exportService,
        SettingsStore settingsStore,
        WinRtOcrService ocrService,
        Func<Form?> ownerFormProvider,
        Action<string>? onThemeChanged) {

        this.wwwrootPath = Path.GetFullPath(wwwrootPath);
        this.documentSession = documentSession;
        this.ocrService = ocrService;

        sessionToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        exportAndSettingsRoutes = new ExportAndSettingsRoutes(
            documentSession,
            exportService,
            settingsStore,
            ownerFormProvider,
            onThemeChanged);

        scannerRoutes = new ScannerApiRoutes(
            scannerClient,
            documentSession,
            ocrService,
            () => exportAndSettingsRoutes.CurrentSettings);

        sessionRoutes = new SessionApiRoutes(documentSession, ownerFormProvider);
    }

    public int Port { get; private set; }
    public string BaseUrl { get; private set; } = string.Empty;
    public string SessionToken => sessionToken;
    public AppSettings CurrentSettings => exportAndSettingsRoutes.CurrentSettings;
    public bool HasUnsavedChanges => documentSession.HasUnsavedChanges;
    public int UnsavedPageCount => documentSession.PageCount;
    public bool IsScanning => scannerRoutes.IsScanning;

    public void Start() {
        for (var attempt = 0; attempt < 8; attempt++) {
            var candidatePort = FindFreeLoopbackPort();
            var candidateListener = new HttpListener();
            var candidateBase = $"http://127.0.0.1:{candidatePort}";
            candidateListener.Prefixes.Add($"{candidateBase}/");

            try {
                candidateListener.Start();
                listener = candidateListener;
                Port = candidatePort;
                BaseUrl = candidateBase;
                acceptLoopTask = Task.Run(() => AcceptLoopAsync(serverCts.Token));
                return;
            } catch (HttpListenerException) {
                candidateListener.Close();
            }
        }

        throw new InvalidOperationException("Could not bind a local loopback port for Platen.");
    }

    public void Dispose() {
        scannerRoutes.CancelActiveScan();
        serverCts.Cancel();

        try {
            listener.Stop();
            listener.Close();
        } catch {
            // Shutdown cleanup.
        }

        try {
            var inflight = activeRequests.Values.ToArray();
            if (inflight.Length > 0) {
                Task.WaitAll(inflight, TimeSpan.FromSeconds(7));
            }

            acceptLoopTask?.Wait(TimeSpan.FromSeconds(2));
        } catch {
            // Shutdown timeout.
        }

        scannerRoutes.Dispose();
        serverCts.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken ct) {
        while (!ct.IsCancellationRequested) {
            HttpListenerContext context;

            try {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            } catch (HttpListenerException) {
                break;
            } catch (ObjectDisposedException) {
                break;
            }

            var reqId = Interlocked.Increment(ref requestCounter);
            var task = Task.Run(async () => {
                try {
                    await HandleRequestAsync(context, ct).ConfigureAwait(false);
                } finally {
                    activeRequests.TryRemove(reqId, out _);
                }
            }, CancellationToken.None);

            activeRequests[reqId] = task;
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context, CancellationToken ct) {
        var req = context.Request;
        var res = context.Response;

        try {
            if (!IsExpectedHost(req)) {
                await ApiJson.WriteAsync(res, 403, new { error = "Forbidden host." }, ct).ConfigureAwait(false);
                return;
            }

            var path = req.Url?.AbsolutePath ?? "/";

            if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) {
                await ServeStaticFileAsync(path, res, ct).ConfigureAwait(false);
                return;
            }

            if (!IsAuthorisedApiRequest(req)) {
                await ApiJson.WriteAsync(res, 403, new { error = "Forbidden." }, ct).ConfigureAwait(false);
                return;
            }

            await RouteApiAsync(req, res, path, ct).ConfigureAwait(false);
        } catch (OperationCanceledException) {
            await ApiJson.TryWriteErrorAsync(res, 499, "Operation cancelled.", ct).ConfigureAwait(false);
        } catch (KeyNotFoundException ex) {
            await ApiJson.TryWriteErrorAsync(res, 404, ex.Message, ct).ConfigureAwait(false);
        } catch (InvalidOperationException ex) {
            await ApiJson.TryWriteErrorAsync(res, 400, ex.Message, ct).ConfigureAwait(false);
        } catch (Exception ex) {
            await ApiJson.TryWriteErrorAsync(res, 500, ex.Message, ct).ConfigureAwait(false);
        } finally {
            try {
                res.OutputStream.Close();
            } catch {
                // Ignore closed stream.
            }
        }
    }

    private bool IsExpectedHost(HttpListenerRequest req) {
        var host = req.Headers["Host"];
        return string.Equals(host, $"127.0.0.1:{Port}", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsAuthorisedApiRequest(HttpListenerRequest req) {
        var origin = req.Headers["Origin"];
        if (!string.IsNullOrEmpty(origin) && !string.Equals(origin, BaseUrl, StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        var token = req.Headers["X-Platen-Token"];
        if (string.IsNullOrEmpty(token)) {
            return false;
        }

        var provided = Encoding.UTF8.GetBytes(token);
        var expected = Encoding.UTF8.GetBytes(sessionToken);

        return provided.Length == expected.Length &&
               CryptographicOperations.FixedTimeEquals(provided, expected);
    }

    private async Task RouteApiAsync(
        HttpListenerRequest req,
        HttpListenerResponse res,
        string path,
        CancellationToken ct) {

        var method = req.HttpMethod.ToUpperInvariant();

        if (method == "GET" && path == "/api/bootstrap") {
            var payload = new BootstrapResponse(
                exportAndSettingsRoutes.CurrentSettings,
                SettingsStore.GetAllPresets(exportAndSettingsRoutes.CurrentSettings),
                documentSession.GetSummaries(),
                scannerRoutes.LastSnapshot,
                ocrService.IsAvailable,
                ocrService.LanguageName,
                scannerRoutes.IsScanning,
                scannerRoutes.ScanProgress);

            await ApiJson.WriteAsync(res, 200, payload, ct).ConfigureAwait(false);
            return;
        }

        if (path.StartsWith("/api/scanner/", StringComparison.OrdinalIgnoreCase)) {
            await scannerRoutes.HandleAsync(method, path, req, res, ct).ConfigureAwait(false);
            return;
        }

        if (path.StartsWith("/api/pages", StringComparison.OrdinalIgnoreCase)) {
            await sessionRoutes.HandleAsync(method, path, req, res, ct).ConfigureAwait(false);
            return;
        }

        if (path.StartsWith("/api/export", StringComparison.OrdinalIgnoreCase)) {
            await exportAndSettingsRoutes.HandleExportAsync(method, path, req, res, ct).ConfigureAwait(false);
            return;
        }

        if (path.StartsWith("/api/settings", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/api/presets", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/api/os/", StringComparison.OrdinalIgnoreCase)) {

            await exportAndSettingsRoutes.HandleSettingsAndOsAsync(method, path, req, res, ct).ConfigureAwait(false);
            return;
        }

        await ApiJson.WriteAsync(res, 404, new { error = "Unknown endpoint." }, ct).ConfigureAwait(false);
    }

    private async Task ServeStaticFileAsync(string path, HttpListenerResponse res, CancellationToken ct) {
        var relative = path == "/" ? "index.html" : path.TrimStart('/');
        if (!AllowedStaticFiles.Contains(relative)) {
            res.StatusCode = 404;
            return;
        }

        var fullPath = Path.Combine(wwwrootPath, relative);
        if (!File.Exists(fullPath)) {
            res.StatusCode = 404;
            return;
        }

        var bytes = await File.ReadAllBytesAsync(fullPath, ct).ConfigureAwait(false);
        var isHtml = relative.EndsWith(".html", StringComparison.OrdinalIgnoreCase);

        res.StatusCode = 200;
        res.ContentType = ResolveMimeType(relative);
        ApiJson.ApplySecurityHeaders(res, isHtml);
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    private static string ResolveMimeType(string fileName) {
        return Path.GetExtension(fileName).ToLowerInvariant() switch {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "application/javascript; charset=utf-8",
            _ => "application/octet-stream"
        };
    }

    private static int FindFreeLoopbackPort() {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        return ((IPEndPoint)tcp.LocalEndpoint).Port;
    }
}
