using LubaLinkInspector.Services;

static void Check(bool ok, string details)
{
    if (!ok) throw new Exception("Parking state regression: " + details);
}

var now = new DateTimeOffset(2026, 12, 3, 16, 0, 0, TimeSpan.Zero);
var recent = now.AddSeconds(-1);
var stale = now.AddSeconds(-13);

string? Dock(double? chargeState, DateTimeOffset? receivedAt) =>
    ParkingDockEvidence.ConfirmedSource(now, null, null,
        chargeState, null, null, receivedAt);

Check(Dock(0, recent) is null, "charge_state=0 is outside the station");
Check(Dock(1, recent) is not null, "charge_state=1 confirms contact with the station before charging");
Check(Dock(2, recent) is not null, "charge_state=2 confirms active charging and docking");
Check(Dock(1, stale) is null, "stale charge_state=1 must expire");
Check(Dock(2, stale) is null, "stale charge_state=2 must expire");
Check(Dock(null, recent) is null, "missing charge state is inconclusive");

var since = now.AddSeconds(-4);
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    null, null, 1, null, recent, 0.4, recent),
    "state 1 plus motion is still docked until state 0 is received");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    null, null, 2, null, recent, 0.4, recent),
    "state 2 plus motion is still charging/docked");
Check(ParkingDockEvidence.ObservedOffDockAfter(since, now,
    null, null, 0, null, recent, 0.4, recent),
    "state 0 plus fresh wheel motion confirms departure");

Check(ParkingDockEvidence.ConfirmedAfter(since, now, null, null, 1, null, recent),
    "state 1 confirms a new docking event");
Check(ParkingDockEvidence.ConfirmedAfter(since, now, null, null, 2, null, recent),
    "state 2 confirms a new charging/docking event");
Check(!ParkingDockEvidence.ConfirmedAfter(since, now, null, null, 0, null, recent),
    "state 0 cannot confirm docking");

Console.WriteLine("Parking state regression passed.");
