using LubaLinkInspector.Models;

static void Check(int code, string? expected)
{
    var actual = SchematicFaultLocator.NodeForCode(code);
    if (actual != expected)
        throw new InvalidOperationException(
            $"Manufacturer code {code}: expected {expected ?? "unlocated"}, got {actual ?? "unlocated"}");
}

foreach (var (code, node) in new (int, string)[]
{
    (111, "wheel:lf"), (131, "wheel:lb"),
    (313, "cutter:l"), (314, "cutter:l"), (315, "cutter:l"),
    (316, "cutter:l"), (318, "cutter:l"),
    (323, "cutter:r"), (325, "cutter:r"), (326, "cutter:r"), (328, "cutter:r"),
    (2705, "bms"), (2706, "bms"), (2707, "bms"), (2708, "bms"),
    (2709, "bms"), (2713, "bms"), (2714, "bms"), (2715, "bms"), (2716, "bms"),
    (2711, "lift"), (2741, "lift"), (2742, "lift"),
    (2747, "lift"), (2748, "lift")
})
{
    Check(code, node);
    Check(-code, node);
}

// Ambiguous/multi-component events must remain in the main robot journal,
// not be falsely attached to an individual motor on the drawing.
foreach (var code in new[] { 1028, 1202, 1005, 1006, 1004,
    0, 1030, 1300, 5002, 2000302, 99999999, int.MinValue })
    Check(code, null);

Console.WriteLine("PASS: component-specific active-error location and nonlocalised generic faults.");
