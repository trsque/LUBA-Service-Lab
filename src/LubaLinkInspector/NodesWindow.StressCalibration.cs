using System;
using System.Collections.Generic;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class NodesWindow
{
    /// <summary>Read-only display of measured BMS deltas, never actuator feedback.</summary>
    public void SetStressCurrentCalibration(BenchCurrentEstimator? calibration)
    {
        StressOverview.SetCalibration(calibration);
    }

    /// <summary>
    /// Fresh, verified extended controller currents in amperes only. Zero/near-zero
    /// channels are treated as unavailable so the stress estimator can use its BMS fallback.
    /// WMCur/KMCur phase telemetry is deliberately excluded because it is RAW, not A.
    /// </summary>
    public IReadOnlyDictionary<string, double> GetStressDirectMotorCurrents()
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var now = DateTimeOffset.Now;

        static void Add(IReadOnlyDictionary<string, double> source, string sourceKey,
            string resultKey, DateTimeOffset? receivedAt, DateTimeOffset now,
            IDictionary<string, double> target)
        {
            if (receivedAt is not { } rx || now - rx > TimeSpan.FromSeconds(3) ||
                !source.TryGetValue(sourceKey, out var current) ||
                !double.IsFinite(current) || Math.Abs(current) < 0.05)
                return;
            target[resultKey] = Math.Abs(current);
        }

        if (_lastWheelExtendedTelemetryAt is { } wheelAt &&
            now - wheelAt <= TimeSpan.FromSeconds(3))
        {
            Add(_latestWheelValues, "lWMExtCur", "wheel_left", wheelAt, now, result);
            Add(_latestWheelValues, "rWMExtCur", "wheel_right", wheelAt, now, result);
        }

        Add(_latestCuttingValues, "lKMExtCur", "knife_left",
            DashboardCutterFieldAt("lKMExtCur"), now, result);
        Add(_latestCuttingValues, "rKMExtCur", "knife_right",
            DashboardCutterFieldAt("rKMExtCur"), now, result);
        return result;
    }

    public void ShowStressCalibrationStage(string message)
    {
        if (!_stressRecording) return;
        _stressStage = "CALIBRATION";
        StressHeaderProgressText.Text = "КАЛИБРОВКА · " + message;
        StressHeaderProgressBar.Value = 0;
        StressStatusText.Text = message;
    }

    /// <summary>Duration counts the real stress load, not the preceding calibration.</summary>
    public void MarkStressMainLoadStarted()
    {
        if (!_stressRecording) return;
        _stressStartedAt = DateTimeOffset.Now;
        _stressStage = "WARMUP";
        _stressStageIndex = 1;
        StressHeaderProgressBar.Value = 0;
        StressHeaderProgressText.Text = "0% · 00:00 / " +
            DurationTextFormatter.Format(_activeStressRequest?.Duration ?? TimeSpan.Zero);
    }
}
