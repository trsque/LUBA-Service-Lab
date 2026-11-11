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
        if (Fresh(now, systemStatusAt) && systemStatus is { } state)
        {
            if (state == 15) return "DeviceWorkState CHARGING (15)";
            // An explicit fresh NON-CHARGING state outranks a cached BMS
            // charge_state, which can remain 2 after the actual exit.
            return null;
        }
        if (!Fresh(now, bmsAt)) return null;
        // BMS charge_state alone is NOT physical dock evidence: it can persist
        // through a zero-current pause and during station exit.
        return bmsCurrent is > 0.10 ? "BMS positive charging current" : null;
    }

    public static bool ObservedOffDockAfter(
        DateTimeOffset since, DateTimeOffset now,
        int? systemStatus, DateTimeOffset? systemStatusAt,
        double? bmsChargeState, double? bmsCurrent, DateTimeOffset? bmsAt,
        double? wheelSpeed, DateTimeOffset? wheelAt)
    {
        // A new explicit state after our own OEM exit command beats a latched
        // BMS charge_state=2. Never promote an old state to post-command proof.
        if (Fresh(now, systemStatusAt) && systemStatusAt > since)
            return systemStatus is >= 0 and not 15;
        if (ConfirmedSource(now, systemStatus, systemStatusAt, bmsChargeState, bmsCurrent, bmsAt) is not null)
            return false;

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
