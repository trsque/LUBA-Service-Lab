using LubaLinkInspector.Models;
using LubaLinkInspector.Services;

var t0 = DateTimeOffset.Parse("2026-10-29T16:33:08.677Z");
var ledger = new PdtInfoCorrelationLedger();
ledger.Register("old", 54, 1, t0);
ledger.MarkTransmitted("old", t0.AddMilliseconds(5), t0.AddMilliseconds(12));
Assert(ledger.MarkTimedOut("old", t0.AddSeconds(8)), "timeout transition");
ledger.Register("current", 54, 1, t0.AddMinutes(9));
var late = ledger.Observe(Snapshot("old"), 1, t0.AddMinutes(9).AddSeconds(13.8),
    t0.AddMinutes(9).AddSeconds(13.821), t0.AddMinutes(9).AddSeconds(13.823));
Assert(late.Disposition == PdtInfoDisposition.Late, "old session must be LATE");
var current = ledger.Observe(Snapshot("current"), 1, t0.AddMinutes(9).AddSeconds(14),
    t0.AddMinutes(9).AddSeconds(14.02), t0.AddMinutes(9).AddSeconds(14.03));
Assert(current.IsAuthoritative, "current exact session must be authoritative");
Assert(ledger.Observe(Snapshot("current"), 1, t0.AddMinutes(9).AddSeconds(15),
    t0.AddMinutes(9).AddSeconds(15.01), t0.AddMinutes(9).AddSeconds(15.02)).Disposition == PdtInfoDisposition.Duplicate,
    "repeat must be duplicate");
Assert(ledger.Observe(Snapshot("unknown"), 1, t0, t0, t0).Disposition == PdtInfoDisposition.Orphan,
    "unknown session must be orphan");

var backoff = new Pdt54Backoff();
Assert(backoff.RecordTimeout(t0) == TimeSpan.FromSeconds(15), "first backoff");
Assert(backoff.RecordTimeout(t0) == TimeSpan.FromSeconds(30), "second backoff");
backoff.RecordAuthoritativeSuccess();
Assert(backoff.Remaining(t0) == TimeSpan.Zero, "success resets backoff");

Assert(BlePollingProfile.Create(BleWorkloadMode.Live, false, false).SuppressSlowPdt == false, "LIVE probes");
Assert(BlePollingProfile.Create(BleWorkloadMode.Service, false, false).SuppressSlowPdt, "SERVICE suppression");
Assert(BlePollingProfile.Create(BleWorkloadMode.Archive, false, false).LoopDelay == TimeSpan.FromSeconds(10), "ARCHIVE cadence");
var modes = new BleWorkloadController();
using (modes.Enter(BleWorkloadMode.Service))
using (modes.Enter(BleWorkloadMode.Archive)) Assert(modes.CurrentMode == BleWorkloadMode.Archive, "ARCHIVE priority");
Assert(modes.CurrentMode == BleWorkloadMode.Live, "scope restoration");

Console.WriteLine("BLE flow correlation/workload regression: PASS");

static PdtInfoSnapshot Snapshot(string id) => new(id, 54,
    new Dictionary<string, string> { ["PDT_LIDAR"] = "PASS" }, "PDT_LIDAR=PASS");
static void Assert(bool value, string name) { if (!value) throw new InvalidOperationException(name); }
