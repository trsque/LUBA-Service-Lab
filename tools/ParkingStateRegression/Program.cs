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
    double? bmsLevel = null, DateTimeOffset? bmsAt = null) =>
    ParkingDockEvidence.ConfirmedSource(now, state, stateAt,
        chargeState, current, bmsLevel, bmsAt);

Check(Dock(15, recent, 0, 0, null, recent) is not null,
    "CHARGING 15 confirms docking even at zero amps/full charge");
Check(Dock(6, recent) is null, "legacy 6 is not charging state");
Check(Dock(15, stale) is null, "old dock status must expire");
Check(Dock(11, recent, 0, 0, 100, recent) is not null,
    "100% BMS with near-zero current confirms docked station");
Check(Dock(11, recent, 0, 0, 100, recent) is not null,
    "100% BMS with near-zero current confirms docked station");
Check(Dock(11, recent, 0, 0, null, recent) is null,
    "READY plus 0A is NOT proof of docking");
Check(Dock(null, null, 1, 0, null, recent) is not null,
    "fresh charging BMS state with 0A confirms a fully charged dock");
Check(Dock(11, recent, 2, 0, null, recent) is not null,
    "fresh charge_state=2 and 0A confirms dock while work state is READY");
Check(Dock(11, recent, 2, -0.01, null, recent) is null,
    "negative current is not dock evidence even with charging state");
Check(Dock(11, recent, 0, 0, null, recent) is null,
    "zero current without charging state is inconclusive");
Check(Dock(11, recent, 2, 0, null, stale) is null,
    "stale BMS charging state and 0A cannot confirm dock");
Check(Dock(14, recent, 2, 0.22, null, recent) is not null,
    "measured positive current confirms electrical dock even if work state lags");
Check(Dock(null, null, 0, 0.22, null, recent) is not null,
    "fresh positive charging current is evidence");
Check(Dock(null, null, 0, 0.22, null, stale) is null,
    "stale BMS cannot confirm dock");
Check(Dock(null, null) is null, "absent telemetry is not an asserted failure");

var since = now.AddSeconds(-4);
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    11, recent, 2, 0, recent, null, null),
    "READY without wheel motion is not physical undock proof");
Check(ParkingDockEvidence.ObservedOffDockAfter(since, now,
    11, recent, 2, 0, recent, 0.4, recent),
    "READY plus fresh wheel motion trumps cached charge_state=2");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    11, since.AddSeconds(-1), 2, 0, recent, null, null),
    "pre-command work state cannot prove post-command undock");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    11, recent, 0, 0, recent, null, null),
    "new READY and zero current without motion remain inconclusive");
Check(!ParkingDockEvidence.ObservedOffDockAfter(since, now,
    11, recent, 0, 0.22, recent, 0.4, recent),
    "new positive charging current prevents false undock even with wheel telemetry");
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
Check(ParkingDockEvidence.ConfirmedAfter(since, now, 15, recent, null, null),
    "post-command charging work state confirms redock");
Check(!ParkingDockEvidence.ConfirmedAfter(since, now, 15, since.AddSeconds(-1), 0.3, since.AddSeconds(-1)),
    "old dock and current cannot confirm a new docking event");

var motion = new ParkingExitMotionTracker(since);
motion.Observe(since.AddSeconds(-1), 0.3);
Check(motion.Samples == 0, "pre-command wheel RX must not count");
motion.Observe(since.AddSeconds(1), 0.3);
motion.Observe(since.AddSeconds(2), 0.3);
motion.Observe(since.AddSeconds(2), 0.8);
Check(motion.Samples == 2 && Math.Abs(motion.EstimatedMeters - 0.3) < 0.001,
    "only unique fresh linear-speed RX contributes to estimated distance");
motion.Observe(since.AddSeconds(8), 0.3);
Check(Math.Abs(motion.EstimatedMeters - 0.3) < 0.001,
    "telemetry gaps cannot be extrapolated into robot travel");

Console.WriteLine("Parking state regression passed.");
