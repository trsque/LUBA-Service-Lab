using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace LubaLinkInspector.Services;

public sealed record ServiceAccountCredentials(string Username, string Password);

/// <summary>
/// Stores the Mammotion service-account password encrypted for the current Windows user.
/// The clear-text password is never written to disk or to diagnostic logs.
/// </summary>
public sealed class ServiceAccountCredentialStore
{
    private const uint CryptProtectUiForbidden = 0x1;
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Link Inspector", "mammotion-service-account.json");

    public ServiceAccountCredentials? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var stored = JsonSerializer.Deserialize<StoredCredentials>(File.ReadAllText(FilePath));
            if (stored is null || string.IsNullOrWhiteSpace(stored.Username) ||
                string.IsNullOrWhiteSpace(stored.ProtectedPassword)) return null;
            var protectedBytes = Convert.FromBase64String(stored.ProtectedPassword);
            var clearBytes = Unprotect(protectedBytes);
            try
            {
                var password = Encoding.UTF8.GetString(clearBytes);
                return string.IsNullOrWhiteSpace(password)
                    ? null
                    : new ServiceAccountCredentials(stored.Username.Trim(), password);
            }
            finally
            {
                Array.Clear(clearBytes);
            }
        }
        catch
        {
            // A damaged or user-copied credential file must never block application startup.
            return null;
        }
    }

    public void Save(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Нельзя сохранить пустые данные сервисной учётной записи.");
        var clearBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            var protectedBytes = Protect(clearBytes);
            var data = new StoredCredentials(username.Trim(), Convert.ToBase64String(protectedBytes));
            var directory = Path.GetDirectoryName(FilePath)!;
            Directory.CreateDirectory(directory);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(data, _jsonOptions), Encoding.UTF8);
            File.Move(temporary, FilePath, true);
        }
        finally
        {
            Array.Clear(clearBytes);
        }
    }

    public void Delete()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }

    private static byte[] Protect(byte[] clearBytes) => Transform(clearBytes, true);
    private static byte[] Unprotect(byte[] protectedBytes) => Transform(protectedBytes, false);

    private static byte[] Transform(byte[] input, bool protect)
    {
        var inputBlob = new DataBlob();
        var outputBlob = new DataBlob();
        try
        {
            inputBlob.Size = input.Length;
            inputBlob.Data = Marshal.AllocHGlobal(input.Length);
            Marshal.Copy(input, 0, inputBlob.Data, input.Length);
            var succeeded = protect
                ? CryptProtectData(ref inputBlob, "LUBA Service Lab · Mammotion Service", IntPtr.Zero,
                    IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outputBlob)
                : CryptUnprotectData(ref inputBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    IntPtr.Zero, CryptProtectUiForbidden, out outputBlob);
            if (!succeeded) throw new Win32Exception(Marshal.GetLastWin32Error());
            var result = new byte[outputBlob.Size];
            Marshal.Copy(outputBlob.Data, result, 0, outputBlob.Size);
            return result;
        }
        finally
        {
            if (inputBlob.Data != IntPtr.Zero)
            {
                for (var index = 0; index < inputBlob.Size; index++) Marshal.WriteByte(inputBlob.Data, index, 0);
                Marshal.FreeHGlobal(inputBlob.Data);
            }
            if (outputBlob.Data != IntPtr.Zero) LocalFree(outputBlob.Data);
        }
    }

    private sealed record StoredCredentials(string Username, string ProtectedPassword);

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob dataIn, string description,
        IntPtr optionalEntropy, IntPtr reserved, IntPtr prompt, uint flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description,
        IntPtr optionalEntropy, IntPtr reserved, IntPtr prompt, uint flags, out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);
}
