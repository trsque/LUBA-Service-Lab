using System.Reflection;
using System.Text.Json;

namespace LubaLinkInspector.Models;

public sealed record BatteryReferencePoint(int RawX, int SocPercent);
public sealed record BatteryReferenceCurve(string Name, IReadOnlyList<BatteryReferencePoint> Points);

/// <summary>
/// Read-only MamoSuite sample curves. X behaves like elapsed seconds and Y like
/// SOC percent, but the APK does not expose authoritative axis labels. These
/// curves must not be used to declare battery health or capacity by themselves.
/// </summary>
public static class BatteryReferenceCurveCatalog
{
    public static IReadOnlyList<BatteryReferenceCurve> Curves { get; } = Load();

    private static IReadOnlyList<BatteryReferenceCurve> Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(
            "LubaLinkInspector.Assets.MamoSuiteBatteryCurves.json")
            ?? throw new InvalidDataException("MamoSuite battery reference asset missing.");
        using var document = JsonDocument.Parse(stream);
        var curves = new List<BatteryReferenceCurve>();
        foreach (var entry in document.RootElement.GetProperty("curves").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString() ?? "";
            var points = entry.GetProperty("points").EnumerateArray()
                .Select(pair => new BatteryReferencePoint(pair[0].GetInt32(), pair[1].GetInt32()))
                .ToArray();
            if (name.Length == 0 || points.Length != 100 || points[0].RawX != 0 ||
                points.Any(point => point.SocPercent is < 0 or > 100) ||
                points.Zip(points.Skip(1)).Any(pair =>
                    pair.First.RawX >= pair.Second.RawX ||
                    pair.First.SocPercent < pair.Second.SocPercent))
                throw new InvalidDataException($"Invalid MamoSuite battery curve: {name}");
            curves.Add(new BatteryReferenceCurve(name, points));
        }
        if (curves.Count != 13) throw new InvalidDataException("Expected 13 MamoSuite sample curves.");
        return curves;
    }
}
