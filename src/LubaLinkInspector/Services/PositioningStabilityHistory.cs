namespace LubaLinkInspector.Services;

/// <summary>
/// Read-only, per-workspace RTK history. Missing telemetry is not evidence of lost FIX.
/// Durations reflect only intervals between sufficiently close observed samples.
/// </summary>
public enum ObservedRtkState { NoData, Fix, Float, None }

public sealed record RtkStateTransition(
    DateTimeOffset Time, ObservedRtkState Previous, ObservedRtkState Current);

public sealed class PositioningStabilityHistory
{
    private static readonly TimeSpan MaxSampleGap = TimeSpan.FromSeconds(3);
    private const int MaxEvents = 80;
    private readonly Queue<RtkStateTransition> _events = new();
    private DateTimeOffset? _lastAt;
    private DateTimeOffset? _firstKnownAt;
    private DateTimeOffset? _firstFixAt;
    private ObservedRtkState _state = ObservedRtkState.NoData;
    private TimeSpan _knownDuration;
    private TimeSpan _fixDuration;
    private TimeSpan _currentLossDuration;
    private TimeSpan _longestConfirmedLoss;
    private int _lossCount;
    private bool _lossActive;

    public ObservedRtkState Current => _state;
    public IReadOnlyList<RtkStateTransition> Events => _events.ToArray();
    public int LossCount => _lossCount;
    public TimeSpan KnownDuration => _knownDuration;
    public TimeSpan FixDuration => _fixDuration;
    public TimeSpan LongestConfirmedLoss =>
        _currentLossDuration > _longestConfirmedLoss ? _currentLossDuration : _longestConfirmedLoss;
    public TimeSpan? TimeToFirstFix =>
        _firstKnownAt is { } start && _firstFixAt is { } fix ? fix - start : null;
    public double? FixRatio => _knownDuration > TimeSpan.Zero
        ? _fixDuration.TotalSeconds / _knownDuration.TotalSeconds : null;

    public void Reset()
    {
        _events.Clear();
        _lastAt = _firstKnownAt = _firstFixAt = null;
        _state = ObservedRtkState.NoData;
        _knownDuration = _fixDuration = _currentLossDuration = _longestConfirmedLoss = TimeSpan.Zero;
        _lossCount = 0;
        _lossActive = false;
    }

    public void Observe(DateTimeOffset at, int? rtkStatus)
    {
        var state = rtkStatus switch
        {
            4 => ObservedRtkState.Fix,
            5 => ObservedRtkState.Float,
            >= 0 and <= 3 => ObservedRtkState.None,
            _ => ObservedRtkState.NoData // Unknown OEM enums must not be invented.
        };

        if (_lastAt is { } last)
        {
            if (at <= last) return; // Duplicate UI refresh or out-of-order packet.
            var gap = at - last;
            if (gap > MaxSampleGap)
            {
                // No interpolated coverage across a packet/disconnection gap.
                Transition(at, ObservedRtkState.NoData);
            }
            else if (_state != ObservedRtkState.NoData && state != ObservedRtkState.NoData)
            {
                _knownDuration += gap;
                if (_state == ObservedRtkState.Fix) _fixDuration += gap;
                if (_lossActive && _state is ObservedRtkState.Float or ObservedRtkState.None)
                    _currentLossDuration += gap;
            }
        }

        if (state != ObservedRtkState.NoData)
        {
            _firstKnownAt ??= at;
            if (state == ObservedRtkState.Fix) _firstFixAt ??= at;
        }
        Transition(at, state);
        _lastAt = at;
    }

    public void MarkTelemetryStale(DateTimeOffset at)
    {
        if (_lastAt is null || at <= _lastAt || _state == ObservedRtkState.NoData) return;
        // Don't infer how long FIX or a loss continued after the final packet.
        Transition(at, ObservedRtkState.NoData);
        _lastAt = at;
    }

    private void Transition(DateTimeOffset at, ObservedRtkState next)
    {
        var previous = _state;
        if (next == previous) return;
        if (previous == ObservedRtkState.Fix &&
            (next is ObservedRtkState.Float or ObservedRtkState.None))
        {
            _lossCount++;
            _lossActive = true;
            _currentLossDuration = TimeSpan.Zero;
        }
        if (_lossActive && (next is ObservedRtkState.Fix or ObservedRtkState.NoData))
        {
            if (_currentLossDuration > _longestConfirmedLoss)
                _longestConfirmedLoss = _currentLossDuration;
            _lossActive = false;
            _currentLossDuration = TimeSpan.Zero;
        }
        _state = next;
        _events.Enqueue(new RtkStateTransition(at, previous, next));
        while (_events.Count > MaxEvents) _events.Dequeue();
    }
}
