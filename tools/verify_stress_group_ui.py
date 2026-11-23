"""Regression guardrails for compact workshop stress layout and BMS stack."""
from pathlib import Path

root = Path(__file__).resolve().parents[1]
overview = (root / "src/LubaLinkInspector/Controls/BenchStressOverview.cs").read_text(encoding="utf-8")
runner = (root / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
estimator = (root / "src/LubaLinkInspector/Services/BenchCurrentEstimator.cs").read_text(encoding="utf-8")

# Exactly one cumulative BMS group distribution, not three separate progress bars.
assert "РАСПРЕДЕЛЕНИЕ ТОКА BMS" in overview
assert "_distributionSegments.ColumnDefinitions.Add(_wheelSegmentColumn)" in overview
assert "_distributionSegments.ColumnDefinitions.Add(_cuttingSegmentColumn)" in overview
assert "_distributionSegments.ColumnDefinitions.Add(_otherSegmentColumn)" in overview
assert overview.count("root.Children.Add(distributionTile)") == 1
assert "ShowGroupShare(" not in overview and "_bmsBar" not in overview
assert "_wheelGroupBar" not in overview and "_cuttingGroupBar" not in overview
assert "_distributionNotice.Text" in overview and "EstimatesExceedBms" in overview
assert "MissingCalibration" in overview and "Не распределено" in overview
assert "WheelMotorAmps(" not in estimator and "CuttingMotorAmps(" not in estimator
assert "VisibleWheelsPercent" in estimator and "VisibleCuttingPercent" in estimator
assert "wPct + cPct > 100.01" in estimator

# Wheel/cutter tiles tightened; a separate lift tile is below the 2-column temperatures.
assert 'var wheelGrid = new UniformGrid { Columns = 2 }' in overview
assert 'var cutterGrid = new UniformGrid { Columns = 2 }' in overview
assert 'var temperatureGrid = new UniformGrid { Columns = 2 }' in overview
assert 'rightColumn.Children.Add(Tile(temperatures));' in overview
assert 'rightColumn.Children.Add(liftTile);' in overview
assert overview.index('rightColumn.Children.Add(liftTile);') > overview.index('rightColumn.Children.Add(Tile(temperatures));')
assert overview.index("root.Children.Add(distributionTile)") > overview.index("root.Children.Add(columns)")
assert overview.index("root.Children.Add(distributionTile)") < overview.index("root.Children.Add(graphs)")

# Existing BMS settling/averaging logic must survive UI-only change.
assert "windowEnd = windowStart.AddSeconds(5)" in runner
assert "settlingEnd = DateTimeOffset.Now.AddSeconds(3)" in runner
assert runner.count("afterMotorStart: true") == 2
assert "sampleAt >= windowStart" in runner and "values.Average()" in runner
print("PASS: compact 3-column dashboard, right-hand lift, one stacked BMS bar and retained settled calibration")
