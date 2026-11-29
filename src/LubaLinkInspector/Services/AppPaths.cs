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
    }
}
