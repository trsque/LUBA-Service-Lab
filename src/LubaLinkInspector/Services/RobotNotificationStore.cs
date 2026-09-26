using System.Text.Json;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed class RobotNotificationStore
{
    private readonly string _directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Link Inspector", "Notifications");

    public IReadOnlyList<RobotErrorOccurrence> Load(string robotKey)
    {
        try
        {
            var path = PathFor(robotKey);
            if (!File.Exists(path)) return Array.Empty<RobotErrorOccurrence>();
            return JsonSerializer.Deserialize<List<RobotErrorOccurrence>>(File.ReadAllText(path)) ?? [];
        }
        catch { return Array.Empty<RobotErrorOccurrence>(); }
    }

    public void Save(string robotKey, IEnumerable<RobotErrorOccurrence> entries)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            var snapshot = entries.Take(200).ToArray();
            File.WriteAllText(PathFor(robotKey), JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* Notification history must never break a service connection. */ }
    }

    private string PathFor(string key)
    {
        var safe = string.Concat((key ?? "unknown").Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        return Path.Combine(_directory, safe + ".json");
    }
}
