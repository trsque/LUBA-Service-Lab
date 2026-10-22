using LubaLinkInspector.Services;

static void Check(bool condition, string reason)
{
    if (!condition) throw new Exception("Task end regression: " + reason);
}

foreach (var active in new[] { 13, 14, 19, 20, 39, 45, 46, 47 })
    Check(TaskEndStateVerifier.IsActiveJob(active), $"active state {active}");
foreach (var idle in new[] { 0, 3, 10, 11, 15, 16, 48, 52 })
    Check(!TaskEndStateVerifier.IsActiveJob(idle), $"inactive state {idle}");
Check(!TaskEndStateVerifier.IsActiveJob(null), "unknown is not authorization");
Check(TaskEndStateVerifier.IsAutoMapping(45) && TaskEndStateVerifier.IsAutoMapping(46) &&
      TaskEndStateVerifier.IsAutoMapping(47) && !TaskEndStateVerifier.IsAutoMapping(13),
      "mapping state family");
Check(TaskEndStateVerifier.UseAutoMapReset(46), "paused mapping uses OEM PDT Reset");
Check(!TaskEndStateVerifier.UseAutoMapReset(45) &&
      !TaskEndStateVerifier.UseAutoMapReset(47) &&
      !TaskEndStateVerifier.UseAutoMapReset(13) &&
      !TaskEndStateVerifier.UseAutoMapReset(19), "no guessed reset for unrelated jobs");
Check(TaskEndStateVerifier.IsVerifiedReady(11) &&
      !TaskEndStateVerifier.IsVerifiedReady(19) &&
      !TaskEndStateVerifier.IsVerifiedReady(15), "READY 11 is required");

var now = DateTimeOffset.UtcNow;
var evidence = new TaskEndStateEvidence(now);
evidence.Observe(now.AddSeconds(-1), 11);
evidence.Observe(now, 11);
Check(!evidence.ConfirmedEnded, "stale pre-state cannot confirm");
evidence.Observe(now.AddSeconds(1), null);
Check(!evidence.ConfirmedEnded, "partial telemetry cannot confirm");
evidence.Observe(now.AddSeconds(2), 11);
Check(!evidence.ConfirmedEnded, "a single READY is not sufficient");
evidence.Observe(now.AddSeconds(2), 11);
Check(!evidence.ConfirmedEnded, "duplicated RX timestamp");
evidence.Observe(now.AddSeconds(3), 19);
Check(!evidence.ConfirmedEnded, "pause resets READY streak");
evidence.Observe(now.AddSeconds(4), 11);
evidence.Observe(now.AddSeconds(5), 11);
Check(evidence.ConfirmedEnded && evidence.LatestState == 11,
      "two fresh READY packets after command must confirm");

var other = new TaskEndStateEvidence(now);
Check(!other.ConfirmedEnded && other.LatestState == -1, "per robot/request isolation");
Check(TaskEndStateVerifier.VerifiedOutcome(true, false, false) ==
    "TASK ENDED · STATE VERIFIED (NO ACK)",
    "VA32XZEJ two READY reports must confirm lifecycle despite missing ACK");
Check(TaskEndStateVerifier.VerifiedOutcome(true, true, false).StartsWith("TASK ENDED"),
    "ACK and fresh READY confirm termination");
Check(TaskEndStateVerifier.VerifiedOutcome(true, false, true).StartsWith("TASK ENDED"),
    "Auto Map PDT reset with READY confirms lifecycle");
Check(TaskEndStateVerifier.VerifiedOutcome(false, true, false) == "INCONCLUSIVE",
    "ACK alone without fresh state cannot confirm termination");
Check(TaskEndStateVerifier.VerifiedOutcome(false, false, false) == "INCONCLUSIVE",
    "no ACK and no state is not success");
Console.WriteLine("Task end regression passed.");
