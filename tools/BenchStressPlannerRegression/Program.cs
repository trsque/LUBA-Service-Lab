using LubaLinkInspector.Services;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception("Bench stress planner: " + message);
}

var duration = TimeSpan.FromMinutes(30);
var stages = new HashSet<string>();
var lastIndex = 0;
var loadedCycles = 0;
var reverseCycles = 0;
for (var t = 0; t <= 1800; t++)
{
    var step = BenchStressPlanner.At(TimeSpan.FromSeconds(t), duration, t / 7,
        72, wheels: true, cutters: true, lift: true, enablePeaks: true);
    stages.Add(step.Stage);
    Check(step.Index >= lastIndex, $"stage regressed at {t}s");
    Check(Math.Abs(step.WheelPercent) <= 72.001, $"exceeded chosen max at {t}s");
    Check(step.LiftFraction is >= 0 and <= 1, $"lift target escaped geometry at {t}s");
    Check(step.Index is >= 1 and <= 6, "invalid stage number");
    if (step.WheelPercent < 0) reverseCycles++;
    if (step.CuttingEnabled && Math.Abs(step.WheelPercent) >= 72 * .70) loadedCycles++;
    if (step.Stage is "COMPLETE")
    {
        Check(step.WheelPercent == 0, "active wheel output in inactive stage");
        Check(!step.CuttingEnabled, "cutters enabled in inactive stage");
        Check(!step.LiftCycle, "deck movement in inactive stage");
        Check(!step.AllowPeak, "peak enabled in inactive stage");
    }
    if (step.Stage is "WARMUP" or "FINISH")
        Check(!step.AllowPeak, "unexpected peak outside combined load");
    lastIndex = step.Index;
}
foreach (var required in new[] {
    "WARMUP", "MAX LOAD", "SPEED VARIATION", "CONTROLLED REVERSE",
    "FINISH", "COMPLETE" })
    Check(stages.Contains(required), "missing stage " + required);
Check(loadedCycles > 1200, "high-load interval is too short");
Check(reverseCycles > 0 && reverseCycles < 250, "reverse interval is missing or too frequent");
var withoutWheels = BenchStressPlanner.At(TimeSpan.FromMinutes(12), duration, 5,
    100, wheels: false, cutters: true, lift: false, enablePeaks: true);
Check(withoutWheels.WheelPercent == 0, "disallowed wheel command");
Check(!withoutWheels.LiftCycle, "disallowed lift movement");
var withoutCutters = BenchStressPlanner.At(TimeSpan.FromMinutes(12), duration, 5,
    100, wheels: true, cutters: false, lift: true, enablePeaks: true);
Check(!withoutCutters.CuttingEnabled, "disallowed cutting command");
Check(BenchStressPlanner.IsRecoverableMotorGroup("WHEEL"), "wheel group missing");
Check(BenchStressPlanner.IsRecoverableMotorGroup("CUTTING"), "cutter group missing");
Check(!BenchStressPlanner.IsRecoverableMotorGroup("BATTERY"), "battery must NOT be isolatable");
Check(!BenchStressPlanner.IsRecoverableMotorGroup("SAFETY"), "safety must NOT be isolatable");
try
{
    _ = BenchStressPlanner.At(TimeSpan.Zero, TimeSpan.Zero, 0, 100, true, true, true, true);
    throw new Exception("Accepted zero test duration");
}
catch (ArgumentOutOfRangeException) { }
Console.WriteLine("PASS: sustained load, bounded speed changes, rare reverse, actuator group policies");
