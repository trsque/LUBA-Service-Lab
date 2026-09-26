using System.Text.Json;

namespace LubaLinkInspector.Services;

public sealed class PositioningTestSettings
{
    public string TestLoraNumber { get; set; } = string.Empty;
    public Dictionary<string, string> LastClientLoraByRobot { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> PendingRestoreByRobot { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

public sealed class PositioningTestSettingsStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LUBA Link Inspector", "positioning-test-settings.json");

    public PositioningTestSettings Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<PositioningTestSettings>(File.ReadAllText(_path)) ?? new()
                : new PositioningTestSettings();
        }
        catch
        {
            return new PositioningTestSettings();
        }
    }

    public void Save(PositioningTestSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
        File.Move(temporary, _path, true);
    }
}
