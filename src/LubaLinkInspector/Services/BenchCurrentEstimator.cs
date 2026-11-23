using System;
using System.Collections.Generic;
using System.Linq;

namespace LubaLinkInspector.Services;

/// <summary>
/// Estimates additional *battery-side* current of verified actuator groups from
/// signed BMS readings. These are NOT measured individual motor currents.
/// The verified PDT API controls all four wheels together and both knives together.
/// Only group-level current is displayed; never use estimates for safety limits.
/// </summary>
public sealed class BenchCurrentEstimator
{
    private readonly SortedDictionary<double, double> _wheelGroupBySpeed = new();
    public double? IdleDischargeAmps { get; private set; }
    public double? CuttingGroupAmps { get; private set; }
    public string Status { get; private set; } = "Калибровка не выполнена";

    public IReadOnlyDictionary<double, double> WheelGroupSamples => _wheelGroupBySpeed;
    public bool HasSamples => _wheelGroupBySpeed.Count > 0 || CuttingGroupAmps.HasValue;

    // Robot BMS convention in this connection: negative = discharge, positive = charge.
    // Do not turn charging current into an apparent discharge measurement.
    public static double? DischargeAmps(double? signedBmsAmps) =>
        signedBmsAmps is { } current && double.IsFinite(current) && current <= 0.1
            ? Math.Max(0, -current) : null;

    public void SetIdle(double signedBmsAmps)
    {
        IdleDischargeAmps = DischargeAmps(signedBmsAmps)
            ?? throw new ArgumentException("BMS is charging or reading is invalid.", nameof(signedBmsAmps));
        _wheelGroupBySpeed.Clear();
        CuttingGroupAmps = null;
        Status = $"Покой: {IdleDischargeAmps.Value:0.00} A BMS";
    }

    private double Delta(double signedBmsAmps)
    {
        if (IdleDischargeAmps is null)
            throw new InvalidOperationException("Idle BMS baseline must be acquired first.");
        var demand = DischargeAmps(signedBmsAmps)
            ?? throw new ArgumentException("BMS discharge reading is unavailable.", nameof(signedBmsAmps));
        return Math.Max(0, demand - IdleDischargeAmps.Value);
    }

    public void AddWheelGroup(double speedMetersPerSecond, double signedBmsAmps)
    {
        if (!double.IsFinite(speedMetersPerSecond) || speedMetersPerSecond is < 0.2 or > 1.2)
            throw new ArgumentOutOfRangeException(nameof(speedMetersPerSecond));
        _wheelGroupBySpeed[Math.Round(Math.Abs(speedMetersPerSecond), 3)] = Delta(signedBmsAmps);
        Status = $"Колёса: {_wheelGroupBySpeed.Count} скоростей откалибровано";
    }

    public void SetCuttingGroup(double signedBmsAmps)
    {
        CuttingGroupAmps = Delta(signedBmsAmps);
        Status = "Группы колёс и ножей: калибровка завершена (оценка)";
    }

    public void SetStatus(string status) => Status = status;

    public double? WheelGroupAmps(double speedMetersPerSecond)
    {
        if (_wheelGroupBySpeed.Count == 0) return null;
        if (Math.Abs(speedMetersPerSecond) < 0.05) return 0;
        var speed = Math.Abs(speedMetersPerSecond);
        var points = _wheelGroupBySpeed.ToArray();
        if (speed <= points[0].Key) return points[0].Value * speed / points[0].Key;
        for (var i = 1; i < points.Length; i++)
        {
            if (speed > points[i].Key) continue;
            var lower = points[i - 1]; var upper = points[i];
            var fraction = (speed - lower.Key) / (upper.Key - lower.Key);
            return lower.Value + fraction * (upper.Value - lower.Value);
        }
        // Never extrapolate above the highest calibrated motor speed.
        return points[^1].Value;
    }

    /// <summary>
    /// One visual budget of actual BMS discharge. Group amplitudes are estimates from
    /// separately verified group commands; a missing group remains unallocated, not
    /// silently reported as electronics. Never use this display model for safety.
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

        // Drawing is clipped at 100% *without* changing actual displayed percentages.
        // If estimates exceed the measured BMS total, show a visible warning.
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
