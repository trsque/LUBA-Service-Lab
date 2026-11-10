using System.Reflection;
using System.Text;
using System.Text.Json;

namespace LubaLinkInspector.Models;

/// <summary>
/// Offline searchable text of 7 user-supplied Mammotion workshop PDFs and a
/// separate curated facts layer. No cross-generation assumptions are allowed.
/// </summary>
public static class WorkshopReferenceCatalog
{
    private const string Resource = "LubaLinkInspector.Assets.MammotionWorkshopReferences.v2026.json";
    private static readonly Lazy<ReferenceData> Data = new(Load);

    public static IReadOnlyList<WorkshopReferenceDocument> Documents => Data.Value.Documents;
    public static string StructuredFactsJson => Data.Value.StructuredFactsJson;
    public static bool IsLoaded => Documents.Count == 7;

    // The AI sees these general safeguards; detailed codes are shown only if
    // an actual public error code occurs, and raw negative log IDs stay RAW.
    public const string AnalysisRules = """
MAMMOTION WORKSHOP REFERENCE V251021 / 2026 (SECONDARY REFERENCE):
- Robot ID prefixes are model-family hints, not proof of exact retail variant.
- LUBA 2 (Luba-VS, 2024) has RTK navigation; a vision camera is NOT proof of V-SLAM.
- LUBA 2X (Luba-VP) supports RTK and nRTK; LUBA 3 family may add LiDAR, but the LUBA 3 1500 source table is different. Check exact model.
- RTK/LoRa correction via local radio is distinct from cloud-based nRTK/iNavi.
- LiDAR is feature-based laser localization; V-SLAM/VIO depends on image texture, lighting, clean optics and IMU.
- For LUBA 2 (2024) charger LED: steady GREEN means fully charged OR not charging; blinking GREEN indicates docking/charging; RED indicates charger malfunction.
- LUBA 2 robot LED off may mean sleep/standby, not necessarily dead electronics.
- Battery/cutting-motor/mowing specifications from the supplied PDF refer to 2026 models; never apply them to a 2024 LUBA 2 without separate verification.
- APP 2026 obstacle avoidance: Basic mostly bumper; Standard camera-based; Sensitive combines vision with grass protection. Source table also says Intelligent, so do not assume equivalence.
- Installation reference: station flat/dry, >=1.5 m clear in front and >=0.5 m on sides; test docking, contacts, RTCM and full task cycle.
- AP-COMM V251021 is a separate service reference alongside MamoSuite: report source/version, preserve duplicates/flags/model uncertainty; public +125 is NOT automatically firmware RAW -125.
""";

    public static string? GetContextForPublicError(int code)
    {
        if (code <= 0) return null;
        if (code is 1015 or 1027 or 2705 or 2706 or 2707 or 2708 or 2709 or 2713 or 2714 or 2715 or 2716
            or 2717 or 2718 or 2719 or 2720 or 2721 or 2722 or 2723 or 2724 or 2725 or 2726 or 2727
            or 2728 or 2729 or 2735 or 2829 or 2830 or 2833 or 7000006 or 7000107 or 1200)
            return "WORKSHOP CHARGING CHECK: Verify charger LED against actual BMS current/SOC, station under-load voltage, contacts, temperature and sleep state. LUBA 2 (2024) steady green can also mean NOT charging.";
        if (code is 1068 or 1425 or 1429 or 1430 or 1511 or 2002 or 1021 or 1022)
            return "WORKSHOP VISION CHECK: Inspect camera lens for moisture/occlusion, image frames, IMU and light; camera availability does not prove V-SLAM navigation.";
        if (code is 1300 or 1302 or 1303 or 1304 or 1418 or 1550 or 1551 or 1552 or 1554 or 1556 or 1557 or 1558)
            return "WORKSHOP POSITIONING CHECK: Distinguish radio RTK/LoRa/RTCM from internet-based nRTK/iNavi and verify this exact robot model.";
        if (code is 2000301 or 2000302 or 2000303 or 2000304 or 2000305)
            return "WORKSHOP LIDAR CHECK: Verify temperature, timestamps, data transfer delay, visual field and environment geometry for the actual LiDAR model.";
        return null;
    }

    private static ReferenceData Load()
    {
        var documents = new List<WorkshopReferenceDocument>();
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource);
        if (stream is null) return new ReferenceData(documents, "{}");
        using var json = JsonDocument.Parse(stream);
        if (json.RootElement.TryGetProperty("documents", out var array))
        {
            foreach (var doc in array.EnumerateArray())
            {
                documents.Add(new WorkshopReferenceDocument(
                    doc.GetProperty("title").GetString() ?? string.Empty,
                    doc.GetProperty("source_filename").GetString() ?? string.Empty,
                    doc.GetProperty("pages").GetInt32(),
                    doc.GetProperty("extracted_text").GetString() ?? string.Empty));
            }
        }
        var facts = json.RootElement.TryGetProperty("diagnostic_facts", out var f) ? f.GetRawText() : "{}";
        return new ReferenceData(documents, facts);
    }

    private sealed record ReferenceData(IReadOnlyList<WorkshopReferenceDocument> Documents, string StructuredFactsJson);
}
public sealed record WorkshopReferenceDocument(string Title, string SourceFile, int Pages, string ExtractedText);
