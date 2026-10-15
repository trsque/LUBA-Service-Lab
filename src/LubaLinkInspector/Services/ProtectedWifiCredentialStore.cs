using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LubaLinkInspector.Services;

/// <summary>
/// Per-SSID Wi-Fi credentials encrypted at rest with the current Windows user's DPAPI key.
/// Never serialize the plaintext password, export this file or include it in diagnostic archives.
/// </summary>
internal sealed class ProtectedWifiCredentialStore
{
    private readonly string _filePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Link Inspector", "Secrets", "wifi-credentials.dpapi.json");

    private Dictionary<string, string> Read()
    {
        try
        {
            return File.Exists(_filePath)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_filePath))
                  ?? new(StringComparer.Ordinal)
                : new(StringComparer.Ordinal);
        }
        catch (JsonException) { return new(StringComparer.Ordinal); }
        catch (IOException) { return new(StringComparer.Ordinal); }
        catch (UnauthorizedAccessException) { return new(StringComparer.Ordinal); }
    }

    public bool TryGet(string ssid, out string password)
    {
        password = string.Empty;
        if (string.IsNullOrEmpty(ssid) || !Read().TryGetValue(ssid, out var ciphertext)) return false;
        try
        {
            var ciphertextBytes = Convert.FromBase64String(ciphertext);
            var plaintext = ProtectedData.Unprotect(ciphertextBytes, null, DataProtectionScope.CurrentUser);
            password = Encoding.UTF8.GetString(plaintext);
            CryptographicOperations.ZeroMemory(plaintext);
            return true;
        }
        catch (Exception error) when (error is CryptographicException or FormatException)
        {
            return false;
        }
    }

    public void Save(string ssid, string password)
    {
        if (string.IsNullOrEmpty(ssid) || string.IsNullOrEmpty(password))
            throw new ArgumentException("SSID and password must be nonempty.");
        var bytes = Encoding.UTF8.GetBytes(password);
        byte[] sealedBytes;
        try { sealedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        var entries = Read();
        entries[ssid] = Convert.ToBase64String(sealedBytes);
        Write(entries);
    }

    public void Forget(string ssid)
    {
        var entries = Read();
        if (entries.Remove(ssid)) Write(entries);
    }

    private void Write(Dictionary<string, string> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        var temp = _filePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries));
        File.Move(temp, _filePath, true);
    }
}
