using System.Text;
using Platen.Core.Export;

namespace Platen.Core.Presets;

public static class FilenameResolver {
    private static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();

    public static string BuildBaseName(
        string? customTitle,
        string template,
        string presetName,
        DateTimeOffset now) {

        var cleanTitle = SanitiseSegment(customTitle);
        var cleanPreset = SanitiseSegment(presetName);
        if (string.IsNullOrWhiteSpace(cleanPreset)) {
            cleanPreset = "Scan";
        }

        if (!string.IsNullOrWhiteSpace(cleanTitle)) {
            if (template.Contains("{title}", StringComparison.OrdinalIgnoreCase)) {
                return ApplyTokens(template, cleanTitle, cleanPreset, now);
            }

            return $"{now:yyyy-MM-dd}_{cleanTitle}";
        }

        var resolved = ApplyTokens(template, cleanPreset, cleanPreset, now);
        return string.IsNullOrWhiteSpace(resolved) ? $"Scan_{now:yyyy-MM-dd_HH-mm-ss}" : resolved;
    }

    public static string ResolveCollisionSafePath(
        string folder,
        string baseName,
        ExportFormat format,
        int pageCount) {

        var ext = format switch {
            ExportFormat.Png => ".png",
            ExportFormat.Jpeg => ".jpg",
            _ => ".pdf"
        };

        var safeBase = SanitiseSegment(baseName);
        if (string.IsNullOrWhiteSpace(safeBase)) {
            safeBase = "Scan";
        }

        var candidate = Path.Combine(folder, safeBase + ext);
        if (!HasCollision(folder, safeBase, ext, format, pageCount)) {
            return candidate;
        }

        for (var suffix = 2; suffix < 10000; suffix++) {
            var numberedBase = $"{safeBase}_{suffix}";
            if (!HasCollision(folder, numberedBase, ext, format, pageCount)) {
                return Path.Combine(folder, numberedBase + ext);
            }
        }

        return Path.Combine(folder, $"{safeBase}_{Guid.NewGuid().ToString("N")[..6]}{ext}");
    }

    public static string SanitiseSegment(string? raw) {
        if (string.IsNullOrWhiteSpace(raw)) {
            return string.Empty;
        }

        var sb = new StringBuilder(raw.Length);

        foreach (var ch in raw.Trim()) {
            if (InvalidChars.Contains(ch) || ch is '/' or '\\') {
                sb.Append('_');
            } else {
                sb.Append(ch);
            }
        }

        var cleaned = sb.ToString().Trim().Trim('.');
        while (cleaned.Contains("  ", StringComparison.Ordinal)) {
            cleaned = cleaned.Replace("  ", " ", StringComparison.Ordinal);
        }

        return cleaned.Replace(' ', '_');
    }

    private static string ApplyTokens(
        string template,
        string title,
        string preset,
        DateTimeOffset now) {

        var text = string.IsNullOrWhiteSpace(template) ? "{date}_{title}" : template;

        text = text
            .Replace("{date}", now.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{time}", now.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
            .Replace("{preset}", preset, StringComparison.OrdinalIgnoreCase)
            .Replace("{title}", title, StringComparison.OrdinalIgnoreCase);

        return SanitiseSegment(text);
    }

    private static bool HasCollision(
        string folder,
        string baseName,
        string ext,
        ExportFormat format,
        int pageCount) {

        if (format == ExportFormat.Pdf || pageCount <= 1) {
            return File.Exists(Path.Combine(folder, baseName + ext));
        }

        for (var i = 1; i <= pageCount; i++) {
            if (File.Exists(Path.Combine(folder, $"{baseName}_{i:D2}{ext}"))) {
                return true;
            }
        }

        return false;
    }
}
