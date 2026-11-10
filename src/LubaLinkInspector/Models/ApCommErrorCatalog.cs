using System.Reflection;
using System.Text;
using System.Text.Json;

namespace LubaLinkInspector.Models;

/// <summary>
/// AP-COMM-02-03 + AP-COMM-01-04 (V251021_EN).
/// Separate from MamoSuite 2.10 and the historical ErrorCatalog: no overwrites,
/// no unsigned conversion of negative internal log codes, no invented model scope.
/// Every source row is retained because some codes are duplicated or contradictory.
/// </summary>
public static class ApCommErrorCatalog
{
    public const string Version = "V251021_EN";
    private const string ResourceName = "LubaLinkInspector.Assets.MammotionErrorCodes.V251021.json";
    private static readonly Lazy<IReadOnlyDictionary<string, ApCommErrorRecord>> Records = new(Load);

    public static int Count => Records.Value.Count;
    public static IEnumerable<int> PublicCodes => Records.Value.Keys
        .Select(key => int.Parse(key, System.Globalization.CultureInfo.InvariantCulture))
        .Where(code => code > 0);
    public static bool IsLoaded => Count >= 582;

    // Only public, nonnegative error-code IDs may use this catalog.
    // E.g. internal -125 must NOT be interpreted as official +125.
    public static ApCommErrorRecord? GetPublicError(int code) =>
        code > 0 && Records.Value.TryGetValue(code.ToString(System.Globalization.CultureInfo.InvariantCulture),
            out var record) ? record : null;

    public static string GetDiagnosticDetails(int code)
    {
        var error = GetPublicError(code);
        if (error is null) return string.Empty;
        var text = new StringBuilder();
        text.AppendLine($"AP-COMM {Version} · сервисный справочник (не диагноз)");
        if (error.QualityFlags.Count != 0)
            text.AppendLine("ОГОВОРКИ: " + string.Join("; ", error.QualityFlags));
        if (error.Full2025.Count == 0 && error.Legacy2024.Count == 0 && error.Simplified2025.Count == 0)
            return text.ToString();
        foreach (var row in error.Full2025.Concat(error.Legacy2024).Concat(error.Simplified2025))
        {
            text.AppendLine($"[{row.Source} · Excel row {row.Row}]");
            if (!string.IsNullOrWhiteSpace(row.Description)) text.AppendLine($"Описание: {row.Description}");
            if (!string.IsNullOrWhiteSpace(row.Component)) text.AppendLine($"Узел: {row.Component}");
            text.AppendLine(row.ApplicableModels is not null
                ? $"Модели (как в исходнике): {row.ApplicableModels}. Проверь точную модель."
                : "Модели в строке не указаны — совместимость НЕ подтверждена.");
            if (!string.IsNullOrWhiteSpace(row.Causes)) text.AppendLine($"Возможные причины (оригинал): {row.Causes}");
            if (!string.IsNullOrWhiteSpace(row.Manifestations)) text.AppendLine($"Проявления: {row.Manifestations}");
            if (!string.IsNullOrWhiteSpace(row.Troubleshooting)) text.AppendLine($"Проверки производителя: {row.Troubleshooting}");
        }
        return text.ToString().Trim();
    }

    public static ApCommErrorRow? BestDescriptiveRow(ApCommErrorRecord error) =>
        error.Full2025.Concat(error.Legacy2024).Concat(error.Simplified2025)
            .FirstOrDefault(row => !string.IsNullOrWhiteSpace(row.Description) &&
                                   row.Description.Trim() != "1");

    private static IReadOnlyDictionary<string, ApCommErrorRecord> Load()
    {
        var result = new Dictionary<string, ApCommErrorRecord>(StringComparer.Ordinal);
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        if (stream is null) return result;
        using var doc = JsonDocument.Parse(stream);
        if (!doc.RootElement.TryGetProperty("codes", out var codes) ||
            codes.ValueKind != JsonValueKind.Object) return result;
        foreach (var code in codes.EnumerateObject())
        {
            if (!int.TryParse(code.Name, out var numericCode) || numericCode < 0) continue;
            var node = code.Value;
            result[code.Name] = new ApCommErrorRecord(
                code.Name,
                ReadRows(node, "full_v25", "AP-COMM-02-03 / 2025"),
                ReadRows(node, "data_center_2024", "AP-COMM-02-03 / 2024"),
                ReadRows(node, "simplified_v25", "AP-COMM-01-04 / simplified"),
                ReadStrings(node, "quality_flags"));
        }
        return result;
    }

    private static IReadOnlyList<ApCommErrorRow> ReadRows(JsonElement node, string name, string source)
    {
        var rows = new List<ApCommErrorRow>();
        if (!node.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array)
            return rows;
        foreach (var item in array.EnumerateArray())
        {
            rows.Add(new ApCommErrorRow(source, Number(item, "row"),
                Text(item, "description_en"),
                Text(item, "component_group") ?? Text(item, "module"),
                Text(item, "applicable_models_as_stated_in_row"),
                Text(item, "possible_causes_as_written") ?? Text(item, "implication_en"),
                Text(item, "fault_manifestations"),
                Text(item, "troubleshooting_as_written") ?? Text(item, "solution_en")));
        }
        return rows;
    }

    private static int Number(JsonElement parent, string key) =>
        parent.TryGetProperty(key, out var value) && value.TryGetInt32(out var number) ? number : 0;

    private static string? Text(JsonElement parent, string key) =>
        parent.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static IReadOnlyList<string> ReadStrings(JsonElement parent, string key) =>
        parent.TryGetProperty(key, out var values) && values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String)
                .Select(value => value.GetString() ?? string.Empty).ToArray()
            : Array.Empty<string>();
}

public sealed record ApCommErrorRecord(
    string Code,
    IReadOnlyList<ApCommErrorRow> Full2025,
    IReadOnlyList<ApCommErrorRow> Legacy2024,
    IReadOnlyList<ApCommErrorRow> Simplified2025,
    IReadOnlyList<string> QualityFlags);

public sealed record ApCommErrorRow(
    string Source,
    int Row,
    string? Description,
    string? Component,
    string? ApplicableModels,
    string? Causes,
    string? Manifestations,
    string? Troubleshooting);
