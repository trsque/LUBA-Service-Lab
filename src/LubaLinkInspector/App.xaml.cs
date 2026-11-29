using System.Text;
using System.Windows;
using System.Windows.Threading;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class App : System.Windows.Application
{
    private int _fatalErrorHandled;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            AppPaths.MigrateLegacy();
            _ = new CloudSyncRetentionService().DeleteExpiredApplicationLogs();
            var window = new MainWindow();
            MainWindow = window;
            window.Show();
            _ = Task.Run(async () =>
            {
                try { await new GitHubCloudSyncService().PushApplicationDataAsync(); }
                catch { /* Cloud sync must never prevent the application from starting. */ }
            });
        }
        catch (Exception error)
        {
            ShowFatalError("Ошибка создания главного окна", error);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        ShowFatalError("Необработанная ошибка интерфейса", e.Exception);
    }

    private void OnAppDomainUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        var error = e.ExceptionObject as Exception ??
                    new InvalidOperationException(e.ExceptionObject?.ToString() ?? "Неизвестная критическая ошибка");
        var path = WriteCrashReport("Критическая ошибка процесса", error);
        TryShowEmergencyMessage(error, path);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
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
