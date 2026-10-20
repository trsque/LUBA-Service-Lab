using System.Security.Cryptography;

namespace LubaLinkInspector.Services;

/// <summary>Single product-owned data root and conservative copy-only legacy migration.</summary>
public static class AppPaths
{
    public const string ProductName = "LUBA Service Lab";
    public static string DataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductName);
    public static string InLocal(params string[] parts)
        => Path.Combine(new[] { DataRoot }.Concat(parts).ToArray());

    private static int _attempted;
    public static void EnsureMigrated()
    {
        if (Interlocked.Exchange(ref _attempted, 1) != 0) return;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        CopyLegacyTree(Path.Combine(local, "LUBA Link Inspector"), DataRoot);
        CopyLegacyTree(Path.Combine(local, "LUBA Diagnostic Lab", "TestSessions"), InLocal("TestSessions"));
        CopyLegacyFile(Path.Combine(roaming, "LUBA Link Inspector", "positioning-test-settings.json"),
            InLocal("Settings", "positioning-test-settings.json"));
        // Only app-owned error logs, never unrequested Documents/Logs exports.
        CopyLegacyTree(Path.Combine(documents, "LUBA Link Inspector", "Diagnostics"), InLocal("Diagnostics"));
    }

    /// <summary>Copy only. Never follow reparse points or delete/overwrite user data.</summary>
    public static void CopyLegacyTree(string sourceRoot, string destinationRoot)
    {
        if (!Directory.Exists(sourceRoot)) return;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", options))
        {
            var rel = Path.GetRelativePath(sourceRoot, source);
            if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) continue;
            CopyLegacyFile(source, Path.Combine(destinationRoot, rel));
        }
    }

    public static void CopyLegacyFile(string source, string destination)
    {
        if (!File.Exists(source) || (File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0 ||
            File.Exists(destination)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temp = destination + ".migration-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(source, temp, false);
            using var src = File.OpenRead(source);
            using var dst = File.OpenRead(temp);
            if (!SHA256.HashData(src).AsSpan().SequenceEqual(SHA256.HashData(dst)))
                throw new IOException("Legacy migration: checksum mismatch.");
            if (!File.Exists(destination)) File.Move(temp, destination);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
        }
    }
}
