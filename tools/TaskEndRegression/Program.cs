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

var headerAt = DateTimeOffset.UtcNow;
Check(TaskEndStateVerifier.CanOfferHeaderAction(true, false, false, 19,
    headerAt.AddSeconds(-2), headerAt), "fresh PAUSED enables header END TASK");
Check(TaskEndStateVerifier.CanOfferHeaderAction(true, false, false, 13,
    headerAt.AddSeconds(-2), headerAt), "fresh WORKING enables header END TASK");
Check(!TaskEndStateVerifier.CanOfferHeaderAction(true, false, false, 11,
    headerAt.AddSeconds(-1), headerAt), "READY disables header END TASK");
Check(!TaskEndStateVerifier.CanOfferHeaderAction(true, false, false, 19,
    headerAt.AddSeconds(-13), headerAt), "stale active task disables header END TASK");
Check(!TaskEndStateVerifier.CanOfferHeaderAction(true, false, false, 19,
    null, headerAt), "unknown RX disables header END TASK");
Check(!TaskEndStateVerifier.CanOfferHeaderAction(false, false, false, 19,
    headerAt, headerAt), "disconnected robot disables header END TASK");
Check(!TaskEndStateVerifier.CanOfferHeaderAction(true, true, false, 19,
    headerAt, headerAt), "other test disables header END TASK");
Check(!TaskEndStateVerifier.CanOfferHeaderAction(true, false, true, 19,
    headerAt, headerAt), "inflight command disables duplicate header click");
Check(!TaskEndStateVerifier.CanOfferHeaderAction(true, false, false, 19,
    headerAt.AddSeconds(1), headerAt), "future timestamp not accepted");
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

static byte[] BuildOemTx(int receiver, int action)
{
    var ctl = new LubaLinkInspector.Protocol.ProtoWriter().Varint(1, 1)
        .Varint(2, (ulong)action).ToArray();
    var nav = new LubaLinkInspector.Protocol.ProtoWriter().Bytes(37, ctl).ToArray();
    return new LubaLinkInspector.Protocol.ProtoWriter()
        .Varint(1, 240).Varint(2, 7).Varint(3, (ulong)receiver)
        .Bytes(11, nav).ToArray();
}
var sample17 = Convert.ToHexString(BuildOemTx(17, 4));
Check(LubaLinkInspector.Services.TaskEndFrameInspector.TryParse(sample17, out var parsed, out _)
      && parsed is { Receiver: 17, Action: 4, TaskType: 1 }, "OEM navigation17 decode");
Check(LubaLinkInspector.Services.TaskEndFrameInspector.Compare(sample17,
      LubaLinkInspector.Models.TaskEndTestingReceiver.Navigation17).Contains("MATCH"),
      "receiver17 matched");
Check(LubaLinkInspector.Services.TaskEndFrameInspector.Compare(sample17,
      LubaLinkInspector.Models.TaskEndTestingReceiver.LegacyMain1).Contains("RECEIVER MISMATCH"),
      "receiver1 differs");
Check(LubaLinkInspector.Services.TaskEndFrameInspector.Compare(
      Convert.ToHexString(BuildOemTx(1, 4)),
      LubaLinkInspector.Models.TaskEndTestingReceiver.LegacyMain1).Contains("MATCH"),
      "legacy receiver1 matched");
Check(LubaLinkInspector.Services.TaskEndFrameInspector.Compare(
      Convert.ToHexString(BuildOemTx(17, 5)),
      LubaLinkInspector.Models.TaskEndTestingReceiver.Navigation17).Contains("COMMAND MISMATCH"),
      "PARK does not equal END TASK");
Check(!LubaLinkInspector.Services.TaskEndFrameInspector.TryParse("zz", out _, out _),
      "invalid OEM hex rejected");
Console.WriteLine("Task end regression passed.");
