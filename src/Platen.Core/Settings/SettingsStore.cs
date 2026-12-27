using System.Text.Json;
using System.Text.Json.Serialization;
using Platen.Core.Presets;

namespace Platen.Core.Settings;

public sealed class SettingsStore {
    private static readonly JsonSerializerOptions JsonOptions = new() {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly string settingsPath;

    public SettingsStore(string? customSettingsPath = null) {
        if (!string.IsNullOrWhiteSpace(customSettingsPath)) {
            settingsPath = customSettingsPath;
            return;
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        settingsPath = Path.Combine(appData, "Platen", "settings.json");
    }

    public string SettingsPath => settingsPath;

    public AppSettings Load() {
        if (!File.Exists(settingsPath)) {
            return AppSettings.CreateDefault();
        }

        try {
            var json = File.ReadAllText(settingsPath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

            if (loaded is null) {
                return AppSettings.CreateDefault();
            }

            var defaults = AppSettings.CreateDefault();

            return loaded with {
                ScannerHost = string.IsNullOrWhiteSpace(loaded.ScannerHost) ? defaults.ScannerHost : loaded.ScannerHost,
                DefaultSaveFolder = string.IsNullOrWhiteSpace(loaded.DefaultSaveFolder) ? defaults.DefaultSaveFolder : loaded.DefaultSaveFolder,
                FilenameTemplate = string.IsNullOrWhiteSpace(loaded.FilenameTemplate) ? defaults.FilenameTemplate : loaded.FilenameTemplate,
                ActivePresetId = string.IsNullOrWhiteSpace(loaded.ActivePresetId) ? defaults.ActivePresetId : loaded.ActivePresetId,
                Theme = loaded.Theme is "day" or "night" ? loaded.Theme : "night",
                CustomPresets = loaded.CustomPresets ?? []
            };
        } catch {
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings) {
        var dir = Path.GetDirectoryName(settingsPath);
        if (!string.IsNullOrWhiteSpace(dir)) {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var tempPath = settingsPath + ".tmp";

        File.WriteAllText(tempPath, json);
        File.Move(tempPath, settingsPath, overwrite: true);
    }

    public static IReadOnlyList<ScanPreset> GetAllPresets(AppSettings settings) {
        var list = new List<ScanPreset>(BuiltInPresets.CreateDefaults());
        list.AddRange(settings.CustomPresets);
        return list;
    }
}
