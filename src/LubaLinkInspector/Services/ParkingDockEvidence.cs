namespace LubaLinkInspector.Services;

/// <summary>
/// Conservatively identifies docking evidence from the official LUBA DeviceWorkState
/// or recent BMS charge telemetry. A zero charging current is NOT proof of undocking.
/// </summary>
public static class ParkingDockEvidence
{
    public static readonly TimeSpan MaximumAge = TimeSpan.FromSeconds(12);

    private static bool Fresh(DateTimeOffset now, DateTimeOffset? receivedAt) =>
        receivedAt is { } at && now >= at && now - at <= MaximumAge;

    public static string? ConfirmedSource(
        DateTimeOffset now, int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, double? bmsCurrent, double? bmsLevel, DateTimeOffset? bmsAt)
    {
        // A fresh full battery with near-zero current is the expected idle state
        // of a robot resting on its station. This evidence must precede the
        // generic non-charging interpretation, which otherwise reports outside.
        if (Fresh(now, bmsAt) && bmsLevel is >= 95.0 and <= 100.0 &&
            bmsCurrent is >= -0.20 and <= 0.20)
            return "BMS SOC ≥95% with current within ±0.20 A (docked)";

        // Measured incoming current is physical evidence even when a work-state
        // report says STANDBY. At full charge, zero current is valid only when
        // the same fresh BMS sample still reports a charging state. A negative
        // current is discharge and never proves contact by itself.
        if (Fresh(now, bmsAt) && bmsCurrent is > 0.15)
            return "BMS positive charging current";
        if (Fresh(now, bmsAt) && bmsChargeState is > 0 && bmsCurrent is >= 0 and <= 0.15)
            return "BMS charging state with non-negative current";
        // Mammotion DeviceWorkState CHARGING=15 (legacy value 6 was incorrect).
        if (Fresh(now, systemStatusAt) && systemStatus is { } state)
        {
            if (state == 15) return "DeviceWorkState CHARGING (15)";
            return null;
        }
        return null;
    }

    public static bool ObservedOffDockAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, double? bmsCurrent, DateTimeOffset? bmsAt,
        double? wheelSpeed, DateTimeOffset? wheelAt)
    {
        // Ignore pre-command BMS samples. A positive *new* current or a new
        // CHARGING state prevents a false off-dock verdict.
        if (Fresh(now, bmsAt) && bmsAt > since && bmsCurrent is > 0.10)
            return false;
        if (Fresh(now, systemStatusAt) && systemStatusAt > since && systemStatus == 15)
            return false;
        // A non-charging work state alone can also be reported while still on
        // the contacts. Require measured post-command wheel motion.
        var moved = Fresh(now, wheelAt) && wheelAt > since && wheelSpeed is > 0.02;
        if (!moved) return false;
        if (Fresh(now, systemStatusAt) && systemStatusAt > since &&
            systemStatus is >= 0 and not 15)
            return true;
        return Fresh(now, bmsAt) && bmsAt > since &&
               bmsChargeState is <= 0 && bmsCurrent is <= 0.10;
    }

    public static bool ConfirmedAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsCurrent, DateTimeOffset? bmsAt) =>
        (Fresh(now, systemStatusAt) && systemStatusAt > since && systemStatus == 15) ||
        (Fresh(now, bmsAt) && bmsAt > since && bmsCurrent is > 0.10);

    public static bool ObservedReturningAfter(DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt) =>
        Fresh(now, systemStatusAt) && systemStatusAt > since && systemStatus == 14;
}

public sealed class ParkingPreflightException(string message) : Exception(message);
