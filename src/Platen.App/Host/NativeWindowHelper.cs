using System.Diagnostics;
using System.Runtime.InteropServices;
using Platen.Core.Imaging;
using SkiaSharp;

namespace Platen.App.Host;

public static partial class NativeWindowHelper {
    private const int DwmwaUseImmersiveDarkMode = 20;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attr,
        ref int attrValue,
        int attrSize);

    public static void ApplyTitlebarTheme(Form form, bool darkMode) {
        if (!form.IsHandleCreated) {
            return;
        }

        var enabled = darkMode ? 1 : 0;
        _ = DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
        form.BackColor = darkMode
            ? System.Drawing.Color.FromArgb(18, 22, 28)
            : System.Drawing.Color.FromArgb(241, 244, 248);
    }

    public static string? PickFolder(Form owner, string initialFolder) {
        string? result = null;

        owner.Invoke(() => {
            using var dialog = new FolderBrowserDialog {
                Description = "Choose default save folder",
                UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(initialFolder) ? initialFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };

            if (dialog.ShowDialog(owner) == DialogResult.OK) {
                result = dialog.SelectedPath;
            }
        });

        return result;
    }

    public static string? PickSavePath(Form owner, string initialFolder, string defaultFileName, string filter) {
        string? result = null;

        owner.Invoke(() => {
            using var dialog = new SaveFileDialog {
                InitialDirectory = Directory.Exists(initialFolder) ? initialFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                FileName = defaultFileName,
                Filter = filter,
                AddExtension = true,
                OverwritePrompt = true
            };

            if (dialog.ShowDialog(owner) == DialogResult.OK) {
                result = dialog.FileName;
            }
        });

        return result;
    }

    public static string[] PickImportFiles(Form owner) {
        string[] files = [];

        owner.Invoke(() => {
            using var dialog = new OpenFileDialog {
                Title = "Import images",
                Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp;*.webp|All files|*.*",
                Multiselect = true
            };

            if (dialog.ShowDialog(owner) == DialogResult.OK) {
                files = dialog.FileNames;
            }
        });

        return files;
    }

    public static void CopyImageToClipboard(Form owner, SKBitmap image) {
        var pngBytes = SkiaHelpers.EncodePng(image);
        using var ms = new MemoryStream(pngBytes);

        owner.Invoke(() => {
            using var bitmap = new System.Drawing.Bitmap(ms);
            Clipboard.SetImage(bitmap);
        });
    }

    public static void CopyTextToClipboard(Form owner, string text) {
        owner.Invoke(() => {
            if (!string.IsNullOrEmpty(text)) {
                Clipboard.SetText(text);
            }
        });
    }

    public static void OpenFileOrFolder(string path, bool revealInFolder) {
        if (string.IsNullOrWhiteSpace(path)) {
            return;
        }

        if (revealInFolder) {
            if (File.Exists(path)) {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            } else if (Directory.Exists(path)) {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }

            return;
        }

        if (File.Exists(path) || Directory.Exists(path)) {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
    }
}
