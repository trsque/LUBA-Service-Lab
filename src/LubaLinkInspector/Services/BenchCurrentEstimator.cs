using System;
using System.Collections.Generic;
using System.Linq;

namespace LubaLinkInspector.Services;

/// <summary>
/// Resolves signed motor-current display values without relabelling raw phase telemetry as amperes.
/// Verified extended controller channels are already in A; missing/near-zero channels fall back
/// to a battery-side BMS group calibration. Wheel controller channels are side totals, so the
/// per-wheel value is an explicit equal split across the two wheels on that side.
/// These display estimates never drive safety limits.
/// </summary>
public sealed class BenchCurrentEstimator
{
    private const double DirectCurrentThresholdAmps = 0.05;
    private readonly HashSet<string> _rawSources = new(StringComparer.OrdinalIgnoreCase);
    public void SelectRawSource(string motor) => _rawSources.Add(motor);
    public bool UsesRawSource(string motor) => _rawSources.Contains(motor);
    public bool SelectWheelRawSources(IReadOnlyDictionary<string, double> probe)
    {
        var keys = new[] { "lf", "rf", "lb", "rb" };
        foreach (var key in keys) _rawSources.Remove(key);
        if (!keys.All(key => probe.TryGetValue("raw_" + key, out var value) &&
            double.IsFinite(value) && value > 0.05)) return false;
        foreach (var key in keys) SelectRawSource(key);
        return true;
    }
    private readonly SortedDictionary<double, double> _wheelGroupBySpeed = new();
    private readonly SortedDictionary<double, WheelDirectSample> _wheelDirectBySpeed = new();

    private double? _cuttingGroupBmsAmps;
    private double? _cuttingLeftDirectAmps;
    private double? _cuttingRightDirectAmps;

    private readonly record struct WheelDirectSample(double? LeftSideAmps, double? RightSideAmps);

    public readonly record struct MotorCurrentValue(double Amps, bool IsDirect);

    public double? IdleDischargeAmps { get; private set; }
    private double? _liftBmsAmps;
    public void SetLiftBmsSample(double signedBmsAmps) => _liftBmsAmps = Delta(signedBmsAmps);
    public MotorCurrentValue? LiftMotorCurrent(double? direct, bool moving) =>
        DirectAmps(direct) is { } measured ? new(measured, true) :
        moving && _liftBmsAmps is { } estimated ? new(estimated, false) : null;
    /// <summary>Direct group sum when both channels exist; otherwise the BMS-calibrated group.</summary>
    public double? CuttingGroupAmps =>
        _cuttingLeftDirectAmps is { } left && _cuttingRightDirectAmps is { } right
            ? left + right : _cuttingGroupBmsAmps;
    public double? CuttingBmsGroupAmps => _cuttingGroupBmsAmps;
    public string Status { get; private set; } = "Калибровка не выполнена";

    public IReadOnlyDictionary<double, double> WheelGroupSamples => _wheelGroupBySpeed;
    public bool HasSamples => _wheelGroupBySpeed.Count > 0 || _cuttingGroupBmsAmps.HasValue ||
                              _wheelDirectBySpeed.Count > 0 ||
                              _cuttingLeftDirectAmps.HasValue || _cuttingRightDirectAmps.HasValue;

    // Robot BMS convention in this connection: negative = discharge, positive = charge.
    // Do not turn charging current into an apparent discharge measurement.
    public static double? DischargeAmps(double? signedBmsAmps) =>
        signedBmsAmps is { } current && double.IsFinite(current) && current <= 0.1
            ? Math.Max(0, -current) : null;

    private static double? DirectAmps(double? value) =>
        value is { } amps && double.IsFinite(amps) && Math.Abs(amps) >= DirectCurrentThresholdAmps
            ? Math.Abs(amps) : null;

    // A present live zero/near-zero value explicitly means "channel unavailable now";
    // do not silently reuse an older calibrated direct value for that channel.
    private static double? ResolveDirect(double? live, double? calibrated) =>
        live.HasValue ? DirectAmps(live) : calibrated;

    public void SetIdle(double signedBmsAmps)
    {
        IdleDischargeAmps = DischargeAmps(signedBmsAmps)
            ?? throw new ArgumentException("BMS is charging or reading is invalid.", nameof(signedBmsAmps));
        _wheelGroupBySpeed.Clear();
        _rawSources.Clear();
        _wheelDirectBySpeed.Clear();
        _cuttingGroupBmsAmps = null;
        _cuttingLeftDirectAmps = null;
        _cuttingRightDirectAmps = null;
        _liftBmsAmps = null;
        Status = $"Покой: {-IdleDischargeAmps.Value:0.00} A BMS";
    }

    private double Delta(double signedBmsAmps)
    {
        if (IdleDischargeAmps is null)
            throw new InvalidOperationException("Idle BMS baseline must be acquired first.");
        var demand = DischargeAmps(signedBmsAmps)
            ?? throw new ArgumentException("BMS discharge reading is unavailable.", nameof(signedBmsAmps));
        return Math.Max(0, demand - IdleDischargeAmps.Value);
    }

    /// <param name="directLeftSideAmps">Fresh extended left drive-controller current in A, if non-zero.</param>
    /// <param name="directRightSideAmps">Fresh extended right drive-controller current in A, if non-zero.</param>
    public void AddWheelGroup(double speedMetersPerSecond, double? signedBmsAmps,
        double? directLeftSideAmps = null, double? directRightSideAmps = null)
    {
        if (!double.IsFinite(speedMetersPerSecond) || speedMetersPerSecond is < 0.2 or > 1.2)
            throw new ArgumentOutOfRangeException(nameof(speedMetersPerSecond));
        var speed = Math.Round(Math.Abs(speedMetersPerSecond), 3);
        if (signedBmsAmps is { } bms) _wheelGroupBySpeed[speed] = Delta(bms);
        _wheelDirectBySpeed[speed] = new WheelDirectSample(
            DirectAmps(directLeftSideAmps), DirectAmps(directRightSideAmps));
        Status = $"Колёса: {_wheelGroupBySpeed.Count} скоростей · прямые каналы и BMS fallback";
    }

    /// <param name="directLeftAmps">Fresh extended left knife current in A, if non-zero.</param>
    /// <param name="directRightAmps">Fresh extended right knife current in A, if non-zero.</param>
    public void SetCuttingGroup(double? signedBmsAmps,
        double? directLeftAmps = null, double? directRightAmps = null)
    {
        _cuttingGroupBmsAmps = signedBmsAmps is { } bms ? Delta(bms) : null;
        _cuttingLeftDirectAmps = DirectAmps(directLeftAmps);
        _cuttingRightDirectAmps = DirectAmps(directRightAmps);
        Status = _cuttingLeftDirectAmps.HasValue && _cuttingRightDirectAmps.HasValue
            ? "Ножи: прямые токи L/R в A"
            : "Ножи: прямые каналы + BMS fallback для отсутствующих";
    }

    public void SetStatus(string status) => Status = status;

    private static double? Interpolate(SortedDictionary<double, double> points, double speed)
    {
        if (points.Count == 0) return null;
        if (speed < 0.05) return 0;
        var samples = points.ToArray();
        if (speed <= samples[0].Key) return samples[0].Value * speed / samples[0].Key;
        for (var index = 1; index < samples.Length; index++)
        {
            if (speed > samples[index].Key) continue;
            var lower = samples[index - 1];
            var upper = samples[index];
            var fraction = (speed - lower.Key) / (upper.Key - lower.Key);
            return lower.Value + fraction * (upper.Value - lower.Value);
        }
        // Never extrapolate above the highest calibrated motor speed.
        return samples[^1].Value;
    }

    private double? InterpolateWheelDirect(double speed, bool left)
    {
        if (_wheelDirectBySpeed.Count == 0) return null;
        if (speed < 0.05) return 0;
        var samples = _wheelDirectBySpeed.ToArray();
        double? Value(WheelDirectSample sample) =>
            left ? sample.LeftSideAmps : sample.RightSideAmps;

        if (speed <= samples[0].Key)
        {
            var first = Value(samples[0].Value);
            return first is { } amps ? amps * speed / samples[0].Key : null;
        }
        for (var index = 1; index < samples.Length; index++)
        {
            if (speed > samples[index].Key) continue;
            var lower = Value(samples[index - 1].Value);
            var upper = Value(samples[index].Value);
            // A missing/near-zero channel at either bracketing calibration speed is
            // intentionally left unavailable so that this motor falls back to BMS.
            if (lower is not { } lowerAmps || upper is not { } upperAmps) return null;
            var fraction = (speed - samples[index - 1].Key) /
                           (samples[index].Key - samples[index - 1].Key);
            return lowerAmps + fraction * (upperAmps - lowerAmps);
        }
        return Value(samples[^1].Value);
    }

    public double? WheelBmsGroupAmps(double speedMetersPerSecond) =>
        Interpolate(_wheelGroupBySpeed, Math.Abs(speedMetersPerSecond));

    public double? WheelGroupAmps(double speedMetersPerSecond,
        double? liveLeftSideAmps = null, double? liveRightSideAmps = null)
    {
        var speed = Math.Abs(speedMetersPerSecond);
        if (speed < 0.05) return 0;
        var left = ResolveDirect(liveLeftSideAmps, InterpolateWheelDirect(speed, true));
        var right = ResolveDirect(liveRightSideAmps, InterpolateWheelDirect(speed, false));
        // Only use the direct total when BOTH controller channels are present.
        // A single side must not masquerade as the complete four-wheel group.
        return left.HasValue && right.HasValue ? left.Value + right.Value : WheelBmsGroupAmps(speed);
    }

    public MotorCurrentValue? WheelMotorCurrent(string wheelPrefix, double speedMetersPerSecond,
        double? liveLeftSideAmps = null, double? liveRightSideAmps = null)
    {
        var speed = Math.Abs(speedMetersPerSecond);
        if (speed < 0.05) return new MotorCurrentValue(0, false);
        var left = ResolveDirect(liveLeftSideAmps, InterpolateWheelDirect(speed, true));
        var right = ResolveDirect(liveRightSideAmps, InterpolateWheelDirect(speed, false));
        var isLeftWheel = wheelPrefix.Equals("lf", StringComparison.OrdinalIgnoreCase) ||
                          wheelPrefix.Equals("lb", StringComparison.OrdinalIgnoreCase);
        var ownSide = isLeftWheel ? left : right;
        if (ownSide is { } sideAmps)
            return new MotorCurrentValue(sideAmps / 2d, false); // side channel split over front/rear wheels

        var bmsGroup = WheelBmsGroupAmps(speed);
        if (bmsGroup is not { } groupAmps) return null;
        var otherSide = isLeftWheel ? right : left;
        var residual = otherSide is { } knownSide
            ? Math.Max(0, groupAmps - knownSide)
            : groupAmps;
        return new MotorCurrentValue(residual / (otherSide.HasValue ? 2d : 4d), false);
    }

    public double? CuttingGroupAmpsFor(double? liveLeftAmps = null, double? liveRightAmps = null)
    {
        var left = ResolveDirect(liveLeftAmps, _cuttingLeftDirectAmps);
        var right = ResolveDirect(liveRightAmps, _cuttingRightDirectAmps);
        return left.HasValue && right.HasValue
            ? left.Value + right.Value
            : _cuttingGroupBmsAmps;
    }

    public MotorCurrentValue? CuttingMotorCurrent(bool leftMotor,
        double? liveLeftAmps = null, double? liveRightAmps = null)
    {
        var left = ResolveDirect(liveLeftAmps, _cuttingLeftDirectAmps);
        var right = ResolveDirect(liveRightAmps, _cuttingRightDirectAmps);
        var own = leftMotor ? left : right;
        if (own is { } direct) return new MotorCurrentValue(direct, true);

        if (_cuttingGroupBmsAmps is not { } groupAmps) return null;
        var other = leftMotor ? right : left;
        return new MotorCurrentValue(other is { } known
            ? Math.Max(0, groupAmps - known)
            : groupAmps / 2d, false);
    }

    /// <summary>
    /// One visual budget of actual BMS discharge. Group amplitudes are direct controller
    /// totals when both verified channels are available, otherwise BMS group estimates.
    /// Never use this display model for safety.
    /// </summary>
    public readonly record struct GroupDistribution(
        double TotalAmps, double? WheelsAmps, double? CuttingAmps,
        double WheelsPercent, double CuttingPercent, double RemainderPercent,
        double VisibleWheelsPercent, double VisibleCuttingPercent, double VisibleRemainderPercent,
        bool MissingCalibration, bool EstimatesExceedBms);

    public static GroupDistribution? Distribute(
        double? wheelGroupAmps, double? cuttingGroupAmps, double? signedBmsAmps)
    {
        var discharge = DischargeAmps(signedBmsAmps);
        if (discharge is null || discharge.Value < 0.15) return null;
        var wheels = wheelGroupAmps is { } w && double.IsFinite(w) && w >= 0 ? w : (double?)null;
        var cutting = cuttingGroupAmps is { } c && double.IsFinite(c) && c >= 0 ? c : (double?)null;
        var wPct = wheels.GetValueOrDefault() / discharge.Value * 100;
        var cPct = cutting.GetValueOrDefault() / discharge.Value * 100;
        var remaining = Math.Max(0, 100 - wPct - cPct);

        // Drawing is clipped at 100% without changing the displayed percentages.
        var drawnWheels = Math.Min(100, wPct);
        var drawnCutting = Math.Min(100 - drawnWheels, cPct);
        var drawnRemaining = Math.Max(0, 100 - drawnWheels - drawnCutting);
        return new GroupDistribution(discharge.Value, wheels, cutting,
            wPct, cPct, remaining, drawnWheels, drawnCutting, drawnRemaining,
            wheels is null || cutting is null, wPct + cPct > 100.01);
    }

    public static double? SharePercent(double? estimatedGroupAmps, double? signedBmsAmps)
    {
        var discharge = DischargeAmps(signedBmsAmps);
        if (estimatedGroupAmps is not { } amps || !double.IsFinite(amps) || discharge is null) return null;
        if (amps == 0) return 0;
        if (discharge < 0.15) return null;
        return Math.Max(0, amps / discharge.Value * 100);
    }
}
