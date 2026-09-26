using System.Text.Json;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed class WarrantyStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Link Inspector", "warranty.json");
    private readonly JsonSerializerOptions _options = new() { WriteIndented = true };

    public WarrantyRecord? Load(string robotName) => LoadAll()
        .FirstOrDefault(item => string.Equals(item.RobotName, robotName, StringComparison.OrdinalIgnoreCase));

    public void Save(WarrantyRecord record)
    {
        var items = LoadAll();
        items.RemoveAll(item => string.Equals(item.RobotName, record.RobotName, StringComparison.OrdinalIgnoreCase));
        items.Add(record);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(items, _options));
        File.Move(temporary, _path, true);
    }

    private List<WarrantyRecord> LoadAll()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<List<WarrantyRecord>>(File.ReadAllText(_path)) ?? []
                : [];
        }
        catch
        {
            return [];
        }
    }
}
