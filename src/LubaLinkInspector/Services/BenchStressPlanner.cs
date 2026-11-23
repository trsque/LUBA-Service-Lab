using System;

namespace LubaLinkInspector.Services;

/// <summary>Deterministic workshop profile. The executor enforces actuator safety checks.</summary>
public static class BenchStressPlanner
{
    public readonly record struct Step(string Stage, int Index, string Next, double WheelPercent,
        bool CuttingEnabled, bool LiftCycle, double LiftFraction, bool AllowPeak, string Description);

    private static readonly double[] SpeedTransitions = { 25, 70, 35, 100, 45, 80, 30, 90 };
    private static readonly double[] LiftFractions = { 0, .28, .70, 1, .60, .18 };

    public static Step At(TimeSpan elapsed, TimeSpan duration, int cycle,
        double maximumWheelPercent, bool wheels, bool cutters, bool lift, bool enablePeaks)
    {
        if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
        var ratio = Math.Clamp(elapsed.TotalSeconds / duration.TotalSeconds, 0, 1);
        cycle = Math.Max(0, cycle);
        maximumWheelPercent = Math.Clamp(maximumWheelPercent, 0, 100);
        Step Make(string stage, int index, string next, double percent, bool cutting,
            bool moveLift, bool peak, string description) =>
            new(stage, index, next, wheels ? Math.Clamp(percent, 0, maximumWheelPercent) : 0,
                cutters && cutting, lift && moveLift, LiftFractions[cycle % LiftFractions.Length],
                enablePeaks && peak, description);

        if (ratio >= 1) return Make("COMPLETE", 6, "—", 0, false, false, false, "Завершён");
        if (ratio < .20)
            return Make("ACCEL / BRAKE", 1, "SPEED CHANGES", cycle % 4 == 3 ? 0 : 20 + (cycle % 4) * 23,
                cycle % 4 != 3, cycle % 3 == 0, false, "Разгон и торможение");
        if (ratio < .40)
            return Make("SPEED CHANGES", 2, "REPEATED STARTS", SpeedTransitions[cycle % SpeedTransitions.Length],
                cycle % 3 != 2, cycle % 3 == 0, false, "Быстрые переходы скорости без реверса");
        if (ratio < .60)
            return Make("REPEATED STARTS", 3, "COMBINED LOAD", cycle % 2 == 0 ? 0 : 70,
                cycle % 2 != 0, cycle % 4 == 0, false, "Повторные пуски с паузой");
        if (ratio < .80)
            return Make("COMBINED LOAD", 4, "SUSTAINED LOAD", cycle % 3 == 0 ? 70 : 90,
                true, cycle % 2 == 0, true, "Совместная нагрузка колёс, ножей и подъёма");
        return Make("SUSTAINED LOAD", 5, "COMPLETE", 65,
            true, cycle % 4 == 0, false, "Длительная нагрузка с тепловым контролем");
    }

    public static bool IsRecoverableMotorGroup(string subsystem) =>
        subsystem.Equals("WHEEL", StringComparison.OrdinalIgnoreCase) ||
        subsystem.Equals("CUTTING", StringComparison.OrdinalIgnoreCase) ||
        subsystem.Equals("LIFT", StringComparison.OrdinalIgnoreCase);
}
