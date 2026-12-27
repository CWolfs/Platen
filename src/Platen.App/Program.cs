using Platen.App.Api;
using Platen.App.Host;
using Platen.Core.Export;
using Platen.Core.Imaging;
using Platen.Core.Ocr;
using Platen.Core.Scanner;
using Platen.Core.Session;
using Platen.Core.Settings;

namespace Platen.App;

internal static class Program {
    [STAThread]
    private static void Main(string[] args) {
        ApplicationConfiguration.Initialize();

        var themeOverride = ParseArg(args, "--theme=");
        var shotPath = ParseArg(args, "--shot=");
        var sampleFiles = args.Where(a => a.StartsWith("--sample=", StringComparison.OrdinalIgnoreCase))
            .Select(a => a["--sample=".Length..])
            .Where(File.Exists)
            .ToList();

        var wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        var settingsStore = new SettingsStore();
        var ocrService = new WinRtOcrService();
        var exportService = new ExportService();

        using var scannerClient = new EsclScannerClient();
        using var documentSession = new DocumentSession(ocrService);

        foreach (var sample in sampleFiles) {
            documentSession.AddPageFromFile(sample, CleanupMode.MagicDocument);
        }

        MainForm? form = null;

        using var apiServer = new LocalApiServer(
            wwwroot,
            scannerClient,
            documentSession,
            exportService,
            settingsStore,
            ocrService,
            () => form,
            theme => form?.ApplyTheme(theme));

        apiServer.Start();

        form = new MainForm(apiServer, themeOverride, shotPath);
        Application.Run(form);
    }

    private static string? ParseArg(string[] args, string prefix) {
        var match = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        return match is not null ? match[prefix.Length..] : null;
    }
}
