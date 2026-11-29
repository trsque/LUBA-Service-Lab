namespace LubaLinkInspector.Services;

/// <summary>Applies the retention policy to high-volume application logs only.</summary>
public sealed class CloudSyncRetentionService
{
    public static readonly TimeSpan ApplicationLogRetention = TimeSpan.FromDays(3);

    private static readonly string[] ApplicationLogDirectories =
    [
        "Logs",
        "CrashLogs",
        "Diagnostics"
    ];

    public int DeleteExpiredApplicationLogs(DateTimeOffset? now = null)
    {
        var cutoff = (now ?? DateTimeOffset.Now) - ApplicationLogRetention;
        var deleted = 0;
        foreach (var directoryName in ApplicationLogDirectories)
        {
            var directory = AppPaths.In(directoryName);
            if (!Directory.Exists(directory)) continue;
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) >= cutoff.UtcDateTime) continue;
                    File.Delete(file);
                    deleted++;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        return deleted;
    }
}
