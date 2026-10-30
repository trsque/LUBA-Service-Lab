using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace LubaLinkInspector.Controls;

/// <summary>
/// Visual-only local WebView2 surface. Receives read-only state and never accepts
/// hardware commands, navigation, external URLs or arbitrary host messages.
/// </summary>
public partial class Visual3DPanel : System.Windows.Controls.UserControl
{
    private const string VirtualHost = "luba-visual.invalid";
    private bool _ready;
    private bool _initialized;
    private Task<bool>? _startTask;
    private string? _pendingSnapshot;

    public Visual3DPanel() => InitializeComponent();

    public Task<bool> StartAsync() => _startTask ??= StartCoreAsync();

    private async Task<bool> StartCoreAsync()
    {
        try
        {
            var contentFolder = ExtractBundledAssets();
            var dataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LUBA Service Lab", "WebView2Profile");
            Directory.CreateDirectory(dataFolder);
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: dataFolder);
            await VisualBrowser.EnsureCoreWebView2Async(environment);

            var core = VisualBrowser.CoreWebView2 ??
                throw new InvalidOperationException("WebView2 Core not initialized");
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = true;
            core.SetVirtualHostNameToFolderMapping(
                VirtualHost, contentFolder, CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting += (_, args) =>
            {
                // Only the compiled offline bundle is permitted.
                if (!args.Uri.StartsWith("https://" + VirtualHost + "/", StringComparison.OrdinalIgnoreCase))
                    args.Cancel = true;
            };
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.WebMessageReceived += (_, args) =>
            {
                if (!string.Equals(args.Source, "https://" + VirtualHost + "/index.html",
                    StringComparison.OrdinalIgnoreCase))
                    return;
                // Only accept the fixed ready signal; never dispatch JS -> robot commands.
                try
                {
                    using var message = JsonDocument.Parse(args.WebMessageAsJson);
                    if (message.RootElement.TryGetProperty("type", out var type) &&
                        type.GetString() == "ready")
                    {
                        _ready = true;
                        VisualFallback.Visibility = Visibility.Collapsed;
                        if (_pendingSnapshot is { } payload)
                            core.PostWebMessageAsJson(payload);
                    }
                }
                catch (JsonException) { /* untrusted message ignored */ }
            };
            core.ProcessFailed += (_, _) =>
            {
                _ready = false;
                VisualFallback.Visibility = Visibility.Visible;
                FallbackText.Text = "3D-процесс завершился. Переключитесь в Professional Dashboard.";
            };
            VisualBrowser.Visibility = Visibility.Visible;
            core.Navigate("https://" + VirtualHost + "/index.html");
            _initialized = true;
            return true;
        }
        catch (Exception error)
        {
            _startTask = null;
            _ready = _initialized = false;
            VisualBrowser.Visibility = Visibility.Collapsed;
            VisualFallback.Visibility = Visibility.Visible;
            FallbackText.Text = "3D-режим недоступен: " + error.Message +
                                "\nПроверьте наличие Microsoft Edge WebView2 Runtime.";
            return false;
        }
    }

    public void DisplaySnapshot(string json)
    {
        _pendingSnapshot = json;
        if (_ready && _initialized && VisualBrowser.CoreWebView2 is { } core)
            core.PostWebMessageAsJson(json);
    }

    public void Pause()
    {
        if (_ready && VisualBrowser.CoreWebView2 is { } core)
            core.PostWebMessageAsJson("{\"type\":\"pause\"}");
    }

    private static string ExtractBundledAssets()
    {
        var assembly = typeof(Visual3DPanel).Assembly;
        var version = assembly.GetName().Version?.ToString() ?? "development";
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LUBA Service Lab", "Visual3D", version);
        Directory.CreateDirectory(folder);

        foreach (var file in new[] { "index.html", "app.js" })
        {
            var resourceName = "Visual3D." + file;
            using var source = assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException("Embedded offline asset is missing: " + resourceName);
            var destination = Path.Combine(folder, file);
            using var target = File.Create(destination);
            source.CopyTo(target);
        }
        return folder;
    }
}
