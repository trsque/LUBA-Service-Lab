using System;

namespace LubaLinkInspector.Services;

/// <summary>Deterministic workshop profile. The executor enforces actuator safety checks.</summary>
public static class BenchStressPlanner
{
    public readonly record struct Step(string Stage, int Index, string Next, double WheelPercent,
        bool CuttingEnabled, bool LiftCycle, double LiftFraction, bool AllowPeak, string Description);

    private static readonly double[] LiftFractions = { 0, .28, .70, 1, .60, .18 };

    // Reproducible irregular load changes: a captured cycle number always yields the same plan.
    private static int Variation(int cycle) => unchecked((int)((uint)cycle * 1103515245u + 12345u) & 0x7fffffff);

    public static Step At(TimeSpan elapsed, TimeSpan duration, int cycle,
        double maximumWheelPercent, bool wheels, bool cutters, bool lift, bool enablePeaks)
    {
        if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
        var ratio = Math.Clamp(elapsed.TotalSeconds / duration.TotalSeconds, 0, 1);
        cycle = Math.Max(0, cycle);
        maximumWheelPercent = Math.Clamp(maximumWheelPercent, 0, 100);
        Step Make(string stage, int index, string next, double percent, bool cutting,
            bool moveLift, bool peak, string description) =>
            new(stage, index, next, wheels ? Math.Clamp(percent, -maximumWheelPercent, maximumWheelPercent) : 0,
                cutters && cutting, lift && moveLift, LiftFractions[cycle % LiftFractions.Length],
                enablePeaks && peak, description);

        if (ratio >= 1) return Make("COMPLETE", 6, "—", 0, false, false, false, "Завершён");
        if (ratio < .05)
            return Make("WARMUP", 1, "MAX LOAD", 55 + cycle % 3 * 15,
                cycle % 6 < 4, cycle % 3 == 0, false, "Короткий контролируемый разгон");

        // The majority of the run keeps both motor groups on and the wheels near their selected limit.
        // A rare reverse interval stresses the drivetrain without rapid back-and-forth switching.
        // 28 s ON / 14 s OFF at the executor's 7 s phase cadence. Cutter STOP
        // and restart always use the existing verified group ON/OFF commands.
        var cuttingDuty = cycle % 6 < 4;
        var variation = Variation(cycle) % 4;
        var speed = variation == 0 ? 76 : variation == 1 ? 88 : variation == 2 ? 96 : 100;
        var reverse = cycle > 0 && cycle % 11 == 8;
        if (reverse) speed = -Math.Max(72, speed - 10);
        if (ratio < .70)
            return Make("MAX LOAD", 2, "SPEED VARIATION", speed,
                cuttingDuty, cycle % 3 == 0, true, "Высокая совместная нагрузка · редкие изменения скорости и направления");
        if (ratio < .90)
            return Make("SPEED VARIATION", 3, "CONTROLLED REVERSE", speed,
                cuttingDuty, cycle % 3 == 0, true, "Нерегулярные изменения скорости при постоянной нагрузке");
        if (ratio < .98)
            return Make("CONTROLLED REVERSE", 4, "FINISH", speed,
                cuttingDuty, cycle % 3 == 0, true, "Редкий реверс с остановкой перед сменой направления");
        return Make("FINISH", 5, "COMPLETE", 75,
            cuttingDuty, cycle % 3 == 0, false, "Завершение под тепловым контролем");
    }

    public static bool IsRecoverableMotorGroup(string subsystem) =>
        subsystem.Equals("WHEEL", StringComparison.OrdinalIgnoreCase) ||
        subsystem.Equals("CUTTING", StringComparison.OrdinalIgnoreCase) ||
        subsystem.Equals("LIFT", StringComparison.OrdinalIgnoreCase);
}
