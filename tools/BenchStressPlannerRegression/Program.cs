using LubaLinkInspector.Services;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception("Bench stress planner: " + message);
}

var duration = TimeSpan.FromMinutes(30);
var stages = new HashSet<string>();
var lastIndex = 0;
var loadedCycles = 0;
var cuttingOffCycles = 0;
var cuttingTransitions = 0;
bool? previousCutting = null;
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
    if (!step.CuttingEnabled && step.Stage is not "COMPLETE") cuttingOffCycles++;
    if (previousCutting is { } previous && previous != step.CuttingEnabled) cuttingTransitions++;
    previousCutting = step.CuttingEnabled;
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
Check(loadedCycles > 850, "high-load interval is too short");
Check(cuttingOffCycles > 100, "knife stop cycles are missing");
Check(cuttingTransitions > 8, "knife ON/OFF cycles are missing");
var fullSpeedReachable = Enumerable.Range(0, 90).Any(cycle =>
    Math.Abs(BenchStressPlanner.At(TimeSpan.FromSeconds(100 + cycle * 7), duration, cycle,
        100, true, true, false, true).WheelPercent) == 100);
Check(fullSpeedReachable, "1.2 m/s profile never reaches 100% wheel command");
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
var estimate = new BenchCurrentEstimator();
estimate.SetIdle(-0.4);
estimate.AddWheelGroup(0.3, -1.2); // +0.8 A for four-wheel group
estimate.AddWheelGroup(1.2, -4.4); // +4.0 A for four-wheel group
estimate.SetCuttingGroup(-2.4);   // +2.0 A for both knives
Check(Math.Abs(estimate.WheelGroupAmps(0.3)!.Value - 0.8) < 1e-6, "low speed wheel group");
Check(Math.Abs(estimate.WheelGroupAmps(1.2)!.Value - 4.0) < 1e-6, "full speed wheel group");
Check(Math.Abs(estimate.WheelGroupAmps(0.75)!.Value - 2.4) < 1e-6, "wheel speed interpolation");
Check(Math.Abs(estimate.CuttingGroupAmps!.Value - 2.0) < 1e-6, "combined knife group");

// Direct amp channels take precedence; missing/near-zero channels use BMS group calibration.
var direct = new BenchCurrentEstimator();
direct.SetIdle(-0.4);
direct.AddWheelGroup(0.3, -1.2, 0.6, 0.8);
direct.AddWheelGroup(1.2, -4.4, 1.7, 2.6);
Check(Math.Abs(direct.WheelGroupAmps(1.2)!.Value - 4.3) < 1e-6,
    "both direct wheel-side amp channels should replace BMS estimate");
var directLf = direct.WheelMotorCurrent("lf", 1.2)
    ?? throw new Exception("left wheel direct-side current missing");
var directRf = direct.WheelMotorCurrent("rf", 1.2)
    ?? throw new Exception("right wheel direct-side current missing");
Check(Math.Abs(directLf.Amps - 0.85) < 1e-6 && !directLf.IsDirect,
    "left side controller current must be split across two wheels");
Check(Math.Abs(directRf.Amps - 1.3) < 1e-6 && !directRf.IsDirect,
    "right side controller current must be split across two wheels");
var liveZeroWheel = direct.WheelMotorCurrent("lf", 1.2, 0.0, 2.6)
    ?? throw new Exception("live zero wheel channel should use BMS fallback");
Check(!liveZeroWheel.IsDirect && Math.Abs(liveZeroWheel.Amps - 0.7) < 1e-6,
    "fresh near-zero channel must not reuse stale direct calibration");

var partialWheels = new BenchCurrentEstimator();
partialWheels.SetIdle(-0.4);
partialWheels.AddWheelGroup(1.2, -4.4, 0.0, 1.2);
Check(Math.Abs(partialWheels.WheelGroupAmps(1.2)!.Value - 4.0) < 1e-6,
    "one missing side must retain full BMS group fallback");
var missingLeft = partialWheels.WheelMotorCurrent("lf", 1.2)
    ?? throw new Exception("missing wheel side did not receive BMS fallback");
var knownRight = partialWheels.WheelMotorCurrent("rf", 1.2)
    ?? throw new Exception("known wheel side current missing");
Check(Math.Abs(missingLeft.Amps - 1.4) < 1e-6,
    "missing left side should receive calibrated residual");
Check(Math.Abs(knownRight.Amps - 0.6) < 1e-6,
    "known right side should use direct controller current");

var directKnives = new BenchCurrentEstimator();
directKnives.SetIdle(-0.4);
directKnives.SetCuttingGroup(-2.4, 0.7, 1.1);
Check(Math.Abs(directKnives.CuttingGroupAmps!.Value - 1.8) < 1e-6,
    "both direct knife currents should replace BMS group estimate");
var directKnifeLeft = directKnives.CuttingMotorCurrent(true)
    ?? throw new Exception("direct left knife current missing");
var directKnifeRight = directKnives.CuttingMotorCurrent(false)
    ?? throw new Exception("direct right knife current missing");
Check(directKnifeLeft.IsDirect && Math.Abs(directKnifeLeft.Amps - 0.7) < 1e-6,
    "left knife direct amp channel not preferred");
Check(directKnifeRight.IsDirect && Math.Abs(directKnifeRight.Amps - 1.1) < 1e-6,
    "right knife direct amp channel not preferred");
var liveZeroKnife = directKnives.CuttingMotorCurrent(true, 0.0, 1.1)
    ?? throw new Exception("live zero knife channel should use BMS fallback");
Check(!liveZeroKnife.IsDirect && Math.Abs(liveZeroKnife.Amps - 0.9) < 1e-6,
    "fresh near-zero knife channel must use calibrated residual");

var partialKnives = new BenchCurrentEstimator();
partialKnives.SetIdle(-0.4);
partialKnives.SetCuttingGroup(-2.4, 0.8, 0.01);
Check(Math.Abs(partialKnives.CuttingGroupAmps!.Value - 2.0) < 1e-6,
    "near-zero knife channel must fall back to BMS group total");
var fallbackKnife = partialKnives.CuttingMotorCurrent(false)
    ?? throw new Exception("missing knife did not receive BMS fallback");
Check(!fallbackKnife.IsDirect && Math.Abs(fallbackKnife.Amps - 1.2) < 1e-6,
    "missing knife should receive calibrated residual");
Check(Math.Abs(BenchCurrentEstimator.SharePercent(4, -5)!.Value - 80) < 1e-6, "wheel group BMS share");
Check(Math.Abs(BenchCurrentEstimator.SharePercent(2, -5)!.Value - 40) < 1e-6, "knife group BMS share");
Check(BenchCurrentEstimator.SharePercent(4, -3) is > 100, "percent must not be force-normalized");
Check(BenchCurrentEstimator.SharePercent(1, 2.0) is null, "charging cannot be shown as discharge");
Check(BenchCurrentEstimator.DischargeAmps(double.NaN) is null, "non-finite BMS sample accepted");
var stacked = BenchCurrentEstimator.Distribute(2.8, 1.4, -5.0)
    ?? throw new Exception("stacked BMS distribution unavailable");
Check(Math.Abs(stacked.WheelsPercent - 56) < 1e-6, "wheel segment not actual BMS share");
Check(Math.Abs(stacked.CuttingPercent - 28) < 1e-6, "knife segment not actual BMS share");
Check(Math.Abs(stacked.RemainderPercent - 16) < 1e-6, "unallocated BMS percentage");
Check(Math.Abs(stacked.VisibleWheelsPercent +
    stacked.VisibleCuttingPercent + stacked.VisibleRemainderPercent - 100) < 1e-6,
    "stacked bar must occupy one full width");

var overloaded = BenchCurrentEstimator.Distribute(4, 3, -5.0)
    ?? throw new Exception("overbudget BMS distribution unavailable");
Check(overloaded is { EstimatesExceedBms: true }, "overcommitted estimates must warn");
Check(overloaded.WheelsPercent == 80 && overloaded.CuttingPercent == 60,
    "percentages must not be normalized or hidden");
Check(overloaded.VisibleWheelsPercent == 80 &&
    overloaded.VisibleCuttingPercent == 20 &&
    overloaded.VisibleRemainderPercent == 0, "overbudget rendered bar must clip at 100");

var unknown = BenchCurrentEstimator.Distribute(null, 1.5, -5.0)
    ?? throw new Exception("partial BMS distribution unavailable");
Check(unknown is { MissingCalibration: true }, "unknown motor group must not be invented");
Check(unknown.WheelsAmps is null && unknown.RemainderPercent == 70,
    "unknown group should be explicitly unallocated");
Check(BenchCurrentEstimator.Distribute(1, 1, +3.0) is null,
    "charging BMS must not be displayed as a distribution");
Check(BenchCurrentEstimator.Distribute(1, 1, 0.0) is null,
    "near-zero BMS cannot support meaningful motor percentages");
var independentSources = new BenchCurrentEstimator();
independentSources.SetIdle(-0.5);
independentSources.AddWheelGroup(1.2, -2.5);
independentSources.SetCuttingGroup(null, 0.45, 0.5);
Check(independentSources.CuttingMotorCurrent(true) is { IsDirect: true, Amps: 0.45 } &&
    independentSources.CuttingBmsGroupAmps is null, "wheel fallback must not force knife fallback");
independentSources.SetLiftBmsSample(-1.25);
independentSources.SelectRawSource("lf");
Check(independentSources.UsesRawSource("lf") && !independentSources.UsesRawSource("rf"),
    "RAW source selection is per motor");
var partialWheelProbe = new Dictionary<string, double> { ["raw_lf"] = 0.18, ["raw_rf"] = 0.18 };
Check(!independentSources.SelectWheelRawSources(partialWheelProbe) &&
    !independentSources.UsesRawSource("lf") && !independentSources.UsesRawSource("rf"),
    "partial RAW wheel coverage must use group calibration");
partialWheelProbe["raw_lb"] = 0.06;
partialWheelProbe["raw_rb"] = 0.07;
Check(independentSources.SelectWheelRawSources(partialWheelProbe) &&
    independentSources.UsesRawSource("lf") && independentSources.UsesRawSource("rb"),
    "all four valid RAW channels select RAW for the complete group");
Check(independentSources.LiftMotorCurrent(null, true) is { IsDirect: false, Amps: 0.75 } &&
    independentSources.LiftMotorCurrent(null, false) is null &&
    independentSources.LiftMotorCurrent(0.4, true) is { IsDirect: true, Amps: 0.4 },
    "lift estimate is available only in motion; fresh direct channel wins");
Console.WriteLine("PASS: stress planner, independent current sources, BMS budgets and lift fallback");
