namespace LubaLinkInspector.Services;

/// <summary>
/// Evidence-only work-state classifier based on the observed DeviceWorkState
/// generations. OEM task-end ACK is not a terminal-state confirmation.
/// </summary>
public static class TaskEndStateVerifier
{
    public static bool IsActiveJob(int? state) => state is
        13 or 14 or 19 or 20 or 39 or 45 or 46 or 47;

    // Header action must use one fresh, same-connection task status.
    public static bool CanOfferHeaderAction(bool connected, bool serviceBusy,
        bool taskEndBusy, int? deviceWorkState, DateTimeOffset? statusRxAt, DateTimeOffset now) =>
        connected && !serviceBusy && !taskEndBusy &&
        IsActiveJob(deviceWorkState) && statusRxAt is { } received &&
        received <= now && now - received <= TimeSpan.FromSeconds(12);

    public static bool IsAutoMapping(int? state) => state is 45 or 46 or 47;

    // PDT Reset is allowed only for a confirmed paused mapping lifecycle.
    // Never switch a robot into service mode while actively auto-mapping.
    public static bool UseAutoMapReset(int? state) => state == 46;

    public static bool IsVerifiedReady(int? state) => state == 11;
    
    /// <summary>
    /// The final lifecycle state is independent from an optional OEM task-control
    /// ACK. No ACK must be reported, but must not overwrite two fresh READY reports.
    /// </summary>
    public static string VerifiedOutcome(bool confirmedEnded, bool ackReceived, bool pausedAutoMap)
    {
        if (!confirmedEnded) return "INCONCLUSIVE";
        return ackReceived || pausedAutoMap
            ? "TASK ENDED · STATE VERIFIED"
            : "TASK ENDED · STATE VERIFIED (NO ACK)";
    }
}

/// <summary>
/// Requires two distinct, fresh, post-command READY status messages.
/// No state can be inferred from a cached status or a missing packet.
/// The READY state is task-lifecycle evidence, NOT a physical motor STOP.
/// </summary>
public sealed class TaskEndStateEvidence(DateTimeOffset commandTime)
{
    private DateTimeOffset _lastReceivedAt = commandTime;
    public int LatestState { get; private set; } = -1;
    public int ConsecutiveReadyReports { get; private set; }
    public bool ConfirmedEnded => ConsecutiveReadyReports >= 2;

    public void Observe(DateTimeOffset receivedAt, int? systemStatus)
    {
        if (receivedAt <= _lastReceivedAt || systemStatus is null) return;
        _lastReceivedAt = receivedAt;
        LatestState = systemStatus.Value;
        ConsecutiveReadyReports = TaskEndStateVerifier.IsVerifiedReady(systemStatus)
            ? ConsecutiveReadyReports + 1
            : 0;
    }
}
