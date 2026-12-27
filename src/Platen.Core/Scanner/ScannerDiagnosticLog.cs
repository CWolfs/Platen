namespace Platen.Core.Scanner;

public sealed class ScannerDiagnosticLog {
    private const long MaxBytes = 256 * 1024;

    private readonly object syncLock = new();
    private readonly string logPath;

    public ScannerDiagnosticLog(string? customPath = null) {
        if (!string.IsNullOrWhiteSpace(customPath)) {
            logPath = customPath;
            return;
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        logPath = Path.Combine(localAppData, "Platen", "scanner.log");
    }

    public string LogPath => logPath;

    public void Write(string category, string message) {
        try {
            lock (syncLock) {
                var dir = Path.GetDirectoryName(logPath);
                if (!string.IsNullOrWhiteSpace(dir)) {
                    Directory.CreateDirectory(dir);
                }

                if (File.Exists(logPath) && new FileInfo(logPath).Length > MaxBytes) {
                    var backup = logPath + ".1";
                    File.Move(logPath, backup, overwrite: true);
                }

                var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{category}] {message}{Environment.NewLine}";
                File.AppendAllText(logPath, line);
            }
        } catch {
            // Diagnostics must never interrupt scanning.
        }
    }
}
