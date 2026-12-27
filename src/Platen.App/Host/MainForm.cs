using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Platen.App.Api;

namespace Platen.App.Host;

public sealed class MainForm : Form {
    private readonly WebView2 webView = new();
    private readonly LocalApiServer apiServer;
    private readonly string? initialThemeOverride;
    private readonly string? screenshotOutputPath;

    public MainForm(
        LocalApiServer apiServer,
        string? initialThemeOverride = null,
        string? screenshotOutputPath = null) {

        this.apiServer = apiServer;
        this.initialThemeOverride = initialThemeOverride;
        this.screenshotOutputPath = screenshotOutputPath;

        Text = "Platen";
        Width = 1380;
        Height = 860;
        MinimumSize = new Size(1020, 640);
        StartPosition = FormStartPosition.CenterScreen;

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Platen.ico");
        if (File.Exists(iconPath)) {
            Icon = new Icon(iconPath);
        }

        webView.Dock = DockStyle.Fill;
        Controls.Add(webView);

        Load += OnFormLoadAsync;
        FormClosing += OnFormClosing;
    }

    public void ApplyTheme(string theme) {
        var dark = !string.Equals(theme, "day", StringComparison.OrdinalIgnoreCase);

        if (InvokeRequired) {
            BeginInvoke(() => NativeWindowHelper.ApplyTitlebarTheme(this, dark));
            return;
        }

        NativeWindowHelper.ApplyTitlebarTheme(this, dark);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e) {
        if (!string.IsNullOrWhiteSpace(screenshotOutputPath)) {
            return;
        }

        if (apiServer.IsScanning) {
            var answer = MessageBox.Show(
                this,
                "A scan is running. Cancel the scan and close Platen?",
                "Cancel scan?",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (answer != DialogResult.OK) {
                e.Cancel = true;
            }

            return;
        }

        if (apiServer.HasUnsavedChanges) {
            var count = apiServer.UnsavedPageCount;
            var answer = MessageBox.Show(
                this,
                $"You have {count} unsaved scanned page{(count == 1 ? "" : "s")}. Close without saving?",
                "Close without saving?",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (answer != DialogResult.OK) {
                e.Cancel = true;
            }
        }
    }

    private async void OnFormLoadAsync(object? sender, EventArgs e) {
        try {
            var activeTheme = initialThemeOverride ?? apiServer.CurrentSettings.Theme;
            ApplyTheme(activeTheme);

            var userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Platen",
                "WebView2");

            Directory.CreateDirectory(userDataDir);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
            await webView.EnsureCoreWebView2Async(env);

            var settings = webView.CoreWebView2.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;

            webView.CoreWebView2.NavigationStarting += OnNavigationStarting;
            webView.CoreWebView2.NewWindowRequested += OnNewWindowRequested;
            webView.CoreWebView2.PermissionRequested += OnPermissionRequested;
            webView.NavigationCompleted += OnNavigationCompletedAsync;

            var url = $"{apiServer.BaseUrl}/";
            if (!string.IsNullOrWhiteSpace(initialThemeOverride)) {
                url += $"?theme={Uri.EscapeDataString(initialThemeOverride)}";
            }

            webView.Source = new Uri(url);
        } catch (Exception ex) {
            MessageBox.Show(
                this,
                $"Platen could not start its interface. Check that Microsoft Edge WebView2 Runtime is installed.\n\n{ex.Message}",
                "Could not start Platen",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            Close();
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e) {
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.GetLeftPart(UriPartial.Authority), apiServer.BaseUrl, StringComparison.OrdinalIgnoreCase)) {
            e.Cancel = true;
        }
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e) {
        e.Handled = true;
    }

    private static void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e) {
        e.State = CoreWebView2PermissionState.Deny;
    }

    private async void OnNavigationCompletedAsync(object? sender, CoreWebView2NavigationCompletedEventArgs e) {
        try {
            if (!e.IsSuccess) {
                return;
            }

            var currentUri = webView.Source?.GetLeftPart(UriPartial.Authority);
            if (!string.Equals(currentUri, apiServer.BaseUrl, StringComparison.OrdinalIgnoreCase)) {
                return;
            }

            var authMessage = JsonSerializer.Serialize(new {
                type = "platen-auth",
                token = apiServer.SessionToken
            });

            webView.CoreWebView2.PostWebMessageAsJson(authMessage);

            if (string.IsNullOrWhiteSpace(screenshotOutputPath)) {
                return;
            }

            await Task.Delay(2400);

            var dir = Path.GetDirectoryName(screenshotOutputPath);
            if (!string.IsNullOrWhiteSpace(dir)) {
                Directory.CreateDirectory(dir);
            }

            await using (var fs = File.Create(screenshotOutputPath)) {
                await webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
            }

            Close();
        } catch (Exception ex) {
            if (!string.IsNullOrWhiteSpace(screenshotOutputPath)) {
                Console.Error.WriteLine(ex.Message);
                Close();
            }
        }
    }
}
