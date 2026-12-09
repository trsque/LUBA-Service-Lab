using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class App : System.Windows.Application
{
    // Cloud sync is intentionally disabled for local-first workshop operation.
    private const bool CloudSyncEnabled = false;
    public static event Action<string>? CloudSyncStatusChanged;
    private int _fatalErrorHandled;
    private readonly CancellationTokenSource _cloudSyncCancellation = new();
    private Task? _cloudSyncLoop;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        GitHubCloudSyncService.ProgressChanged += status => CloudSyncStatusChanged?.Invoke(status);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            AppPaths.MigrateLegacy();
            AppPaths.EnsureDataDirectories();
            AppLogger.Info("application_started", new { args = e.Args, root = AppPaths.Root });
            CloudSyncStatusChanged?.Invoke("Облачная синхронизация отключена");
            var deletedLogs = new CloudSyncRetentionService().DeleteExpiredApplicationLogs();
            AppLogger.Info("application_log_retention_applied", new { deletedLogs });
            if (CloudSyncEnabled)
            {
                if (!GitHubTokenStore.HasToken)
                {
                    var tokenWindow = new GitHubTokenPromptWindow();
                    tokenWindow.ShowDialog();
                }
                await PullSettingsBeforeUiAsync();
            }
            else
            {
                AppLogger.Info("cloud_sync_disabled", new { reason = "local_first_mode" });
            }
            var window = new MainWindow();
            MainWindow = window;
            InstallUiJournal(window);
            window.Show();
            AppLogger.Info("main_window_shown", new { connected = false });
            if (CloudSyncEnabled)
                _cloudSyncLoop = Task.Run(() => RunCloudSyncLoopAsync(_cloudSyncCancellation.Token));
        }
        catch (Exception error)
        {
            AppLogger.Error("startup_failed", error);
            ShowFatalError("Ошибка создания главного окна", error);
        }
    }

    private static async Task PullSettingsBeforeUiAsync()
    {
        var localPath = AppPaths.In("Settings", "app-settings.json");
        try
        {
            var sync = new GitHubCloudSyncService();
            if (!sync.IsConfigured)
            {
                AppLogger.Info("cloud_settings_pull_skipped", new { reason = "not_configured", path = localPath });
                return;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var pulled = await sync.PullSettingsAsync(localPath, timeout.Token);
            AppLogger.Info("cloud_settings_pull_completed", new { pulled, path = localPath });
        }
        catch (OperationCanceledException)
        {
            AppLogger.Warning("cloud_settings_pull_timeout", new { path = localPath });
        }
        catch (Exception error)
        {
            // Local settings remain authoritative when cloud access is unavailable.
            AppLogger.Warning("cloud_settings_pull_failed", new { path = localPath, error = error.Message });
        }
    }

    private static void InstallUiJournal(Window window)
    {
        window.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((_, args) =>
        {
            if (args.OriginalSource is System.Windows.Controls.Primitives.ButtonBase button)
                AppLogger.Info("ui_click", new { control = ControlName(button), type = button.GetType().Name });
        }));
        window.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, args) =>
        {
            if (args.OriginalSource is ToggleButton toggle)
                AppLogger.Info("ui_toggle", new { control = ControlName(toggle), value = true });
        }));
        window.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler((_, args) =>
        {
            if (args.OriginalSource is ToggleButton toggle)
                AppLogger.Info("ui_toggle", new { control = ControlName(toggle), value = false });
        }));
        window.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, args) =>
        {
            if (args.OriginalSource is Selector selector && args.AddedItems.Count > 0)
                AppLogger.Info("ui_selection", new { control = ControlName(selector), selected = args.AddedItems.Count });
        }));
        window.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.LostFocusEvent, new RoutedEventHandler((_, args) =>
        {
            if (args.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase textBox)
                AppLogger.Info("ui_text_committed", new { control = ControlName(textBox), length = textBox is System.Windows.Controls.TextBox input ? input.Text.Length : 0 });
        }));
    }

    private static string ControlName(FrameworkElement control) =>
        string.IsNullOrWhiteSpace(control.Name) ? control.GetType().Name : control.Name;

    protected override void OnExit(ExitEventArgs e)
    {
        AppLogger.Info("application_exiting", new { exitCode = e.ApplicationExitCode });
        _cloudSyncCancellation.Cancel();
        if (CloudSyncEnabled)
        {
            try
            {
                Task.Run(async () =>
                {
                    try
                    {
                        CloudSyncStatusChanged?.Invoke("Синхронизация: выполняется");
                        var uploaded = await new GitHubCloudSyncService().PushApplicationDataAsync();
                        AppLogger.Info("cloud_sync_on_exit_completed", new { uploaded });
                    }
                    catch (Exception error) { CloudSyncStatusChanged?.Invoke("Синхронизация: ошибка"); AppLogger.Error("cloud_sync_on_exit_failed", error); }
                }).Wait(TimeSpan.FromSeconds(20));
            }
            catch { }
        }
        _cloudSyncCancellation.Dispose();
        base.OnExit(e);
    }

    private static async Task RunCloudSyncLoopAsync(CancellationToken cancellationToken)
    {
        var sync = new GitHubCloudSyncService();
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                CloudSyncStatusChanged?.Invoke("Синхронизация: выполняется");
                var uploaded = await sync.PushApplicationDataAsync(cancellationToken);
                    // Final totals are reported by GitHubCloudSyncService.
                if (uploaded > 0) AppLogger.Info("cloud_sync_completed", new { uploaded });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception error) { CloudSyncStatusChanged?.Invoke("Синхронизация: ошибка"); AppLogger.Error("cloud_sync_failed", error); }
            try { await Task.Delay(TimeSpan.FromMinutes(5), cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLogger.Error("dispatcher_unhandled_exception", e.Exception);
        e.Handled = true;
        ShowFatalError("Необработанная ошибка интерфейса", e.Exception);
    }

    private void OnAppDomainUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        var error = e.ExceptionObject as Exception ??
                    new InvalidOperationException(e.ExceptionObject?.ToString() ?? "Неизвестная критическая ошибка");
        AppLogger.Error("appdomain_unhandled_exception", error);
        var path = WriteCrashReport("Критическая ошибка процесса", error);
        TryShowEmergencyMessage(error, path);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        AppLogger.Error("unobserved_task_exception", e.Exception);
        WriteCrashReport("Необработанная ошибка фоновой операции", e.Exception);
        e.SetObserved();
    }

    private void ShowFatalError(string stage, Exception error)
    {
        if (Interlocked.Exchange(ref _fatalErrorHandled, 1) != 0) return;
        var path = WriteCrashReport(stage, error);
        TryShowEmergencyMessage(error, path);
        Shutdown(-1);
    }

    private static string? WriteCrashReport(string stage, Exception error)
    {
        try
        {
            var directory = Path.Combine(
                AppPaths.Root, "CrashLogs");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"crash_{DateTime.Now:yyyyMMdd_HHmmss_fff}.log");
            var report = new StringBuilder()
                .AppendLine("LUBA Service Lab — crash report")
                .AppendLine($"Time: {DateTimeOffset.Now:O}")
                .AppendLine($"Stage: {stage}")
                .AppendLine($"App version: {typeof(App).Assembly.GetName().Version}")
                .AppendLine($"OS: {Environment.OSVersion}")
                .AppendLine($"64-bit process: {Environment.Is64BitProcess}")
                .AppendLine($".NET: {Environment.Version}")
                .AppendLine()
                .AppendLine(error.ToString())
                .ToString();
            File.WriteAllText(path, report, Encoding.UTF8);
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static void TryShowEmergencyMessage(Exception error, string? path)
    {
        try
        {
            var location = path is null
                ? "Не удалось сохранить аварийный журнал."
                : $"Отчёт сохранён:\n{path}";
            System.Windows.MessageBox.Show(
                $"Приложение не смогло продолжить запуск.\n\n{error.GetType().Name}: {error.Message}\n\n{location}",
                "LUBA Service Lab — ошибка запуска",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // Last-resort path: the report has already been written when possible.
        }
    }
}
