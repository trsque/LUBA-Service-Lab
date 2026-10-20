using System.Security.Cryptography;
using LubaLinkInspector.Services;

var root = Path.Combine(Path.GetTempPath(), "ServiceLabStorageRegression", Guid.NewGuid().ToString("N"));
try
{
    var old = Path.Combine(root, "LUBA Link Inspector");
    var latest = Path.Combine(root, "LUBA Service Lab");
    Directory.CreateDirectory(Path.Combine(old, "Captures"));
    File.WriteAllText(Path.Combine(old, "Captures", "old-robot.jsonl"), "keep all frames");
    File.WriteAllText(Path.Combine(old, "warranty.json"), "{\"old\":true}");
    AppPaths.CopyLegacyTree(old, latest);
    var copy = Path.Combine(latest, "Captures", "old-robot.jsonl");
    if (File.ReadAllText(copy) != "keep all frames" ||
        File.ReadAllText(Path.Combine(latest, "warranty.json")) != "{\"old\":true}")
        throw new Exception("Legacy storage migration lost existing files.");
    File.WriteAllText(copy, "newer capture");
    AppPaths.CopyLegacyTree(old, latest);
    if (File.ReadAllText(copy) != "newer capture")
        throw new Exception("Migration overwrote more recent user data.");
    if (File.ReadAllText(Path.Combine(old, "Captures", "old-robot.jsonl")) != "keep all frames")
        throw new Exception("Migration altered or deleted the legacy source.");
    Console.WriteLine("PASS: legacy migration is copy-only, idempotent and conflict-safe.");
}
finally
{
    try { Directory.Delete(root, true); } catch { }
}
