using System.Security.Cryptography;
using System.Text;

namespace LubaLinkInspector.Services;

public static class GitHubTokenStore
{
    private static string TokenPath => AppPaths.In("settings/github-token.bin");

    public static bool HasToken => !string.IsNullOrWhiteSpace(Load());

    public static string? Load()
    {
        try
        {
            if (!File.Exists(TokenPath)) return null;
            var protectedBytes = File.ReadAllBytes(TokenPath);
            var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes).Trim();
        }
        catch { return null; }
    }

    public static void Save(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("Token is empty.", nameof(token));
        Directory.CreateDirectory(Path.GetDirectoryName(TokenPath)!);
        var bytes = Encoding.UTF8.GetBytes(token.Trim());
        var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(TokenPath, protectedBytes);
    }
}
