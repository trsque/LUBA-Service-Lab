namespace LubaLinkInspector.Models;

public sealed record RobotCapabilities(
    bool Battery,
    bool ChargingStation,
    bool WheelMotors,
    bool CuttingMotors,
    bool LiftMechanism,
    bool Lidar,
    bool ExtendedMotorTelemetry,
    bool HttpLogExport,
    bool SshLogExport);

public sealed record BatterySpecification(
    string Name,
    double MaximumVoltage,
    double NominalVoltage,
    double CapacityAh,
    double EnergyWh,
    string Source)
{
    public string NominalText => $"{MaximumVoltage:0.0} V max · {CapacityAh:0.0} Ah · {EnergyWh:0.0} Wh";
}

public sealed record RobotProfile(
    string HardwareCode,
    string ProductName,
    int Generation,
    int LiftMinimumMillimeters,
    int LiftMaximumMillimeters,
    string CuttingStartCommand,
    RobotCapabilities Capabilities,
    BatterySpecification Battery)
{
    public string DisplayName => $"{ProductName} · {HardwareCode}";
    public bool IsLuba3 => Generation >= 3;
    public bool IsLuba4 => Generation >= 4;
    public bool IsMini => ProductName.Contains("MINI", StringComparison.OrdinalIgnoreCase) ||
                          HardwareCode.Contains("MINI", StringComparison.OrdinalIgnoreCase);
}

public sealed record RobotIdentity(
    string RobotName,
    string ProductName,
    string HardwareProfile,
    string StableKey,
    ulong BluetoothAddress,
    string? SerialNumber = null)
{
    public static RobotIdentity Create(string robotName, string? productName, string? hardwareProfile,
        ulong bluetoothAddress, string? serialNumber = null)
    {
        var profile = string.IsNullOrWhiteSpace(hardwareProfile) ? "UNKNOWN" : hardwareProfile.Trim();
        var product = string.IsNullOrWhiteSpace(productName) ? "Unknown product" : productName.Trim();
        var serial = string.IsNullOrWhiteSpace(serialNumber) ? null : serialNumber.Trim();
        var key = serial ?? $"BLE-{bluetoothAddress:X12}-{robotName.Trim().ToUpperInvariant()}";
        return new RobotIdentity(robotName.Trim(), product, profile, key, bluetoothAddress, serial);
    }
}

public static class RobotProfileCatalog
{
    private static readonly IReadOnlyDictionary<string, RobotProfile> Profiles =
        new Dictionary<string, RobotProfile>(StringComparer.OrdinalIgnoreCase)
        {
            ["HM430"] = Profile("HM430", "Mammotion mower", 2, 25, 70, "knifeSet 1 3000", false, true),
            ["HM431"] = Profile("HM431", "Mammotion mower", 3, 25, 70, "knifeSet 1 3000", true, true),
            ["HM432"] = Profile("HM432", "Mammotion mower", 3, 25, 70, "knifeSet 1", true, true),
            ["HM434"] = Profile("HM434", "Mammotion mower", 2, 25, 70, "knifeSet 1 3000", false, true),
            ["HM441"] = Profile("HM441", "Mammotion mower", 2, 25, 70, "knifeSet 1 3000", false, true),
            ["HM442"] = Profile("HM442", "LUBA 3", 3, 25, 70, "knifeSet 1", true, true),
            ["LUBA_2"] = Profile("LUBA_2", "LUBA 2", 2, 25, 70, "knifeSet 1", false, true),
            // Hardware firmware component family, not an exact retail model/SKU.
            ["LB2P"] = Profile("LB2P", "LUBA 2", 2, 25, 70, "knifeSet 1", false, true),
            ["LB2PL"] = Profile("LB2PL", "LUBA 3", 3, 25, 70, "knifeSet 1", true, true),
            ["LUBA_PLUS"] = Profile("LUBA_PLUS", "LUBA Plus", 2, 25, 70, "knifeSet 1 3000", false, true),
            ["LUBA_MINI"] = Profile("LUBA_MINI", "LUBA MINI AWD", 2, 25, 70, "knifeSet 1", false, false)
        };

    public static RobotProfile Resolve(string? productName, string? hardwareProfile)
    {
        productName = NormalizeProductName(productName);
        var candidates = new[] { hardwareProfile, productName };
        foreach (var candidate in candidates.Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            // LB2PL includes LB2P as a prefix. Prefer the most specific
            // firmware-family key, not dictionary insertion order.
            var code = Profiles.Keys.OrderByDescending(key => key.Length)
                .FirstOrDefault(key => candidate!.Contains(key, StringComparison.OrdinalIgnoreCase));
            if (code is null) continue;
            var profile = Profiles[code];
            // The HM442 chassis is confirmed LUBA 3 by the OEM VA firmware manifest.
            // Discard a contradictory stale LUBA 2 product label rather than
            // silently showing LUBA 2 with LUBA 3 hardware/interlocks.
            var incompatibleWithHm442 = (code == "HM442" || code == "LB2PL") &&
                productName?.StartsWith("LUBA 2", StringComparison.OrdinalIgnoreCase) == true;
            var hasUsefulProductName = !incompatibleWithHm442 &&
                                       !string.IsNullOrWhiteSpace(productName) &&
                                       !productName.Equals("Unknown product", StringComparison.OrdinalIgnoreCase) &&
                                       !productName.Equals("Модель не найдена", StringComparison.OrdinalIgnoreCase);
            return !hasUsefulProductName
                ? profile
                : profile with
                {
                    ProductName = productName!.Trim(),
                    Battery = BatterySpecificationCatalog.Resolve(productName, profile.HardwareCode)
                };
        }

        var isLuba4 = productName?.Contains("LUBA 4", StringComparison.OrdinalIgnoreCase) == true;
        var isLuba3 = productName?.Contains("LUBA 3", StringComparison.OrdinalIgnoreCase) == true;
        var isMini = productName?.Contains("MINI", StringComparison.OrdinalIgnoreCase) == true;
        var (liftMin, liftMax) = ResolveMamoSuiteLiftRange(productName, isMini);
        return Profile(hardwareProfile?.Trim() ?? "UNKNOWN", productName?.Trim() ?? "Unknown product",
            isLuba4 ? 4 : isLuba3 ? 3 : isMini ? 2 : 0, liftMin, liftMax,
            isLuba4 || isLuba3 || isMini ? "knifeSet 1" : "knifeSet 1 3000",
            isLuba4 || isLuba3, false);
    }

    /// <summary>
    /// Converts service-internal product labels (including CJK development suffixes)
    /// into the stable human-readable names used throughout Service Lab.
    /// </summary>
    public static string? SelectBestProductName(IEnumerable<string?> values)
    {
        return values
            .Select(NormalizeProductName)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(value => ProductNameCompletenessScore(value!))
            .ThenByDescending(value => value!.Length)
            .FirstOrDefault();
    }

    private static int ProductNameCompletenessScore(string value)
    {
        var score = 0;
        if (value.Contains("3000", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("5000", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("10000", StringComparison.OrdinalIgnoreCase)) score += 1000;
        if (value.Contains("AWD", StringComparison.OrdinalIgnoreCase)) score += 100;
        if (value.Contains(" X", StringComparison.OrdinalIgnoreCase)) score += 50;
        if (value.Contains("MINI", StringComparison.OrdinalIgnoreCase)) score += 20;
        if (value.Contains("PLUS", StringComparison.OrdinalIgnoreCase)) score += 10;
        return score;
    }

    public static string? NormalizeProductName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        var parenthesis = text.IndexOfAny(['(', '（']);
        if (parenthesis >= 0) text = text[..parenthesis].Trim();
        text = new string(text.Where(character =>
            character <= 0x024F || char.IsDigit(character) || char.IsWhiteSpace(character) || character is '-' or '_').ToArray());
        text = string.Join(' ', text.Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(text)) return null;

        var compact = text.Replace(" ", string.Empty, StringComparison.OrdinalIgnoreCase);
        // Mammotion Kit can return factory hardware identifiers as product names.
        // HM441xx belongs to the confirmed LB2P/LUBA 2 generation, but does NOT
        // identify a retail AWD capacity/SKU. Show its family instead of HM44102.
        if (System.Text.RegularExpressions.Regex.IsMatch(compact, @"^HM441[0-9]*$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase |
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            return "LUBA 2";

        if (System.Text.RegularExpressions.Regex.IsMatch(compact, @"^HM442[0-9]*$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase |
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            return "LUBA 3";

        if (compact.StartsWith("LUBA", StringComparison.OrdinalIgnoreCase))
        {
            var tail = compact[4..];
            var generation = tail.Length > 0 && char.IsDigit(tail[0]) ? tail[0].ToString() : string.Empty;
            if (generation.Length > 0) tail = tail[1..];
            var parts = new List<string> { "LUBA" };
            if (generation.Length > 0) parts.Add(generation);
            if (tail.Contains("MINI", StringComparison.OrdinalIgnoreCase)) parts.Add("MINI");
            if (tail.Contains('X', StringComparison.OrdinalIgnoreCase)) parts.Add("X");
            if (tail.Contains("AWD", StringComparison.OrdinalIgnoreCase)) parts.Add("AWD");
            var digits = new string(tail.Where(char.IsDigit).ToArray());
            if (digits.Length >= 3) parts.Add(digits);
            if (tail.Contains("PLUS", StringComparison.OrdinalIgnoreCase)) parts.Add("PLUS");
            return string.Join(' ', parts.Distinct(StringComparer.OrdinalIgnoreCase));
        }

        if (compact.StartsWith("YUKA", StringComparison.OrdinalIgnoreCase))
            return "YUKA" + (compact.Length > 4 ? $" {compact[4..]}" : string.Empty);
        return text;
    }

    private static (int Min, int Max) ResolveMamoSuiteLiftRange(string? productName, bool isMini)
    {
        var text = productName ?? string.Empty;
        if (text.Contains("LUBA 4 Pro AWD 3000", StringComparison.OrdinalIgnoreCase)) return (35, 95);
        if (text.Contains("LUBA 4 AWD 10000", StringComparison.OrdinalIgnoreCase)) return (25, 80);
        if (text.Contains("LUBA 4 AWD 3000", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("LUBA 4 AWD 5000", StringComparison.OrdinalIgnoreCase)) return (30, 100);
        if (text.Contains("LUBA 3", StringComparison.OrdinalIgnoreCase) && text.EndsWith("H", StringComparison.OrdinalIgnoreCase))
            return (55, 100);
        if (isMini) return (20, 65);
        return (25, 70);
    }

    private static RobotProfile Profile(string code, string product, int generation, int minimum, int maximum,
        string cuttingStartCommand, bool lidar, bool extended) => new(code, product, generation, minimum, maximum,
        cuttingStartCommand,
        new RobotCapabilities(true, true, true, true, true, lidar, extended, true, false),
        BatterySpecificationCatalog.Resolve(product, code));
}

/// <summary>
/// Nominals mirrored from the battery profile names shipped with Mammotion Kit 4.7.1.
/// When firmware reports design_cap, Resolve can select the closest supported pack instead
/// of guessing from the mower name alone.
/// </summary>
public static class BatterySpecificationCatalog
{
    private const double SixCellNominalVoltage = 21.6;
    private const double SixCellMaximumVoltage = 25.2;
    private static readonly double[] KnownCapacities = [2.4, 4.5, 6.1, 9.0, 9.4, 9.6, 12.0, 15.0];

    public static BatterySpecification Resolve(string? productName, string? hardwareProfile,
        double? designCapacityAh = null)
    {
        var text = $"{productName} {hardwareProfile}";
        var capacity = designCapacityAh is > 1 and < 30
            ? KnownCapacities.MinBy(value => Math.Abs(value - designCapacityAh.Value))
            : text.Contains("5000", StringComparison.OrdinalIgnoreCase) ||
              text.Contains("LUBA 2", StringComparison.OrdinalIgnoreCase) ||
              text.Contains("LUBA2", StringComparison.OrdinalIgnoreCase) ||
              text.Contains("HM02", StringComparison.OrdinalIgnoreCase)
                ? 9.6
                : text.Contains("HM442", StringComparison.OrdinalIgnoreCase)
                    ? 9.4
                    : text.Contains("HM441", StringComparison.OrdinalIgnoreCase)
                        ? 12.0
                        : text.Contains("MINI", StringComparison.OrdinalIgnoreCase)
                            ? 4.5
                            : 6.1;
        var source = designCapacityAh is > 1 and < 30
            ? "BMS design_cap + каталог Mammotion Kit 4.7.1 / MamoSuite 2.10.1.0"
            : "Каталог профилей Mammotion Kit 4.7.1 / MamoSuite 2.10.1.0";
        return new BatterySpecification(
            $"6S {capacity:0.#} Ah",
            SixCellMaximumVoltage,
            SixCellNominalVoltage,
            capacity,
            SixCellNominalVoltage * capacity,
            source);
    }
}
