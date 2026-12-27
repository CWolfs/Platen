using Platen.Core.Export;
using Platen.Core.Imaging;
using Platen.Core.Scanner;

namespace Platen.Core.Presets;

public sealed record ScanPreset(
    string Id,
    string Name,
    bool IsBuiltIn,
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

public static class BuiltInPresets {
    public static IReadOnlyList<ScanPreset> CreateDefaults() {
        return [
            new ScanPreset(
                Id: "smart-document",
                Name: "Document PDF",
                IsBuiltIn: true,
                Source: ScanSourceMode.Auto,
                Dpi: 300,
                ColourMode: ScanColourMode.Greyscale,
                Intent: ScanIntent.Document,
                PaperSize: PaperSizeOption.Auto,
                CleanupMode: CleanupMode.CrispGreyscale,
                AutoCrop: false,
                AutoDeskew: true,
                ExportFormat: ExportFormat.Pdf,
                Quality: ExportQualityTier.Balanced,
                SearchableOcr: true),

            new ScanPreset(
                Id: "adf-batch",
                Name: "Feeder batch PDF",
                IsBuiltIn: true,
                Source: ScanSourceMode.Feeder,
                Dpi: 200,
                ColourMode: ScanColourMode.Greyscale,
                Intent: ScanIntent.Document,
                PaperSize: PaperSizeOption.Auto,
                CleanupMode: CleanupMode.CrispGreyscale,
                AutoCrop: false,
                AutoDeskew: true,
                ExportFormat: ExportFormat.Pdf,
                Quality: ExportQualityTier.Compact,
                SearchableOcr: true),

            new ScanPreset(
                Id: "receipt",
                Name: "Receipt",
                IsBuiltIn: true,
                Source: ScanSourceMode.Platen,
                Dpi: 300,
                ColourMode: ScanColourMode.Greyscale,
                Intent: ScanIntent.TextAndGraphic,
                PaperSize: PaperSizeOption.Auto,
                CleanupMode: CleanupMode.HighContrastBw,
                AutoCrop: true,
                AutoDeskew: true,
                ExportFormat: ExportFormat.Pdf,
                Quality: ExportQualityTier.Compact,
                SearchableOcr: true),

            new ScanPreset(
                Id: "colour-document",
                Name: "Colour document",
                IsBuiltIn: true,
                Source: ScanSourceMode.Auto,
                Dpi: 300,
                ColourMode: ScanColourMode.Colour,
                Intent: ScanIntent.Document,
                PaperSize: PaperSizeOption.Auto,
                CleanupMode: CleanupMode.MagicDocument,
                AutoCrop: false,
                AutoDeskew: true,
                ExportFormat: ExportFormat.Pdf,
                Quality: ExportQualityTier.Balanced,
                SearchableOcr: true),

            new ScanPreset(
                Id: "photo-high-res",
                Name: "High-res photo",
                IsBuiltIn: true,
                Source: ScanSourceMode.Platen,
                Dpi: 600,
                ColourMode: ScanColourMode.Colour,
                Intent: ScanIntent.Photo,
                PaperSize: PaperSizeOption.Auto,
                CleanupMode: CleanupMode.PhotoVivid,
                AutoCrop: true,
                AutoDeskew: false,
                ExportFormat: ExportFormat.Png,
                Quality: ExportQualityTier.Maximum,
                SearchableOcr: false),

            new ScanPreset(
                Id: "quick-draft",
                Name: "Quick draft",
                IsBuiltIn: true,
                Source: ScanSourceMode.Auto,
                Dpi: 200,
                ColourMode: ScanColourMode.Greyscale,
                Intent: ScanIntent.Document,
                PaperSize: PaperSizeOption.Auto,
                CleanupMode: CleanupMode.Original,
                AutoCrop: false,
                AutoDeskew: false,
                ExportFormat: ExportFormat.Pdf,
                Quality: ExportQualityTier.Compact,
                SearchableOcr: false)
        ];
    }
}
