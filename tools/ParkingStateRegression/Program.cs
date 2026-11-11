using LubaLinkInspector.Services;

static void Check(bool ok, string details)
{
    if (!ok) throw new Exception("Parking state regression: " + details);
}
var now = new DateTimeOffset(2026, 10, 16, 13, 0, 0, TimeSpan.Zero);
var recent = now.AddSeconds(-1);
var stale = now.AddSeconds(-13);
string? Dock(int? state, DateTimeOffset? stateAt,
    double? chargeState = null, double? current = null,
    DateTimeOffset? bmsAt = null) =>
    ParkingDockEvidence.ConfirmedSource(now, state, stateAt,
        chargeState, current, bmsAt);

Check(Dock(15, recent, 0, 0, recent) is not null,
    "CHARGING 15 confirms docking even at zero amps/full charge");
Check(Dock(6, recent) is null, "legacy 6 is not charging state");
Check(Dock(15, stale) is null, "old dock status must expire");
Check(Dock(11, recent, 0, 0, recent) is null,
    "READY plus 0A is NOT proof of docking");
Check(Dock(null, null, 1, 0, recent) is null,
    "positive charge_state without current is NOT proof of physical docking");
Check(Dock(11, recent, 2, 0, recent) is null,
    "cached charge_state=2 does NOT defeat fresh non-charging work state");
Check(Dock(14, recent, 2, 0.22, recent) is null,
    "fresh RETURNING state outranks positive BMS current");
Check(Dock(null, null, 0, 0.22, recent) is not null,
    "fresh positive charging current is evidence");
Check(Dock(null, null, 0, 0.22, stale) is null,
    "stale BMS cannot confirm dock");
Check(Dock(null, null) is null, "absent telemetry is not an asserted failure");

var since = now.AddSeconds(-4);
Check(ParkingDockEvidence.ObservedOffDockAfter(since, now,
    11, recent, 2, 0, recent, null, null),
    "fresh post-undock READY trumps cached charge_state=2");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    11, since.AddSeconds(-1), 2, 0, recent, null, null),
    "pre-command work state cannot prove post-command undock");
Check(ParkingDockEvidence.ObservedOffDockAfter(since, now,
    11, recent, 0, 0, recent, null, null),
    "new explicit READY after undock confirms loss of charging state");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    15, recent, 0, 0, recent, 0.5, recent),
    "explicit CHARGING blocks false undock confirmation");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    15, stale, 0, 0, stale, 0.5, recent),
    "old dock packet expiry + motion alone is not proof of undock");
Check(ParkingDockEvidence.ObservedOffDockAfter(since, now,
    null, null, 0, 0, recent, 0.5, recent),
    "new BMS stopped-charging plus fresh wheel motion");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    null, null, 0, 0, recent, null, null),
    "no movement with BMS 0 alone is inconclusive");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    null, null, 0, 0, stale, 0.5, recent),
    "stale BMS cannot prove undock");

Check(ParkingDockEvidence.ObservedReturningAfter(since, now, 14, recent),
    "actual Mammotion RETURNING 14");
Check(!ParkingDockEvidence.ObservedReturningAfter(since, now, 8, recent),
    "legacy 8 is not returning");
Check(!ParkingDockEvidence.ObservedReturningAfter(since, now, 14, stale),
    "pre-command/stale RETURNING cannot confirm PARK");
Check(!ParkingDockEvidence.ObservedReturningAfter(since, now, null, recent),
    "missing state cannot confirm PARK");

Console.WriteLine("Parking state regression passed.");
