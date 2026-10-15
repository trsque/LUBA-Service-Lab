namespace LubaLinkInspector.Models;

/// <summary>
/// Read-only firmware reference parsed from user-provided HM442 VA 2.3.31.69 OTA package.
/// Entries are package alternatives; their presence does NOT imply installation on a mower.
/// Actual installed versions come only from firmware-report component RX.
/// </summary>
public static class Luba3FirmwareReferenceCatalog
{
    public const string PackageVersion = "VA 2.3.31.69";
    public sealed record Reference(string Name, string Version, string Label);
    public sealed record ModuleRow(string Module, string ReportedVersion, string PackageReference,
        string Verdict, string ModuleGroup);

    private static readonly IReadOnlyDictionary<string, Reference> References =
        new Dictionary<string, Reference>(StringComparer.OrdinalIgnoreCase)
        {
            ["LB2PLX5MidWare"] = new("LB2PLX5MidWare", "6.0.0.1735", "Linux middleware / navigation"),
            ["LB2PLX5Bsp"] = new("LB2PLX5Bsp", "1.0.0.439", "Linux X5 platform BSP"),
            ["LB2PLMCuH5"] = new("LB2PLMCuH5", "5.1.2.3039", "MCU chassis H562"),
            ["HM442MCUGPSH5"] = new("HM442MCUGPSH5", "5.1.2.3039", "GPS MCU chassis H562"),
            ["LB2PLWheelG4"] = new("LB2PLWheelG4", "1.2.0.520", "Front/rear wheel drivers"),
            ["LB2PLFCutterG4"] = new("LB2PLFCutterG4", "1.2.0.516", "FOC cutter variant"),
            ["LB2PLCutterG4"] = new("LB2PLCutterG4", "1.2.0.471", "Cutter alternate variant"),
            ["BmsBwCd6S5P"] = new("BmsBwCd6S5P", "5.17", "6S5P BMS alternate"),
            ["BmsBwCd6S4P"] = new("BmsBwCd6S4P", "4.17", "6S4P BMS alternate"),
            ["BmsBw6S4P_9600"] = new("BmsBw6S4P_9600", "6.3", "6S4P 9600 BMS alternate"),
            ["GnssUM960E"] = new("GnssUM960E", "26024", "RTK UM960E alternate"),
            ["LubaGnssUM960"] = new("LubaGnssUM960", "26025", "RTK UM960 alternate"),
            ["LdMid360"] = new("LdMid360", "35.01.0111", "LiDAR Mid360 alternate"),
            ["LdAK1"] = new("LdAK1", "PS2601152aPL0c020a80MO26011330", "LiDAR AK1 alternate"),
            ["stm32llcc68"] = new("stm32llcc68", "5.1.2.64", "LoRa transceiver"),
            ["NL668AM"] = new("NL668AM", "19005.1000.00.02.79.10_80514", "4G modem alternate"),
            ["LE270"] = new("LE270", "12007.6113.00.05.37.01", "4G modem alternate")
        };

    /// <summary>
    /// OEM HM442 / VA 2.3.31.69 reports LB2PLX5 + LB2PLMCuH5/driver modules
    /// even when its GNSS HM442 module is absent from live firmware inventory.
    /// Require independent Linux-platform AND actuator-family evidence so that
    /// a single shared LB2P prefix cannot misidentify an ordinary LUBA 2.
    /// </summary>
    public static bool HasLuba3FirmwareSignature(IEnumerable<string?> componentNames)
    {
        var names = componentNames.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        if (HasHm442Identity(names)) return true;
        var linuxPlatform = names.Any(name =>
            name!.StartsWith("LB2PLX5MidWare", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("LB2PLX5Bsp", StringComparison.OrdinalIgnoreCase));
        var chassisOrDrive = names.Any(name =>
            name!.StartsWith("LB2PLMCuH5", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("LB2PLWheelG4", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("LB2PLFCutterG4", StringComparison.OrdinalIgnoreCase));
        return linuxPlatform && chassisOrDrive;
    }

    public static bool HasHm442Identity(IEnumerable<string?> componentNames) =>
        componentNames.Any(name => !string.IsNullOrWhiteSpace(name) &&
            name.Contains("HM442", StringComparison.OrdinalIgnoreCase));

    public static bool IsHm442Middleware(string? name) =>
        string.Equals(name, "LB2PLX5MidWare", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "LB2PLX5Bsp", StringComparison.OrdinalIgnoreCase);

    private static string CoreVersion(string value)
    {
        var first = value.Trim().Split(new[] { ' ', '(' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first ?? string.Empty;
    }

    public static IReadOnlyList<ModuleRow> DescribeReceivedModules(
        IEnumerable<RobotFirmwareComponent> live, bool referenceApplies)
    {
        return live.Where(x => !string.IsNullOrWhiteSpace(x.Name))
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Select(item =>
            {
                var version = string.IsNullOrWhiteSpace(item.Version) ? "NO DATA" : item.Version.Trim();
                if (!referenceApplies)
                    return new ModuleRow(item.Name, version, "—", "LIVE RX", "Robot");
                if (!References.TryGetValue(item.Name, out var reference))
                    return new ModuleRow(item.Name, version, "—", "НЕТ В ПАКЕТЕ", "Robot");
                var status = version == "NO DATA" ? "НЕТ ВЕРСИИ" :
                    string.Equals(CoreVersion(version), CoreVersion(reference.Version),
                        StringComparison.OrdinalIgnoreCase) ? "СОВПАДАЕТ" : "ОТЛИЧАЕТСЯ";
                return new ModuleRow(reference.Label + " · " + item.Name,
                    version, reference.Version, status, "Robot");
            })
            .OrderBy(x => x.Module, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

public sealed record RobotFirmwareComponent(string Name, string Version);
