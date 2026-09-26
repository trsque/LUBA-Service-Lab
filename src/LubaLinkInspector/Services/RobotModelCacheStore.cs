using System.Text.Json;

namespace LubaLinkInspector.Services;

public sealed class RobotModelCacheStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Link Inspector", "robot-model-cache.json");
    private readonly object _sync = new();
    private Dictionary<string, CacheEntry>? _entries;

    public string? TryGet(ulong address, string? deviceName)
    {
        lock (_sync)
        {
            EnsureLoaded();
            var addressKey = AddressKey(address);
            if (_entries!.TryGetValue(addressKey, out var byAddress) && !string.IsNullOrWhiteSpace(byAddress.ProductModelName))
                return byAddress.ProductModelName;
            var name = NormalizeName(deviceName);
            if (name.Length == 0) return null;
            return _entries.Values
                .Where(item => string.Equals(item.DeviceName, name, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => item.UpdatedAt)
                .Select(item => item.ProductModelName)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        }
    }

    public void Save(ulong address, string? deviceName, string? productModelName)
    {
        var model = Models.RobotProfileCatalog.NormalizeProductName(productModelName);
        if (string.IsNullOrWhiteSpace(model)) return;
        lock (_sync)
        {
            EnsureLoaded();
            _entries![AddressKey(address)] = new CacheEntry(NormalizeName(deviceName), model, DateTimeOffset.UtcNow);
            Persist();
        }
    }

    private void EnsureLoaded()
    {
        if (_entries is not null) return;
        try
        {
            _entries = File.Exists(_path)
                ? JsonSerializer.Deserialize<Dictionary<string, CacheEntry>>(File.ReadAllText(_path))
                  ?? new(StringComparer.OrdinalIgnoreCase)
                : new(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            _entries = new(StringComparer.OrdinalIgnoreCase);
        }
        if (_entries.Comparer != StringComparer.OrdinalIgnoreCase)
            _entries = new Dictionary<string, CacheEntry>(_entries, StringComparer.OrdinalIgnoreCase);
    }

    private void Persist()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(_entries, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, _path, true);
    }

    private static string AddressKey(ulong address) => $"addr:{address:X12}";
    private static string NormalizeName(string? value) => (value ?? string.Empty).Trim();
    private sealed record CacheEntry(string DeviceName, string ProductModelName, DateTimeOffset UpdatedAt);
}
