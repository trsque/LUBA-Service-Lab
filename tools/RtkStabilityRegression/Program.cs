using LubaLinkInspector.Services;

static void Check(bool condition, string reason)
{
    if (!condition) throw new Exception("RTK stability regression: " + reason);
}

var t = new DateTimeOffset(2026, 10, 16, 10, 0, 0, TimeSpan.Zero);
var history = new PositioningStabilityHistory();

history.Observe(t, 1); // Confirmed NONE, not a packet failure.
history.Observe(t.AddSeconds(1), 4);
history.Observe(t.AddSeconds(2), 4);
history.Observe(t.AddSeconds(3), 5);
history.Observe(t.AddSeconds(4), 5);
history.Observe(t.AddSeconds(5), 4);
Check(history.LossCount == 1, "one observed FIX -> FLOAT loss");
Check(history.Current == ObservedRtkState.Fix, "recovery to FIX");
Check(history.TimeToFirstFix == TimeSpan.FromSeconds(1), "first FIX delay");
Check(history.KnownDuration == TimeSpan.FromSeconds(5), "known intervals");
Check(history.FixDuration == TimeSpan.FromSeconds(2), "FIX intervals");
Check(Math.Abs(history.FixRatio!.Value - 0.4) < 0.00001, "time-weighted FIX ratio");
Check(history.LongestConfirmedLoss == TimeSpan.FromSeconds(2), "observed loss duration");

var transitionsBefore = history.Events.Count;
history.Observe(t.AddSeconds(5), 3);
history.Observe(t.AddSeconds(4), 3);
Check(history.Events.Count == transitionsBefore, "duplicate/out-of-order UI updates");

history.MarkTelemetryStale(t.AddSeconds(9));
Check(history.Current == ObservedRtkState.NoData, "stale becomes NO DATA");
Check(history.LossCount == 1, "stale is not another lost FIX");
Check(history.KnownDuration == TimeSpan.FromSeconds(5), "no invented duration over silence");
history.Observe(t.AddSeconds(10), 5);
Check(history.LossCount == 1, "FLOAT after missing packets not counted as observed FIX loss");
history.Observe(t.AddSeconds(11), 42);
Check(history.Current == ObservedRtkState.NoData, "unknown OEM enum must be NO DATA");

var otherRobot = new PositioningStabilityHistory();
Check(otherRobot.Events.Count == 0 && otherRobot.LossCount == 0, "isolated robot workspaces");

var busy = new PositioningStabilityHistory();
for (var i = 0; i < 200; i++)
    busy.Observe(t.AddSeconds(i), i % 2 == 0 ? 4 : 5);
Check(busy.Events.Count == 80, "bounded transition memory");
busy.Reset();
Check(busy.Events.Count == 0 && busy.LossCount == 0 && busy.FixRatio is null,
    "reset must clear all session counters");

Console.WriteLine("RTK stability regression passed.");
