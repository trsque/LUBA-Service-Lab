"""Regression guardrails for the compact stress dashboard and motor-current calibration."""
from pathlib import Path

root = Path(__file__).resolve().parents[1]
overview = (root / "src/LubaLinkInspector/Controls/BenchStressOverview.cs").read_text(encoding="utf-8")
runner = (root / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
estimator = (root / "src/LubaLinkInspector/Services/BenchCurrentEstimator.cs").read_text(encoding="utf-8")
calibration = (root / "src/LubaLinkInspector/NodesWindow.StressCalibration.cs").read_text(encoding="utf-8")
nodes = (root / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text(encoding="utf-8")
xaml = (root / "src/LubaLinkInspector/NodesWindow.xaml").read_text(encoding="utf-8")
chart = (root / "src/LubaLinkInspector/Controls/RealtimeChart.cs").read_text(encoding="utf-8")
chart_test = (root / "tools/ChartLayoutRegression/Program.cs").read_text(encoding="utf-8")

# One cumulative BMS bar: motor-group values appear only inside their own segments.
assert "_distributionSegments.ColumnDefinitions.Add(_wheelSegmentColumn)" in overview
assert "_distributionSegments.ColumnDefinitions.Add(_cuttingSegmentColumn)" in overview
assert "_distributionSegments.ColumnDefinitions.Add(_otherSegmentColumn)" in overview
assert overview.count("root.Children.Add(distributionTile)") == 1
assert "_distributionNotice" not in overview and "_distributionWheels" not in overview
assert "_distributionCutting" not in overview and "_distributionOther" not in overview
assert 'КОЛЁСА {distribution.WheelsPercent:0}% · ≈ {Math.Abs(wheels) * voltage:0.0} W' in overview
assert 'НОЖИ {distribution.CuttingPercent:0}% · ≈ {Math.Abs(cutters) * voltage:0.0} W' in overview
assert 'ОБЩАЯ МОЩНОСТЬ' in overview and 'ForBudget(' in overview
assert 'chart.UseSustainedScale = true' in overview and 'chart.DisplayDecimalPlaces = 2' in overview
assert "Foreground = System.Windows.Media.Brushes.Black" in overview
assert "_otherSegment.Child = _otherSegmentLabel" in overview
assert "_otherSegment.ActualWidth >= 112" in overview
assert 'Ток {-Math.Abs(rawCurrent!.Value):0.00} A*' in overview
assert 'currents["lift"] = -Math.Abs(lift.Amps)' in overview
assert '0 : -Math.Abs(reading.Amps)):0.00} A' in overview

# Compact top row: lift is beneath cutters, not beneath temperatures.
assert 'var wheelGrid = new UniformGrid { Columns = 2 }' in overview
assert 'var cutterGrid = new UniformGrid { Columns = 2 }' in overview
assert 'var temperatureGrid = new UniformGrid { Columns = 2 }' in overview
assert 'cutters.Children.Add(liftTile);' in overview
assert 'rightColumn.Children.Add(liftTile);' not in overview
assert 'Series("lf",' in overview
assert 'Series("knife_r", "Нож R"' in overview
assert 'Series("lift", "Подъём"' in overview

# Fresh direct A channels are preferred; zero/near-zero values fall back to BMS group deltas.
assert 'DirectCurrentThresholdAmps = 0.05' in estimator
assert 'live.HasValue ? DirectAmps(live) : calibrated' in estimator
assert 'WheelMotorCurrent(' in estimator and 'CuttingMotorCurrent(' in estimator
assert 'WheelGroupAmps(double speedMetersPerSecond' in estimator
assert 'CuttingGroupAmpsFor(' in estimator
assert 'GetStressDirectMotorCurrents()' in calibration
assert 'GetStressCalibratedDirectMotorCurrents()' in calibration
assert 'BeginStressDirectMotorCurrentSampling()' in runner
assert 'EndStressDirectMotorCurrentSampling()' in runner
assert 'GetStressCalibratedDirectMotorCurrents()' in runner
assert 'CaptureStressDirectMotorCurrentSample("wheel_extended"' in nodes
assert 'CaptureStressDirectMotorCurrentSample("cutting_extended"' in nodes
assert 'samples.Count >= 2' in calibration
assert 'receivedAt <= lastAt' in calibration
assert 'Math.Abs(current) < 0.05' in calibration
assert 'WMCur/KMCur phase telemetry is deliberately excluded' in calibration
assert 'directWheelCurrents.TryGetValue("wheel_left"' in runner
assert 'directKnifeCurrents.TryGetValue("knife_left"' in runner

# All visible motor current values are signed negative amperes; RAW phase channels stay hidden.
assert 'ToConsumptionCurrent(currentAmps)' in nodes
assert 'ToConsumptionCurrent(directLiftCurrent)' in nodes
assert 'StressCuttingChart.SetSeriesVisible(key, false)' in nodes
assert 'new[] { "lKMCur", "rKMCur", "lKMPhaseCur", "rKMPhaseCur" }' in nodes
assert 'Series("lKMExtCur", "Ток · левый нож"' in nodes
assert 'Series("lWMExtCur", "Ток · левая сторона"' in nodes

# All stress graphs and overview graphs render their legend below the plot.
assert 'public bool LegendAtBottom { get; set; }' in chart
assert 'var plotTop = LegendAtBottom ? 12 : legendHeight' in chart
assert 'var y = LegendAtBottom ? _plotArea.Bottom + 27 : 10d' in chart
assert 'chart.LegendAtSide = true' in overview
assert 'chart.HoverOnlyControls = true' in overview
assert 'StressWheelChart.LegendAtBottom = true' in nodes
assert 'StressCuttingChart.LegendAtBottom = true' in nodes
assert 'legendAtBottom: true' in chart_test

# Exact duration presets: 10-minute default, 10..60 by 10, then 90 and 120.
for value in ("10", "20", "30", "40", "50", "60", "90", "120"):
    assert f'<ComboBoxItem Tag="{value}" Content="{value}"/>' in xaml
# No startup selection is required: the UI settings store restores the user's
# last selection, and a first run intentionally starts without a forced default.
assert 'StressCustomMinutesBox' not in xaml and 'StressCustomMinutesBox' not in nodes
assert 'new[] { 10d, 20d, 30d, 40d, 50d, 60d, 90d, 120d }' in nodes
assert 'TimeSpan.FromMinutes(10)' in nodes

# Calibration remains 3 seconds of settling plus a complete 10-second observation.
assert "windowEnd = windowStart.AddSeconds(10)" in runner
assert "settlingEnd = DateTimeOffset.Now.AddSeconds(3)" in runner
assert runner.count("afterMotorStart: true") == 2
assert "sampleAt >= windowStart" in runner and "values.Average()" in runner

print("PASS: 10–120 min presets, compact layout, bottom chart legends, signed A currents, direct channels and BMS fallback")
