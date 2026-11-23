using System;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class NodesWindow
{
    /// <summary>Read-only display of measured BMS deltas, never actuator feedback.</summary>
    public void SetStressCurrentCalibration(BenchCurrentEstimator? calibration)
    {
        var limit = _activeStressRequest is { } request
            ? ResolveStressBatteryCurrentLimit(request) : (double?)null;
        StressOverview.SetCalibration(calibration, limit);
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
