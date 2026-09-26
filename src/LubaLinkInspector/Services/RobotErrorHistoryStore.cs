using System.Text.Json;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

/// <summary>Накопительная история по стабильному идентификатору робота.</summary>
public sealed class RobotErrorHistoryStore
{
    private readonly JsonSerializerOptions _options = new() { WriteIndented = true };
    private string? _stableKey;
    private string _robotName = "LUBA";

    public void SetRobot(RobotIdentity identity)
    {
        _stableKey = Sanitize(identity.StableKey);
        _robotName = identity.RobotName;
    }

    public RobotErrorHistorySnapshot Load()
    {
        if (string.IsNullOrWhiteSpace(_stableKey)) return new RobotErrorHistorySnapshot([], null, null, []);
        return LoadBySanitizedKey(_stableKey);
    }

    public RobotErrorHistorySnapshot LoadFor(RobotIdentity identity) =>
        LoadBySanitizedKey(Sanitize(identity.StableKey));

    private RobotErrorHistorySnapshot LoadBySanitizedKey(string stableKey)
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LUBA Link Inspector", "ErrorHistory", stableKey + ".json");
            if (!File.Exists(path)) return new RobotErrorHistorySnapshot([], null, null, []);
            var record = JsonSerializer.Deserialize<StoredHistory>(File.ReadAllText(path), _options);
            return record is null
                ? new RobotErrorHistorySnapshot([], null, null, [])
                : new RobotErrorHistorySnapshot(record.Entries, record.DeclaredCount, record.FormatVersion, []);
        }
        catch { return new RobotErrorHistorySnapshot([], null, null, []); }
    }

    public RobotErrorHistorySnapshot Merge(RobotErrorHistorySnapshot incoming)
    {
        if (string.IsNullOrWhiteSpace(_stableKey)) return incoming;
        var previous = Load();
        var merged = previous.Entries.Concat(incoming.Entries)
            .GroupBy(entry => Key(entry), StringComparer.Ordinal)
            .Select(group => group.OrderByDescending(item => item.Time).First())
            .OrderByDescending(item => item.Time ?? DateTimeOffset.MinValue)
            .ThenBy(item => item.Code)
            .ToArray();
        var declared = incoming.DeclaredCount ?? previous.DeclaredCount;
        var format = incoming.FormatVersion ?? previous.FormatVersion;
        var result = new RobotErrorHistorySnapshot(merged, declared, format, incoming.RawValues);
        Save(result);
        return result;
    }

    private void Save(RobotErrorHistorySnapshot snapshot)
    {
        var path = CurrentPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        var record = new StoredHistory(_robotName, DateTimeOffset.Now, snapshot.DeclaredCount,
            snapshot.FormatVersion, snapshot.Entries.ToArray());
        File.WriteAllText(temporary, JsonSerializer.Serialize(record, _options));
        File.Move(temporary, path, true);
    }

    private string CurrentPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Link Inspector", "ErrorHistory", _stableKey + ".json");

    private static string Key(RobotErrorOccurrence entry) =>
        $"{entry.Code}|{entry.Time?.ToUniversalTime():O}|{entry.RawTimestamp}|{entry.Source}";

    private static string Sanitize(string value) => new(value.Select(character =>
        Path.GetInvalidFileNameChars().Contains(character) ? '_' : character).ToArray());

    private sealed record StoredHistory(string RobotName, DateTimeOffset UpdatedAt, int? DeclaredCount,
        int? FormatVersion, RobotErrorOccurrence[] Entries);
}
