using System.Text.Json;

namespace LubaLinkInspector.Services;

/// <summary>Always-on application journal. It is independent of robot/BLE connectivity.</summary>
public static class AppLogger
{
    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static readonly DateTimeOffset ProcessStartedAt = DateTimeOffset.Now;
    private static readonly string SessionId = Guid.NewGuid().ToString("N");

    public static string CurrentLogPath => AppPaths.In(Path.Combine("Logs", $"app-{DateTime.Now:yyyy-MM-dd}.log"));

    public static void Info(string eventName, object? data = null) => Write("INFO", eventName, data);
    public static void Debug(string eventName, object? data = null) => Write("DEBUG", eventName, data);
    public static void Raw(string eventName, string payload, object? data = null) => Write("RAW", eventName, new { payload, data });
    public static void Warning(string eventName, object? data = null) => Write("WARN", eventName, data);
    public static void Error(string eventName, Exception error, object? data = null) =>
        Write("ERROR", eventName, new { error = error.ToString(), data });

    private static void Write(string level, string eventName, object? data)
    {
        try
        {
            var record = new
            {
                time = DateTimeOffset.Now,
                level,
                eventName,
                data,
                processId = Environment.ProcessId,
                version = typeof(AppLogger).Assembly.GetName().Version?.ToString(),
                sessionId = SessionId, machine = Environment.MachineName, user = Environment.UserName,
                os = Environment.OSVersion.VersionString, processUptimeMs = (long)(DateTimeOffset.Now - ProcessStartedAt).TotalMilliseconds,
                threadId = Environment.CurrentManagedThreadId, is64BitProcess = Environment.Is64BitProcess
            };
            var line = JsonSerializer.Serialize(record, Json) + Environment.NewLine;
            lock (Sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CurrentLogPath)!);
                File.AppendAllText(CurrentLogPath, line);
            }
        }
        catch
        {
            // Logging must never prevent the application from working.
        }
    }
}
