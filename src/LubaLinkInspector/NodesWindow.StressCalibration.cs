using System;
using System.Collections.Generic;
using System.Linq;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

public partial class NodesWindow
{
    private readonly Dictionary<string, List<double>> _stressDirectCurrentSamples =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _stressDirectCurrentSampleAt =
        new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<string, double> _lastStressCalibratedDirectMotorCurrents =
        new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    private bool _stressDirectCurrentSampling;
    private DateTimeOffset? _lastWheelLeftDirectCurrentAt;
    private DateTimeOffset? _lastWheelRightDirectCurrentAt;

    public void BeginStressDirectMotorCurrentSampling()
    {
        _stressDirectCurrentSamples.Clear();
        _stressDirectCurrentSampleAt.Clear();
        _stressDirectCurrentSampling = true;
    }

    /// <summary>Collects fresh extended amp values only during the settled 10-second calibration window.</summary>
    public void CaptureStressDirectMotorCurrentSample(string node,
        IReadOnlyDictionary<string, double> values, DateTimeOffset receivedAt)
    {
        if (node.Equals("wheel_extended", StringComparison.OrdinalIgnoreCase))
        {
            if (values.TryGetValue("lWMExtCur", out var left) && double.IsFinite(left))
                _lastWheelLeftDirectCurrentAt = receivedAt;
            if (values.TryGetValue("rWMExtCur", out var right) && double.IsFinite(right))
                _lastWheelRightDirectCurrentAt = receivedAt;
        }
        if (!_stressDirectCurrentSampling) return;
        var channels = node switch
        {
            "wheel_extended" => new[] { ("lWMExtCur", "wheel_left"), ("rWMExtCur", "wheel_right") },
            "cutting_extended" => new[] { ("lKMExtCur", "knife_left"), ("rKMExtCur", "knife_right") },
            "wheel" => new[] { ("lfWMCur", "raw_lf"), ("rfWMCur", "raw_rf"),
                ("lbWMCur", "raw_lb"), ("rbWMCur", "raw_rb") },
            "cutting" => new[] { ("lKMCur", "raw_knife_left"), ("rKMCur", "raw_knife_right") },
            _ => Array.Empty<(string Source, string Target)>()
        };
        foreach (var (source, target) in channels)
        {
            if (!values.TryGetValue(source, out var current) ||
                !double.IsFinite(current) || Math.Abs(current) < 0.05 ||
                (target.StartsWith("raw_", StringComparison.Ordinal) ? current <= 0.3 : Math.Abs(current) <= 0.3))
                continue;
            if (_stressDirectCurrentSampleAt.TryGetValue(target, out var lastAt) &&
                receivedAt <= lastAt)
                continue;
            _stressDirectCurrentSampleAt[target] = receivedAt;
            if (!_stressDirectCurrentSamples.TryGetValue(target, out var samples))
                _stressDirectCurrentSamples[target] = samples = new List<double>();
            samples.Add(Math.Abs(current));
        }
    }

    public void EndStressDirectMotorCurrentSampling()
    {
        _stressDirectCurrentSampling = false;
        var averaged = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, samples) in _stressDirectCurrentSamples)
        {
            // At least two distinct telemetry frames are required; a single stale or transient
            // value is not enough to classify a channel as a usable direct amp source.
            if (samples.Count >= 2)
                averaged[key] = samples.Sum() / samples.Count;
        }
        _lastStressCalibratedDirectMotorCurrents = averaged;
    }

    public IReadOnlyDictionary<string, double> GetStressCalibratedDirectMotorCurrents() =>
        _lastStressCalibratedDirectMotorCurrents;

    /// <summary>Read-only display of measured BMS deltas, never actuator feedback.</summary>
    public void SetStressCurrentCalibration(BenchCurrentEstimator? calibration)
    {
        StressOverview.SetCalibration(calibration);
    }

    /// <summary>
    /// Fresh extended controller currents in amperes only. Fresh zero/near-zero values
    /// are retained as sentinels so the estimator rejects them and uses BMS fallback.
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
                !double.IsFinite(current))
                return;
            target[resultKey] = Math.Abs(current);
        }

        Add(_latestWheelValues, "lWMExtCur", "wheel_left",
            _lastWheelLeftDirectCurrentAt, now, result);
        Add(_latestWheelValues, "rWMExtCur", "wheel_right",
            _lastWheelRightDirectCurrentAt, now, result);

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
