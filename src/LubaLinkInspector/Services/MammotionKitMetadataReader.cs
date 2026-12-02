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
        "(?:(?:['\"])?(?:deviceName|device_name|robotName|robot_name|productNickname)(?:['\"])?)\\s*(?::|=)\\s*['\"](?<value>[^'\"]+)['\"]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex ProductModelRegex = KeyTextRegex("productModelName");
    private static readonly Regex ProductNameRegex = KeyTextRegex("productName");
    private static readonly Regex ModelNameRegex = new(
        """(?:(?:['"])?(?:modelName|deviceModel|deviceTypeName|model|productModel|product_model|productModelName|product_model_name|productCode|product_code|hardwareModel|deviceType)(?:['"])?)\s*(?::|=)\s*['"](?<value>[^'"]+)['"]""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex WorkingAreaRegex = new(
        """(?:(?:['"])?(?:maxWorkingArea|maxWorkArea|maximumWorkingArea|workingArea|workArea|maxArea|areaSize|productArea|cuttingArea|maxSize|working_size|max_working_area|max_work_area|maximum_working_area|working_area|maxWorkingAreaSize|maxWorkAreaSize|workAreaSize|maxAreaSize|mowingArea|mowing_area|capacityArea|area_capacity)(?:['"])?)\s*(?::|=)\s*(?:['"](?<value>[^'"]+)['"]|(?<number>[-+]?(?:\d+[.,]?\d*)))""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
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
                var candidate = ParseFile(ReadHeadAndTail(path, 16 * 1024 * 1024), robotName, path);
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
        string? workingArea = null;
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

            if (targetContext > 0)
            {
                // Mammotion Kit commonly writes deviceName, productModelName
                // and working-area fields on adjacent log lines.
                var modelValues = new[]
                    {
                        ProductModelRegex.Match(line), ProductNameRegex.Match(line),
                        ModelNameRegex.Match(line)
                    }
                    .Where(match => match.Success)
                    .Select(match => CleanModelName(match.Groups["value"].Value));
                productModel = RobotProfileCatalog.SelectBestProductName(
                    new[] { productModel }.Concat(modelValues));

                var area = WorkingAreaRegex.Match(line);
                if (area.Success)
                    workingArea = area.Groups["value"].Success
                        ? area.Groups["value"].Value
                        : area.Groups["number"].Value;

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

        productModel = AppendWorkingAreaSuffix(productModel, workingArea);
        return string.IsNullOrWhiteSpace(productModel) && warrantyStart is null && warrantyEnd is null && totalMileage is null
            ? null
            : new MammotionServiceMetadata(productModel, warrantyStart, warrantyEnd, totalMileage, mileageUnit, source);
    }

    private static string? AppendWorkingAreaSuffix(string? model, string? area)
    {
        if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(area)) return model;
        if (model.Contains("3000", StringComparison.OrdinalIgnoreCase) ||
            model.Contains("5000", StringComparison.OrdinalIgnoreCase) ||
            model.Contains("10000", StringComparison.OrdinalIgnoreCase)) return model;
        var digits = new string(area.Where(char.IsDigit).ToArray());
        return digits is "3000" or "5000" or "10000" ? $"{model.Trim()} {digits}" : model;
    }

    private static Regex KeyTextRegex(string key) => new(
        $"(?:(?:['\"])?{Regex.Escape(key)}(?:['\"])?)\\s*(?::|=)\\s*['\"](?<value>[^'\"]+)['\"]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static string ReadHeadAndTail(string path, int chunkBytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (stream.Length <= chunkBytes * 2L)
        {
            using var wholeReader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            return wholeReader.ReadToEnd();
        }

        var head = new byte[chunkBytes];
        _ = stream.Read(head, 0, head.Length);
        stream.Seek(-chunkBytes, SeekOrigin.End);
        var tail = new byte[chunkBytes];
        _ = stream.Read(tail, 0, tail.Length);

        var headText = System.Text.Encoding.UTF8.GetString(head);
        var tailText = System.Text.Encoding.UTF8.GetString(tail);
        return headText + Environment.NewLine + tailText;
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
