using Platen.Core.Presets;

namespace Platen.Core.Settings;

public sealed record AppSettings(
    string ScannerHost,
    string DefaultSaveFolder,
    string FilenameTemplate,
    string ActivePresetId,
    string Theme,
    List<ScanPreset> CustomPresets) {

    public static AppSettings CreateDefault() {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var scansFolder = string.IsNullOrWhiteSpace(docs)
            ? Environment.CurrentDirectory
            : Path.Combine(docs, "Scans");

        return new AppSettings(
            ScannerHost: "192.168.1.118",
            DefaultSaveFolder: scansFolder,
            FilenameTemplate: "{date}_{title}",
            ActivePresetId: "smart-document",
            Theme: "night",
            CustomPresets: []);
    }
}
