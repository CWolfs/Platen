using Platen.Core.Export;
using Platen.Core.Imaging;
using Platen.Core.Presets;
using Platen.Core.Scanner;
using Platen.Core.Session;
using Platen.Core.Settings;

namespace Platen.App.Api;

public sealed record BootstrapResponse(
    AppSettings Settings,
    IReadOnlyList<ScanPreset> Presets,
    IReadOnlyList<SessionPageSummary> Pages,
    ScannerSnapshot Scanner,
    bool OcrAvailable,
    string OcrLanguage,
    bool IsScanning,
    string? ScanProgress);

public sealed record ScanStartBody(
    ScanSourceMode Source,
    int Dpi,
    ScanColourMode ColourMode,
    ScanIntent Intent,
    PaperSizeOption PaperSize,
    ScanRegion? CustomRegion,
    CleanupMode CleanupMode,
    bool AutoCrop,
    bool AutoDeskew,
    bool AutoOrient,
    bool DuplexBacksMode = false,
    List<string>? DuplexFrontIds = null);

public sealed record ReorderBody(List<string> OrderedIds);

public sealed record ExportRequestBody(
    ExportFormat Format,
    ExportQualityTier Quality,
    bool SearchableOcr,
    string? CustomTitle,
    string? PresetName,
    bool PromptSaveAs = false);

public sealed record UpdateSettingsBody(
    string? ScannerHost,
    string? DefaultSaveFolder,
    string? FilenameTemplate,
    string? ActivePresetId,
    string? Theme);

public sealed record SavePresetBody(
    string Name,
    ScanSourceMode Source,
    int Dpi,
    ScanColourMode ColourMode,
    ScanIntent Intent,
    PaperSizeOption PaperSize,
    CleanupMode CleanupMode,
    bool AutoCrop,
    bool AutoDeskew,
    ExportFormat ExportFormat,
    ExportQualityTier Quality,
    bool SearchableOcr);

public sealed record OpenExportBody(string ExportId, bool RevealInFolder = false);

public sealed record ClearJobBody(string Host, string JobUri);

public sealed record TestScannerBody(string Host);
