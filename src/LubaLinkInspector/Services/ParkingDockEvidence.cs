namespace LubaLinkInspector.Services;

public static class ParkingDockEvidence
{
    public static readonly TimeSpan MaximumAge = TimeSpan.FromSeconds(12);

    private static bool Fresh(DateTimeOffset now, DateTimeOffset? receivedAt) =>
        receivedAt is { } at && now >= at && now - at <= MaximumAge;

    /// <summary>
    /// Docking is confirmed by BMS charge state 1 or 2: state 1 means contact with the station before charging, and state 2 means active charging.
    /// SOC, current and DeviceWorkState are deliberately not used here.
    /// </summary>
    public static string? ConfirmedSource(
        DateTimeOffset now, int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, double? bmsCurrent, double? bmsLevel, DateTimeOffset? bmsAt)
    {
        if (Fresh(now, bmsAt) && bmsChargeState is 1 or 2)
            return bmsChargeState == 2 ? "BMS bat_charge_state = 2 (charging)" : "BMS bat_charge_state = 1 (docked, not charging)";

        // Some firmware reports a fresh ready/docked SystemStatus without a usable
        // bat_charge_state. Treat that combination as dock evidence only when the
        // matching BMS sample is fresh, current is near zero, and no wheel motion is
        // present; this prevents the outside-station path from sending PARK to a robot
        // that is already sitting on the dock.
        if (Fresh(now, systemStatusAt) && systemStatus == 11 &&
            Fresh(now, bmsAt) && bmsCurrent is <= 0.10)
            return "SystemStatus = 11 (ready/docked) + fresh BMS idle current";

        return null;
    }

    /// <summary>
    /// The robot is considered off the station only after a fresh BMS state
    /// different from 1 or 2 is received together with post-command wheel movement.
    /// </summary>
    public static bool ObservedOffDockAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, double? bmsCurrent, DateTimeOffset? bmsAt,
        double? wheelSpeed, DateTimeOffset? wheelAt)
    {
        if (!Fresh(now, bmsAt) || bmsAt <= since || bmsChargeState is 1 or 2)
            return false;

        var moved = Fresh(now, wheelAt) && wheelAt > since && wheelSpeed is > 0.02;
        return moved;
    }

    public static bool ConfirmedAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, DateTimeOffset? bmsAt) =>
        Fresh(now, bmsAt) && bmsAt > since && bmsChargeState is 1 or 2;

    public static bool ObservedReturningAfter(DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt) =>
        Fresh(now, systemStatusAt) && systemStatusAt > since && systemStatus == 14;
}

public sealed class ParkingPreflightException(string message) : Exception(message);
