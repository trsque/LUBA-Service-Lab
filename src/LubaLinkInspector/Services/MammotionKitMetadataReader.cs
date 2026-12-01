using System.Globalization;
using System.Text.RegularExpressions;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed record MammotionServiceMetadata(
    string? ProductModelName,
    DateTime? WarrantyStart,
    DateTime? WarrantyEnd,
    double? TotalMileage,
    string MileageUnit,
    string Source);

/// <summary>
/// Reads non-secret device metadata already persisted by Mammotion Kit. The
/// official program obtains product and warranty data from its authenticated
/// service; this reader deliberately does not copy credentials or tokens.
/// </summary>
public static class MammotionKitMetadataReader
{
    private static readonly Regex DeviceNameRegex = new(
        "['\"](?:deviceName|device_name|robotName|robot_name|productNickname)['\"]\\s*:\\s*['\"](?<value>[^'\"]+)['\"]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex ProductModelRegex = KeyTextRegex("productModelName");
    private static readonly Regex ProductNameRegex = KeyTextRegex("productName");
    private static readonly Regex WarrantyStartRegex = new(
        """(?:['\"])?(?:warrantyStartTime|warranty_start_time|warrantyStartDate|warranty_start_date|activationTime|activationDate|effectiveTime|effectiveDate|startTime)(?:['\"])?\s*:\s*(?<value>['\"][^'\"]+['\"]|[-+]?\d{10,19})""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex WarrantyEndRegex = new(
        """(?:['\"])?(?:warrantyEndTime|warranty_end_time|warrantyEndDate|warranty_end_date|warrantyExpirationTime|expireTime|expireDate|expiryTime|expiryDate|expirationTime|expirationDate|endTime)(?:['\"])?\s*:\s*(?<value>['\"][^'\"]+['\"]|[-+]?\d{10,19})""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex WarrantyContextRegex = new(
        "warranty|warranty_info|guarantee|effectiveDays|releaseState|GetWarrantyInfo",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex TotalMileageRegex = new(
        """(?:['\"])?(?:totalMileage|total_mileage|maintainTotalMileage|totalDistance|total_distance|mileage)(?:['\"])?\s*:\s*(?<value>[-+]?\d+(?:[.,]\d+)?)""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex MileageUnitRegex = new(
        """['\"](?:mileageUnit|distanceUnit)['\"]\s*:\s*['\"](?<value>[^'\"]+)['\"]""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public static MammotionServiceMetadata? TryRead(string robotName)
    {
        if (string.IsNullOrWhiteSpace(robotName)) return null;

        string? productModel = null;
        DateTime? warrantyStart = null;
        DateTime? warrantyEnd = null;
        double? totalMileage = null;
        var mileageUnit = "m";
        string? source = null;

        foreach (var path in EnumerateCandidateLogs())
        {
            try
            {
                var candidate = ParseFile(ReadTail(path, 16 * 1024 * 1024), robotName, path);
                if (candidate is null) continue;

                productModel ??= candidate.ProductModelName;
                warrantyStart ??= candidate.WarrantyStart;
                warrantyEnd ??= candidate.WarrantyEnd;
                totalMileage ??= candidate.TotalMileage;
                if (!string.IsNullOrWhiteSpace(candidate.MileageUnit)) mileageUnit = candidate.MileageUnit;
                source ??= candidate.Source;
                if (!string.IsNullOrWhiteSpace(productModel) && warrantyEnd is not null && totalMileage is not null) break;
            }
            catch
            {
                // One locked, rotated or malformed service log must never block BLE connection.
            }
        }

        return string.IsNullOrWhiteSpace(productModel) && warrantyStart is null && warrantyEnd is null && totalMileage is null
            ? null
            : new MammotionServiceMetadata(productModel, warrantyStart, warrantyEnd, totalMileage, mileageUnit,
                source ?? "Локальные данные Mammotion Kit");
    }

    private static IEnumerable<string> EnumerateCandidateLogs()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roots = new[]
        {
            Path.Combine(roaming, "Local MammotionKit", "Mammotion Kit"),
            Path.Combine(roaming, "Local MammotionKit", "MammotionKit"),
            Path.Combine(roaming, "MammotionKit", "log"),
            Path.Combine(roaming, "Mammotion Kit", "log"),
            Path.Combine(roaming, "MammotionKit"),
            Path.Combine(roaming, "Mammotion Kit"),
            Path.Combine(local, "Local MammotionKit", "Mammotion Kit"),
            Path.Combine(local, "Local MammotionKit", "MammotionKit"),
            Path.Combine(local, "MammotionKit", "log"),
            Path.Combine(local, "Mammotion Kit", "log"),
            Path.Combine(local, "MammotionKit"),
            Path.Combine(local, "Mammotion Kit")
        };

        var supportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".log", ".txt", ".json", ".jsonl", ".ldb"
        };
        return roots.Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(SafeEnumerateFiles)
            .Where(path => supportedExtensions.Contains(Path.GetExtension(path)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Take(160);
    }

    private static IEnumerable<string> SafeEnumerateFiles(string root)
    {
        if (!Directory.Exists(root)) return [];
        try
        {
            return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToArray();
        }
        catch
        {
            return [];
        }
    }

    private static MammotionServiceMetadata? ParseFile(string text, string robotName, string source)
    {
        var lines = text.Split('\n');
        string? productModel = null;
        DateTime? warrantyStart = null;
        DateTime? warrantyEnd = null;
        double? totalMileage = null;
        var mileageUnit = "m";
        var targetContext = 0;
        var warrantyContext = 0;

        // Logs are processed in file order. A base_info response establishes
        // the current robot, while warranty_info may be written on a nearby
        // subsequent line instead of inside the same line.
        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd('\r');
            var device = DeviceNameRegex.Match(line);
            if (device.Success)
            {
                targetContext = device.Groups["value"].Value.Equals(robotName,
                    StringComparison.OrdinalIgnoreCase) ? 800 : 0;
            }
            else if (targetContext > 0)
            {
                targetContext--;
            }

            if (WarrantyContextRegex.IsMatch(line)) warrantyContext = 40;
            else if (warrantyContext > 0) warrantyContext--;

            var hasTargetOnLine = device.Success && targetContext > 0;
            if (hasTargetOnLine)
            {
                var modelValues = new[] { ProductModelRegex.Match(line), ProductNameRegex.Match(line) }
                    .Where(match => match.Success)
                    .Select(match => CleanModelName(match.Groups["value"].Value));
                productModel = RobotProfileCatalog.SelectBestProductName(
                    new[] { productModel }.Concat(modelValues));
            }

            if (targetContext > 0)
            {
                var mileage = TotalMileageRegex.Match(line);
                if (mileage.Success && double.TryParse(mileage.Groups["value"].Value.Replace(',', '.'),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedMileage) && parsedMileage >= 0)
                    totalMileage = parsedMileage;
                var unit = MileageUnitRegex.Match(line);
                if (unit.Success) mileageUnit = unit.Groups["value"].Value.Trim();
            }

            if (targetContext <= 0 || warrantyContext <= 0) continue;
            warrantyStart = ParseDate(WarrantyStartRegex.Match(line)) ?? warrantyStart;
            warrantyEnd = ParseDate(WarrantyEndRegex.Match(line)) ?? warrantyEnd;
        }

        return string.IsNullOrWhiteSpace(productModel) && warrantyStart is null && warrantyEnd is null && totalMileage is null
            ? null
            : new MammotionServiceMetadata(productModel, warrantyStart, warrantyEnd, totalMileage, mileageUnit, source);
    }

    private static Regex KeyTextRegex(string key) => new(
        $"['\"]{Regex.Escape(key)}['\"]\\s*:\\s*['\"](?<value>[^'\"]+)['\"]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static string ReadTail(string path, int maximumBytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (stream.Length > maximumBytes) stream.Seek(-maximumBytes, SeekOrigin.End);
        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static DateTime? ParseDate(Match match)
    {
        if (!match.Success) return null;
        var value = match.Groups["value"].Value.Trim().Trim('\'', '"');
        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var raw))
        {
            try
            {
                var offset = Math.Abs(raw) >= 100_000_000_000
                    ? DateTimeOffset.FromUnixTimeMilliseconds(raw)
                    : DateTimeOffset.FromUnixTimeSeconds(raw);
                return offset.LocalDateTime;
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
        }

        return DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal | DateTimeStyles.AllowWhiteSpaces, out var date)
            ? date
            : null;
    }

    private static string CleanModelName(string value) => value
        .Replace("（欧规）", string.Empty, StringComparison.Ordinal)
        .Replace("（美规）", string.Empty, StringComparison.Ordinal)
        .Replace("(欧规)", string.Empty, StringComparison.Ordinal)
        .Replace("(美规)", string.Empty, StringComparison.Ordinal)
        .Trim();
}
