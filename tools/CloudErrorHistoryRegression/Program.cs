using System.Text.Json;
using LubaLinkInspector.Services;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception("Cloud error history regression: " + message);
}

const string regularPayload = """
{
  "data": [
    {
      "code": 1200,
      "createTime": "2026-10-17 13:08:56",
      "handleList": [
        { "language": "ru", "implication": "Русское описание", "solution": "Русское решение" },
        { "language": "en", "implication": "Failed to return to charging station", "solution": "Check infrared alignment" }
      ]
    },
    {
      "code": "1006",
      "createTime": "2026-10-17 13:08:01",
      "description": "The current battery level is too low",
      "solution": "Please charge the robot"
    }
  ],
  "code": 0,
  "msg": "success"
}
""";
using (var json = JsonDocument.Parse(regularPayload))
{
    var data = MammotionCloudErrorHistoryParser.Parse("Luba-VSQ8RAPK", json.RootElement);
    Check(data.DeviceName == "Luba-VSQ8RAPK", "requested robot identity");
    Check(data.Entries.Count == 2, "two historical errors");
    Check(data.Entries[0].Code == "1200", "numeric error code");
    Check(data.Entries[0].CreateTime == "2026-10-17 13:08:56", "createTime preserved");
    Check(data.Entries[0].Description == "Failed to return to charging station",
          "English implication selected despite first Russian handle");
    Check(data.Entries[0].Solution == "Check infrared alignment", "English solution selected");
    Check(data.Entries[1].Code == "1006", "string code parsed");
    Check(data.Entries[1].Solution == "Please charge the robot", "direct solution fallback");
}

using (var json = JsonDocument.Parse("""
{"code":0,"data":{"records":[{"code":1551,"createTime":"2026-10-17","handleList":[{"language":"en-US","implication":"RTK reference station disconnected","solution":"Inspect RTK power"}]}]}}
"""))
{
    var history = MammotionCloudErrorHistoryParser.Parse("Luba-VSQ8RAPK", json.RootElement);
    Check(history.Entries.Count == 1 && history.Entries[0].Code == "1551",
          "nested records envelope");
    Check(history.Entries[0].Description == "RTK reference station disconnected", "en-US language");
}

using (var json = JsonDocument.Parse("""{"code":0,"data":[]}"""))
    Check(MammotionCloudErrorHistoryParser.Parse("Luba-VSQ8RAPK", json.RootElement).Entries.Count == 0,
          "empty explicit list is a valid zero-history response");

using (var json = JsonDocument.Parse("""
{"code":0,"data":[{"code":1068,"description":"Camera dirty","handleList":[{"language":"fr","implication":"Texte FR","solution":"Solution FR"}]}]}
"""))
{
    var rows = MammotionCloudErrorHistoryParser.Parse("Luba-VSQ8RAPK", json.RootElement).Entries;
    Check(rows[0].Description == "Camera dirty", "do not substitute non-English handle text");
    Check(rows[0].Solution == "—", "do not invent missing English solution");
}

using (var json = JsonDocument.Parse("""{"code":0,"data":{"unexpected":true}}"""))
{
    bool rejected = false;
    try { MammotionCloudErrorHistoryParser.Parse("Luba-VSQ8RAPK", json.RootElement); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected, "unknown envelope must not be reported as zero errors");
}

using (var json = JsonDocument.Parse("""{"code":0}"""))
{
    bool rejected = false;
    try { MammotionCloudErrorHistoryParser.Parse("Luba-VSQ8RAPK", json.RootElement); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected, "missing data must not be reported as zero errors");
}

// Local formatting: Kit timestamps without a timezone must not be accidentally
// shifted by Windows UTC conversion; explicit offsets and epoch values must be.
var kitDate = MammotionCloudErrorTime.ParseLocal("2026-10-17 13:08:56");
Check(kitDate is not null && kitDate.Value.Hour == 13 &&
      MammotionCloudErrorTime.FormatLocal("2026-10-17 13:08:56") == "17.10.2026 13:08:56",
      "unzoned Kit timestamp preserves its wall clock and reformats to dd.MM.yyyy");
Check(MammotionCloudErrorTime.ParseLocal("2026-10-17T12:08:56Z") is not null &&
      MammotionCloudErrorTime.FormatLocal("2026-10-17T12:08:56Z") ==
      DateTimeOffset.Parse("2026-10-17T12:08:56Z").ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss"),
      "offset-tagged UTC timestamps become Windows local");
Check(MammotionCloudErrorTime.ParseLocal("1792242536") is not null, "Unix seconds decoded");
Check(MammotionCloudErrorTime.ParseLocal("1792242536000") is not null, "Unix milliseconds decoded");
Check(MammotionCloudErrorTime.ParseLocal("not-a-timestamp") is null,
      "unknown time cannot invent a timestamp");
Console.WriteLine("Mammotion Kit cloud error history regression passed.");
