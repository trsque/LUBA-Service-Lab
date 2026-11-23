using System.Text.Json;
using System.Globalization;

namespace LubaLinkInspector.Services;

public sealed record MammotionCloudErrorEntry(
    string Code, string CreateTime, string Description, string Solution)
{
    public string LocalTimeText => MammotionCloudErrorTime.FormatLocal(CreateTime);
    public DateTimeOffset? ParsedTime => MammotionCloudErrorTime.ParseLocal(CreateTime);
}

/// <summary>
/// Display cloud timestamps consistently with the Kit UI.
/// Offset-bearing ISO/Unix timestamps become actual Windows local time.
/// Unzoned Kit createTime (yyyy-MM-dd HH:mm:ss) already represents a displayed
/// wall-clock value; retain that clock time instead of guessing UTC or UTC+8.
/// </summary>
public static class MammotionCloudErrorTime
{
    private static readonly string[] KitClockFormats =
    [
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
        "yyyy/MM/dd HH:mm:ss", "yyyy-MM-dd"
    ];

    public static DateTimeOffset? ParseLocal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Trim() == "—") return null;
        var value = raw.Trim();
        if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp))
        {
            try
            {
                // Kit backend has been observed to use both seconds and milliseconds
                // in adjacent endpoints. Treat only 10/13-digit modern Unix values as such.
                var utc = value.Length switch
                {
                    10 => DateTimeOffset.FromUnixTimeSeconds(timestamp),
                    13 => DateTimeOffset.FromUnixTimeMilliseconds(timestamp),
                    _ => (DateTimeOffset?)null
                };
                return utc?.ToLocalTime();
            }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        if (DateTime.TryParseExact(value, KitClockFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var wallClock))
        {
            try
            {
                return new DateTimeOffset(wallClock,
                    TimeZoneInfo.Local.GetUtcOffset(wallClock));
            }
            catch (ArgumentException) { return null; }
        }

        // Convert only timestamps that explicitly supply an offset or Z.
        var hasTimeZone = value.EndsWith("Z", StringComparison.OrdinalIgnoreCase) ||
            System.Text.RegularExpressions.Regex.IsMatch(value, @"[+-]\\d{2}:?\\d{2}$");
        if (!hasTimeZone) return null;
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces, out var parsed) ? parsed.ToLocalTime() : null;
    }

    public static string FormatLocal(string? raw) =>
        ParseLocal(raw) is { } time
            ? time.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture)
            : string.IsNullOrWhiteSpace(raw) ? "Время не распознано" : raw.Trim();
}


public sealed record MammotionCloudErrorHistory(
    string DeviceName, DateTimeOffset RetrievedAt, IReadOnlyList<MammotionCloudErrorEntry> Entries);

/// <summary>
/// Strict read-only parser for Mammotion Kit Device Info / Error Code response.
/// The tested Kit path is as_get_car_error_code -> /aftersale/repair-tools/report.
/// An unknown JSON envelope is NOT a successful empty-history result.
/// </summary>
public static class MammotionCloudErrorHistoryParser
{
    public static MammotionCloudErrorHistory Parse(string exactDeviceName, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("SERVER ERROR HISTORY: unexpected JSON envelope.");
        if (!TryGet(root, "data", out var data))
            throw new InvalidOperationException("SERVER ERROR HISTORY: no data field in server response.");
        var entries = FindEntries(data, 0) ??
            throw new InvalidOperationException("SERVER ERROR HISTORY: unexpected data shape (expected error list).");
        var result = new List<MammotionCloudErrorEntry>();
        foreach (var item in entries)
        {
            if (item.ValueKind != JsonValueKind.Object)
                continue;
            var code = ReadText(item, "code") ?? "—";
            var createTime = ReadText(item, "createTime") ?? "—";
            var description = ReadText(item, "description", "implication") ?? "—";
            var solution = ReadText(item, "solution") ?? "—";
            if (TryGet(item, "handleList", out var translations) &&
                translations.ValueKind == JsonValueKind.Array)
            {
                var candidates = translations.EnumerateArray()
                    .Where(row => row.ValueKind == JsonValueKind.Object).ToArray();
                var english = candidates.FirstOrDefault(row =>
                    (ReadText(row, "language", "lang") ?? "")
                        .StartsWith("en", StringComparison.OrdinalIgnoreCase));
                // Prefer English exactly as the Mammotion Kit UI does.
                // If no English entry exists, preserve a direct item description;
                // never silently pass a different language off as English.
                if (english.ValueKind == JsonValueKind.Object)
                {
                    description = ReadText(english, "implication", "description") ?? description;
                    solution = ReadText(english, "solution") ?? solution;
                }
            }
            result.Add(new MammotionCloudErrorEntry(code, createTime, description, solution));
            if (result.Count >= 10000)
                throw new InvalidOperationException("SERVER ERROR HISTORY: too many records; export not supported.");
        }
        return new MammotionCloudErrorHistory(exactDeviceName, DateTimeOffset.Now, result);
    }

    private static IReadOnlyList<JsonElement>? FindEntries(JsonElement data, int depth)
    {
        if (depth > 4) return null;
        if (data.ValueKind == JsonValueKind.Array) return data.EnumerateArray().ToArray();
        if (data.ValueKind != JsonValueKind.Object) return null;
        foreach (var name in new[] { "list", "records", "rows", "items", "data" })
            if (TryGet(data, name, out var nested) && FindEntries(nested, depth + 1) is { } list)
                return list;
        return null;
    }

    private static string? ReadText(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(item, name, out var property)) continue;
            if (property.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            {
                var value = property.ToString();
                if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
            }
        }
        return null;
    }

    private static bool TryGet(JsonElement obj, string name, out JsonElement property)
    {
        if (obj.ValueKind == JsonValueKind.Object)
            foreach (var candidate in obj.EnumerateObject())
                if (candidate.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    property = candidate.Value;
                    return true;
                }
        property = default;
        return false;
    }
}
