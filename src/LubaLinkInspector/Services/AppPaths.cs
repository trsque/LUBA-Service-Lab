using System.Security.Cryptography;

namespace LubaLinkInspector.Services;

/// <summary>Single authoritative application-owned storage root. No writes to Documents.</summary>
internal static class AppPaths
{
    public const string ProductName = "LUBA Service Lab";
    public static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductName);
    public static string In(string child) => Path.Combine(Root, child);
    public static string In(string child, string subdir) => Path.Combine(Root, child, subdir);
    public static string In(string child, string subdir, string file) => Path.Combine(Root, child, subdir, file);
    public static string? MigrationWarning { get; private set; }

    /// <summary>Creates the stable data tree so empty application folders can also be represented in cloud-sync.</summary>
    public static void EnsureDataDirectories()
    {
        foreach (var directory in new[]
        {
            "Analyses", "Captures", "ChargingSessions", "Diagnostics", "ErrorHistory",
            "Logs", "Notifications", "Research", "Secrets", "Settings", "TestSessions"
        })
        {
            var path = In(directory);
            Directory.CreateDirectory(path);
            var marker = Path.Combine(path, ".keep");
            if (!File.Exists(marker)) File.WriteAllText(marker, "LUBA Service Lab data directory\n");
        }
    }

    /// <summary>
    /// Non-destructive, repeatable legacy copy before constructing any stores.
    /// Conflicts stay untouched. The old trees are NEVER deleted.
    /// </summary>
    public static void MigrateLegacy()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var oldLocal = Path.Combine(local, "LUBA Link Inspector");
        var oldRuns = Path.Combine(local, "LUBA Diagnostic Lab", "TestSessions");
        var oldRoaming = Path.Combine(roaming, "LUBA Link Inspector");
        var oldDiagnostics = Path.Combine(documents, "LUBA Link Inspector", "Diagnostics");
        try
        {
            CopyTree(oldLocal, Root);
            CopyTree(oldRuns, In("TestSessions"));
            CopyFile(Path.Combine(oldRoaming, "positioning-test-settings.json"),
                In("Settings", "positioning-test-settings.json"));
            CopyTree(oldDiagnostics, In("Diagnostics"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MigrationWarning = "Не удалось скопировать часть прежних данных: " + error.GetType().Name;
        }
    }

    private static void CopyTree(string source, string destination)
    {
        if (!Directory.Exists(source)) return;
        var attrs = File.GetAttributes(source);
        if ((attrs & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Legacy source directory is a reparse point");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.TopDirectoryOnly))
            CopyFile(file, Path.Combine(destination, Path.GetFileName(file)));
        foreach (var dir in Directory.EnumerateDirectories(source, "*", SearchOption.TopDirectoryOnly))
            CopyTree(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }

    private static void CopyFile(string source, string destination)
    {
        if (!File.Exists(source)) return;
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Legacy source file is a reparse point");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        if (File.Exists(destination))
        {
            // Existing destination data is authoritative, never overwritten.
            return;
        }
        var staging = destination + ".migrate_" + Guid.NewGuid().ToString("N");
        try
        {
            File.Copy(source, staging);
            using var original = File.OpenRead(source);
            using var copied = File.OpenRead(staging);
            if (!SHA256.HashData(original).AsSpan().SequenceEqual(SHA256.HashData(copied)))
                throw new IOException("Legacy migration checksum mismatch");
            File.Move(staging, destination, overwrite: false);
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }
}
