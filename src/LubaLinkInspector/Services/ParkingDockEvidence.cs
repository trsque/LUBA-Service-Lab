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
        if (!Fresh(now, bmsAt) || bmsAt <= since || bmsChargeState is not 0)
            return false;

        var moved = Fresh(now, wheelAt) && wheelAt > since && wheelSpeed is > 0.02;
        return moved;
    }

    public static bool ConfirmedAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, DateTimeOffset? bmsAt) =>
        Fresh(now, bmsAt) && bmsAt > since && bmsChargeState is 1 or 2;

    public static bool ConfirmedOutside(
        DateTimeOffset now, double? bmsChargeState, DateTimeOffset? bmsAt) =>
        Fresh(now, bmsAt) && bmsChargeState is 0;

    public static bool ObservedReturningAfter(DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt) =>
        Fresh(now, systemStatusAt) && systemStatusAt > since && systemStatus == 14;
}

public sealed class ParkingPreflightException(string message) : Exception(message);
