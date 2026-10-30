using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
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
    private TaskCompletionSource<bool>? _readySignal;

    public Visual3DPanel() => InitializeComponent();

    public Task<bool> StartAsync() => _startTask ??= StartCoreAsync();

    private async Task<bool> StartCoreAsync()
    {
        try
        {
            FallbackText.Text = "Подготовка локальных ресурсов 3D…";
            var contentFolder = ExtractBundledAssets();
            // A collapsed CompositionControl can wait indefinitely for its WebView2
            // controller. Keep the browser visible under the opaque WPF fallback.
            VisualBrowser.Visibility = Visibility.Visible;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
            FallbackText.Text = "Запуск Microsoft Edge WebView2 Runtime…";
            var dataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LUBA Service Lab", "WebView2Profile");
            Directory.CreateDirectory(dataFolder);
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: dataFolder)
                .WaitAsync(TimeSpan.FromSeconds(25));
            await VisualBrowser.EnsureCoreWebView2Async(environment)
                .WaitAsync(TimeSpan.FromSeconds(25));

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
            _readySignal = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationCompleted += (_, args) =>
            {
                if (args.IsSuccess) return;
                FallbackText.Text = "Не удалось загрузить локальную 3D-страницу: " +
                                    args.WebErrorStatus;
                _readySignal?.TrySetResult(false);
            };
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
                        _readySignal?.TrySetResult(true);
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
                _readySignal?.TrySetResult(false);
            };
            FallbackText.Text = "Загрузка 3D-сцены…";
            core.Navigate("https://" + VirtualHost + "/index.html");
            _initialized = true;
            // NavigationComplete alone is not enough: Three.js may fail to import or
            // initialise WebGL. Wait for the JS-side renderer-ready handshake.
            var sceneReady = await _readySignal.Task.WaitAsync(TimeSpan.FromSeconds(25));
            if (!sceneReady)
                throw new InvalidOperationException(FallbackText.Text);
            return true;
        }
        catch (Exception error)
        {
            _startTask = null;
            _ready = _initialized = false;
            // Do not hide the browser during an in-flight controller startup. The
            // outer WPF panel is hidden by the caller when returning to Professional.
            VisualFallback.Visibility = Visibility.Visible;
            FallbackText.Text = "3D-режим недоступен: " + error.Message +
                                "\nПроверьте Microsoft Edge WebView2 Runtime и поддержку WebGL.";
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
