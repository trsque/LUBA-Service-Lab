namespace LubaLinkInspector.Services;

public static class ParkingDockEvidence
{
    public static readonly TimeSpan MaximumAge = TimeSpan.FromSeconds(12);

    private static bool Fresh(DateTimeOffset now, DateTimeOffset? receivedAt) =>
        receivedAt is { } at && now >= at && now - at <= MaximumAge;

    /// <summary>
    /// Docking is confirmed only by the BMS charge state value 1.
    /// SOC, current and DeviceWorkState are deliberately not used here.
    /// </summary>
    public static string? ConfirmedSource(
        DateTimeOffset now, int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, double? bmsCurrent, double? bmsLevel, DateTimeOffset? bmsAt)
    {
        if (Fresh(now, bmsAt) && bmsChargeState is 1)
            return "BMS bat_charge_state = 1 (docked)";

        return null;
    }

    /// <summary>
    /// The robot is considered off the station only after a fresh BMS state
    /// different from 1 is received together with post-command wheel movement.
    /// </summary>
    public static bool ObservedOffDockAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, double? bmsCurrent, DateTimeOffset? bmsAt,
        double? wheelSpeed, DateTimeOffset? wheelAt)
    {
        if (!Fresh(now, bmsAt) || bmsAt <= since || bmsChargeState is 1)
            return false;

        var moved = Fresh(now, wheelAt) && wheelAt > since && wheelSpeed is > 0.02;
        return moved;
    }

    public static bool ConfirmedAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, DateTimeOffset? bmsAt) =>
        Fresh(now, bmsAt) && bmsAt > since && bmsChargeState is 1;

    public static bool ObservedReturningAfter(DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt) =>
        Fresh(now, systemStatusAt) && systemStatusAt > since && systemStatus == 14;
}

public sealed class ParkingPreflightException(string message) : Exception(message);
