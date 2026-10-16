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
        double? bmsChargeState, double? bmsCurrent, DateTimeOffset? bmsAt)
    {
        // Mammotion DeviceWorkState CHARGING=15 (legacy value 6 was incorrect).
        if (Fresh(now, systemStatusAt) && systemStatus == 15)
            return "DeviceWorkState CHARGING (15)";
        if (!Fresh(now, bmsAt)) return null;
        if (bmsChargeState is > 0) return "BMS charge_state > 0";
        if (bmsCurrent is > 0.10) return "BMS positive charging current";
        return null;
    }

    public static bool ObservedOffDockAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, double? bmsCurrent, DateTimeOffset? bmsAt,
        double? wheelSpeed, DateTimeOffset? wheelAt)
    {
        if (ConfirmedSource(now, systemStatus, systemStatusAt, bmsChargeState, bmsCurrent, bmsAt) is not null)
            return false;
        // A new explicit NON-CHARGING device state is stronger than expiring a
        // cached charge packet. A missing state report can never clear the dock.
        if (Fresh(now, systemStatusAt) && systemStatusAt > since &&
            systemStatus is >= 0 and not 15)
            return true;

        // BMS-only fallback needs both new charging-state evidence and actual
        // post-undock wheel motion. At full charge, zero amps alone is insufficient.
        return Fresh(now, bmsAt) && bmsAt > since &&
               bmsChargeState is <= 0 && bmsCurrent is <= 0.10 &&
               Fresh(now, wheelAt) && wheelAt > since &&
               wheelSpeed is > 0.02;
    }

    public static bool ObservedReturningAfter(DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt) =>
        Fresh(now, systemStatusAt) && systemStatusAt > since && systemStatus == 14;
}

public sealed class ParkingPreflightException(string message) : Exception(message);
