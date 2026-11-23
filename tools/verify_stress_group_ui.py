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

# Require black labels inside the coloured motor-group bars, with a width-sensitive fallback to the legend.
assert "Foreground = System.Windows.Media.Brushes.Black" in overview
assert "КОЛЁСА {distribution.WheelsPercent:0}%" in overview
assert "НОЖИ {distribution.CuttingPercent:0}%" in overview
assert "UpdateSegmentLabelVisibility()" in overview
assert "_wheelSegment.Child = _wheelSegmentLabel" in overview
assert "_cuttingSegment.Child = _cuttingSegmentLabel" in overview
assert "_wheelSegment.ActualWidth >= 100" in overview
assert "_cuttingSegment.ActualWidth >= 95" in overview

# Verify 10 seconds of fresh BMS samples after a 3-second settling window.
assert "windowEnd = windowStart.AddSeconds(10)" in runner
assert "settlingEnd = DateTimeOffset.Now.AddSeconds(3)" in runner
assert runner.count("afterMotorStart: true") == 2
assert "sampleAt >= windowStart" in runner and "values.Average()" in runner
print("PASS: stacked BMS labels inside colour segments, 10 s averaging, 3 s settling and compact layout")
