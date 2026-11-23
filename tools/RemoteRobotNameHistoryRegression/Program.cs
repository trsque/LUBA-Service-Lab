using LubaLinkInspector.Services;

static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("Robot name history: " + label);
}

var folder = Path.Combine(Path.GetTempPath(), "LubaNameHistoryTest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    var historyFile = Path.Combine(folder, "history.json");
    var store = new RemoteRobotNameHistoryStore(historyFile);
    Check(store.Load().Count == 0, "fresh history starts empty");
    Check(store.TryRemember("Luba-VSQ8RAPK", out _), "first lookup saved");
    Check(store.TryRemember("Luba-ABC12345", out _), "second lookup saved");
    Check(store.TryRemember("luba-vsq8rapk", out _), "repeated lookup saved");
    Check(store.Load().Count == 2, "case-insensitive deduplication");
    Check(store.Load()[0] == "luba-vsq8rapk", "latest lookup first");
    Check(!store.TryRemember("bad value", out _), "invalid names cannot pollute history");
    Check(store.Load().Count == 2, "invalid input leaves file intact");

    var reopened = new RemoteRobotNameHistoryStore(historyFile);
    Check(reopened.Load().Count == 2, "data survives application restart");
    Check(reopened.Load().SequenceEqual(store.Load()), "order survives restart");
    Check(File.ReadAllText(historyFile).Contains("Names") &&
          !File.ReadAllText(historyFile).Contains("password", StringComparison.OrdinalIgnoreCase),
          "JSON keeps only search names");

    var all = RemoteRobotNameSuggestions.Filter(reopened.Load(), "Luba-CURRENT9", "");
    Check(all.Count == 3, "empty query shows connected robot plus all searched names");
    Check(all[0].Name == "Luba-CURRENT9" && all[0].IsConnectedRobot,
        "connected robot first and highlighted even when never searched");
    Check(all[1].Name == "luba-vsq8rapk" && !all[1].IsConnectedRobot,
        "stored names follow in recency order");
    var duplicate = RemoteRobotNameSuggestions.Filter(reopened.Load(), "LUBA-vsq8RAPK", "");
    Check(duplicate.Count == 2 && duplicate[0].IsConnectedRobot,
        "connected robot replaces duplicate saved row, never duplicated");
    var prefix = RemoteRobotNameSuggestions.Filter(reopened.Load(), "Luba-CURRENT9", "VSQ");
    Check(prefix.Count == 1 && prefix[0].Name.Equals("luba-vsq8rapk",
        StringComparison.OrdinalIgnoreCase), "query filters case-insensitively");
    var connected = RemoteRobotNameSuggestions.Filter(reopened.Load(), "Luba-CURRENT9", "current");
    Check(connected.Count == 1 && connected[0].IsConnectedRobot,
        "connected robot is suggested when its name matches typed text");
    Check(RemoteRobotNameSuggestions.Filter(reopened.Load(), null, "").Count == 2,
        "no BLE connection still shows history");
    Check(RemoteRobotNameSuggestions.Filter(reopened.Load(), null, "xxx").Count == 0,
        "no false suggestions");
    Console.WriteLine("Remote robot Device Name history regression passed.");
}
finally
{
    try { Directory.Delete(folder, recursive: true); }
    catch (IOException) { }
}
