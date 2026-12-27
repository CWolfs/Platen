using System.Collections.Concurrent;
using System.Net;
using Platen.App.Host;
using Platen.Core.Export;
using Platen.Core.Presets;
using Platen.Core.Scanner;
using Platen.Core.Session;
using Platen.Core.Settings;

namespace Platen.App.Api;

internal sealed class ExportAndSettingsRoutes {
    private readonly DocumentSession documentSession;
    private readonly ExportService exportService;
    private readonly SettingsStore settingsStore;
    private readonly Func<Form?> ownerFormProvider;
    private readonly Action<string>? onThemeChanged;
    private readonly ConcurrentDictionary<string, string> approvedExportPaths = new();

    private AppSettings currentSettings;

    public ExportAndSettingsRoutes(
        DocumentSession documentSession,
        ExportService exportService,
        SettingsStore settingsStore,
        Func<Form?> ownerFormProvider,
        Action<string>? onThemeChanged) {

        this.documentSession = documentSession;
        this.exportService = exportService;
        this.settingsStore = settingsStore;
        this.ownerFormProvider = ownerFormProvider;
        this.onThemeChanged = onThemeChanged;

        currentSettings = settingsStore.Load();
    }

    public AppSettings CurrentSettings => currentSettings;

    public async Task HandleExportAsync(
        string method,
        string path,
        HttpListenerRequest req,
        HttpListenerResponse res,
        CancellationToken ct) {

        if (method != "POST" || path != "/api/export") {
            await ApiJson.WriteAsync(res, 404, new { error = "Unknown export endpoint." }, ct).ConfigureAwait(false);
            return;
        }

        var body = await ApiJson.ReadAsync<ExportRequestBody>(req, ct).ConfigureAwait(false);
        var pages = documentSession.GetPages();

        if (pages.Count == 0) {
            throw new InvalidOperationException("No pages to save. Scan or import a page first.");
        }

        var baseName = FilenameResolver.BuildBaseName(
            body.CustomTitle,
            currentSettings.FilenameTemplate,
            body.PresetName ?? "Scan",
            DateTimeOffset.Now);

        string outputPath;
        var allowOverwrite = false;

        if (body.PromptSaveAs) {
            var owner = ownerFormProvider() ?? throw new InvalidOperationException("Window is not ready.");
            var (ext, filter) = body.Format switch {
                ExportFormat.Png => (".png", "PNG image (*.png)|*.png"),
                ExportFormat.Jpeg => (".jpg", "JPEG image (*.jpg)|*.jpg"),
                _ => (".pdf", "PDF document (*.pdf)|*.pdf")
            };

            var chosen = NativeWindowHelper.PickSavePath(owner, currentSettings.DefaultSaveFolder, baseName + ext, filter);
            if (string.IsNullOrWhiteSpace(chosen)) {
                await ApiJson.WriteAsync(res, 200, new { cancelled = true }, ct).ConfigureAwait(false);
                return;
            }

            outputPath = chosen;
            allowOverwrite = true;
        } else {
            Directory.CreateDirectory(currentSettings.DefaultSaveFolder);
            outputPath = FilenameResolver.ResolveCollisionSafePath(
                currentSettings.DefaultSaveFolder,
                baseName,
                body.Format,
                pages.Count);
        }

        var result = await exportService.ExportAsync(
            documentSession,
            new ExportOptions(body.Format, body.Quality, body.SearchableOcr, outputPath, allowOverwrite),
            null,
            ct).ConfigureAwait(false);

        var exportId = Guid.NewGuid().ToString("N")[..12];
        approvedExportPaths[exportId] = result.WrittenFiles[0];
        var fileName = Path.GetFileName(result.WrittenFiles[0]);

        await ApiJson.WriteAsync(res, 200, new {
            cancelled = false,
            exportId,
            fileName,
            totalBytes = result.TotalBytes,
            pageCount = result.PageCount,
            ocrApplied = result.OcrApplied
        }, ct).ConfigureAwait(false);
    }

    public async Task HandleSettingsAndOsAsync(
        string method,
        string path,
        HttpListenerRequest req,
        HttpListenerResponse res,
        CancellationToken ct) {

        if (method == "PUT" && path == "/api/settings") {
            await UpdateSettingsAsync(req, res, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/presets") {
            await SavePresetAsync(req, res, ct).ConfigureAwait(false);
            return;
        }

        if (method == "DELETE" && path.StartsWith("/api/presets/", StringComparison.OrdinalIgnoreCase)) {
            await DeletePresetAsync(path["/api/presets/".Length..], res, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/os/pick-folder") {
            await PickFolderAsync(res, ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && path == "/api/os/open") {
            await OpenExportAsync(req, res, ct).ConfigureAwait(false);
            return;
        }

        await ApiJson.WriteAsync(res, 404, new { error = "Unknown endpoint." }, ct).ConfigureAwait(false);
    }

    private async Task UpdateSettingsAsync(HttpListenerRequest req, HttpListenerResponse res, CancellationToken ct) {
        var body = await ApiJson.ReadAsync<UpdateSettingsBody>(req, ct).ConfigureAwait(false);
        var nextTheme = body.Theme is "day" or "night" ? body.Theme : currentSettings.Theme;

        currentSettings = currentSettings with {
            ScannerHost = string.IsNullOrWhiteSpace(body.ScannerHost) ? currentSettings.ScannerHost : ScannerDiscovery.NormaliseHost(body.ScannerHost),
            DefaultSaveFolder = string.IsNullOrWhiteSpace(body.DefaultSaveFolder) ? currentSettings.DefaultSaveFolder : body.DefaultSaveFolder.Trim(),
            FilenameTemplate = string.IsNullOrWhiteSpace(body.FilenameTemplate) ? currentSettings.FilenameTemplate : body.FilenameTemplate.Trim(),
            ActivePresetId = string.IsNullOrWhiteSpace(body.ActivePresetId) ? currentSettings.ActivePresetId : body.ActivePresetId.Trim(),
            Theme = nextTheme
        };

        settingsStore.Save(currentSettings);
        onThemeChanged?.Invoke(nextTheme);

        await ApiJson.WriteAsync(res, 200, new { settings = currentSettings }, ct).ConfigureAwait(false);
    }

    private async Task SavePresetAsync(HttpListenerRequest req, HttpListenerResponse res, CancellationToken ct) {
        var body = await ApiJson.ReadAsync<SavePresetBody>(req, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(body.Name)) {
            throw new InvalidOperationException("Enter a preset name.");
        }

        var preset = new ScanPreset(
            Id: "custom-" + Guid.NewGuid().ToString("N")[..8],
            Name: body.Name.Trim(),
            IsBuiltIn: false,
            Source: body.Source,
            Dpi: body.Dpi,
            ColourMode: body.ColourMode,
            Intent: body.Intent,
            PaperSize: body.PaperSize,
            CleanupMode: body.CleanupMode,
            AutoCrop: body.AutoCrop,
            AutoDeskew: body.AutoDeskew,
            ExportFormat: body.ExportFormat,
            Quality: body.Quality,
            SearchableOcr: body.SearchableOcr);

        var updatedCustom = new List<ScanPreset>(currentSettings.CustomPresets) { preset };
        currentSettings = currentSettings with { CustomPresets = updatedCustom, ActivePresetId = preset.Id };
        settingsStore.Save(currentSettings);

        await ApiJson.WriteAsync(res, 200, new { preset, presets = SettingsStore.GetAllPresets(currentSettings) }, ct).ConfigureAwait(false);
    }

    private async Task DeletePresetAsync(string id, HttpListenerResponse res, CancellationToken ct) {
        var updatedCustom = currentSettings.CustomPresets.Where(p => p.Id != id).ToList();
        currentSettings = currentSettings with { CustomPresets = updatedCustom };
        settingsStore.Save(currentSettings);

        await ApiJson.WriteAsync(res, 200, new { presets = SettingsStore.GetAllPresets(currentSettings) }, ct).ConfigureAwait(false);
    }

    private async Task PickFolderAsync(HttpListenerResponse res, CancellationToken ct) {
        var owner = ownerFormProvider() ?? throw new InvalidOperationException("Window is not ready.");
        var folder = NativeWindowHelper.PickFolder(owner, currentSettings.DefaultSaveFolder);

        await ApiJson.WriteAsync(res, 200, new { folder }, ct).ConfigureAwait(false);
    }

    private async Task OpenExportAsync(HttpListenerRequest req, HttpListenerResponse res, CancellationToken ct) {
        var body = await ApiJson.ReadAsync<OpenExportBody>(req, ct).ConfigureAwait(false);
        if (!approvedExportPaths.TryGetValue(body.ExportId, out var approvedPath)) {
            await ApiJson.WriteAsync(res, 404, new { error = "Saved file reference not found." }, ct).ConfigureAwait(false);
            return;
        }

        NativeWindowHelper.OpenFileOrFolder(approvedPath, body.RevealInFolder);
        await ApiJson.WriteAsync(res, 200, new { ok = true }, ct).ConfigureAwait(false);
    }
}
