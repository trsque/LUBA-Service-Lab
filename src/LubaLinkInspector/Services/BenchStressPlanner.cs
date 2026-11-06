using System;

namespace LubaLinkInspector.Services;

/// <summary>
/// Pure, deterministic, OFFLINE plan for safe service-stand testing.
/// Does not control the robot. The active session must still enforce all
/// protocol, battery, safety and motor-temperature interlocks.
/// </summary>
public static class BenchStressPlanner
{
    public readonly record struct Step(
        string Stage, int Index, string Next, double WheelPercent,
        bool CuttingEnabled, bool LiftCycle, double LiftFraction,
        bool AllowPeak, string Description);

    private static readonly double[] VariableWheelWave =
        { 20, 40, 65, 35, 60, 0, -25, 30, 55, 0 };
    private static readonly double[] RetestWave =
        { 20, 45, 65, 30, 0, 35, 55, 0 };
    private static readonly double[] LiftFractions =
        { 0.0, 0.28, 0.70, 1.0, 0.60, 0.18 };

    public static Step At(TimeSpan elapsed, TimeSpan duration, int cycle,
        double maximumWheelPercent, bool wheels, bool cutters, bool lift, bool enablePeaks)
    {
        if (duration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration));
        var ratio = Math.Clamp(elapsed.TotalSeconds / duration.TotalSeconds, 0, 1);
        cycle = Math.Max(0, cycle);
        maximumWheelPercent = Math.Clamp(maximumWheelPercent, 0, 100);
        var liftFraction = LiftFractions[cycle % LiftFractions.Length];

        Step Make(string stage, int index, string next, double target, bool cut,
            bool moveLift, bool peak, string description)
            => new(stage, index, next,
                wheels ? Math.CopySign(Math.Min(Math.Abs(target), maximumWheelPercent), target) : 0,
                cutters && cut, lift && moveLift, liftFraction,
                enablePeaks && peak, description);

        if (ratio >= 1) return Make("COMPLETE", 8, "—", 0, false, false, false, "Завершён");
        if (ratio >= 0.91) return Make("COOLDOWN", 7, "COMPLETE", 0, false, false, false, "Охлаждение и наблюдение");
        if (ratio < 0.04) return Make("PREPARE", 1, "RAMP-UP", 0, false, false, false, "Исходная телеметрия");
        if (ratio < 0.15)
        {
            var fraction = (ratio - 0.04) / 0.11;
            return Make("RAMP-UP", 2, "VARIABLE LOAD", 20 + 35 * fraction, true,
                cycle % 3 == 0, false, "Мягкий разгон и отклик моторов");
        }
        if (ratio < 0.43) return Make("VARIABLE LOAD", 3, "COMBINED PEAKS",
            VariableWheelWave[cycle % VariableWheelWave.Length], cycle % 5 != 3,
            cycle % 3 == 0, false, "Скоростные переходы, паузы и безопасный реверс");
        if (ratio < 0.63) return Make("COMBINED PEAKS", 4, "SUSTAINED LOAD",
            VariableWheelWave[cycle % VariableWheelWave.Length], true,
            cycle % 3 == 0, true, "Совместная нагрузка с короткими пиками");
        if (ratio < 0.81) return Make("SUSTAINED LOAD", 5, "RETEST",
            cycle % 4 == 0 ? 40 : 60, true, cycle % 4 == 0, true,
            "Длительная работа с температурным контролем");
        return Make("RETEST", 6, "COOLDOWN",
            RetestWave[cycle % RetestWave.Length], cycle % 4 != 3,
            cycle % 3 == 0, false, "Повторяем безопасный профиль после прогрева");
    }

    /// <summary>
    /// A group is a verified actuator interface, not an individual physical motor.
    /// Present firmware can stop wheels or both cutters as groups, not individually.
    /// </summary>
    public static bool IsRecoverableMotorGroup(string subsystem) =>
        subsystem.Equals("WHEEL", StringComparison.OrdinalIgnoreCase) ||
        subsystem.Equals("CUTTING", StringComparison.OrdinalIgnoreCase) ||
        subsystem.Equals("LIFT", StringComparison.OrdinalIgnoreCase);
}
