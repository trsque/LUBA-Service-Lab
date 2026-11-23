"""Source-level regression for the hardware-limited workshop stress UI and calibration."""
from pathlib import Path

root = Path(__file__).resolve().parents[1]
overview = (root / "src/LubaLinkInspector/Controls/BenchStressOverview.cs").read_text(encoding="utf-8")
runner = (root / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
estimator = (root / "src/LubaLinkInspector/Services/BenchCurrentEstimator.cs").read_text(encoding="utf-8")

assert "BmsDisplayScaleAmps = 6.0" in overview, "BMS UI bar must use 6 A range"
assert "Animate(_bmsBar, bmsDischarge, 0, BmsDisplayScaleAmps)" in overview
assert "ShowGroupShare(_wheelGroupShare, _wheelGroupBar" in overview, "Wheel GROUP share missing"
assert "ShowGroupShare(_cuttingGroupShare, _cuttingGroupBar" in overview, "Cutting GROUP share missing"
assert "ShareBar" not in overview, "Unsupported individual motor share returned"
assert "WheelMotorAmps(" not in estimator, "Unsupported split per-wheel estimate returned"
assert "CuttingMotorAmps(" not in estimator, "Unsupported split per-knife estimate returned"
assert "windowEnd = windowStart.AddSeconds(5)" in runner, "BMS window must be 5 seconds"
assert "settlingEnd = DateTimeOffset.Now.AddSeconds(3)" in runner, "Motor settle must be 3 seconds"
assert runner.count("afterMotorStart: true") == 2, "Both wheel group and cutter group require settled sampling"
assert "sampleAt >= windowStart" in runner, "Do not reuse a cached BMS reading"
assert "values.Average()" in runner, "Use actual sample mean, not first instantaneous current"
print("PASS: one BMS share per verified motor group; 6 A display scale; 3 s settle / 5 s fresh average")
