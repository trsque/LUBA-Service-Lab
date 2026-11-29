namespace LubaLinkInspector.Services;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Service Lab");

    public static string In(string relativePath) => Path.Combine(Root, relativePath);

    public static void MigrateLegacy()
    {
        Directory.CreateDirectory(Root);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        MigrateTree(Path.Combine(local, "LUBA Link Inspector"));
        MigrateTree(Path.Combine(local, "LUBA Diagnostic Lab"));
    }

    private static void MigrateTree(string legacyRoot)
    {
        if (!Directory.Exists(legacyRoot) ||
            string.Equals(legacyRoot, Root, StringComparison.OrdinalIgnoreCase)) return;

        foreach (var directory in Directory.EnumerateDirectories(legacyRoot, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(Root, Path.GetRelativePath(legacyRoot, directory)));

        foreach (var file in Directory.EnumerateFiles(legacyRoot, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(Root, Path.GetRelativePath(legacyRoot, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (!File.Exists(destination))
                File.Copy(file, destination, overwrite: false);
        }
    }
}
