using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public enum PdtInfoDisposition
{
    Authoritative,
    Late,
    Duplicate,
    Orphan,
    StaleConnection
}

public sealed record PdtInfoTiming(
    DateTimeOffset EnqueuedAt,
    DateTimeOffset? TxStartedAt,
    DateTimeOffset? TxCompletedAt,
    DateTimeOffset FirstFrameAt,
    DateTimeOffset CompleteFrameAt,
    DateTimeOffset DecodedAt)
{
    public TimeSpan? QueueWait => TxStartedAt is { } started ? started - EnqueuedAt : null;
    public TimeSpan? Tx => TxStartedAt is { } started && TxCompletedAt is { } completed
        ? completed - started
        : null;
    public TimeSpan? FirstRx => TxCompletedAt is { } completed ? FirstFrameAt - completed : null;
    public TimeSpan CompleteRx => CompleteFrameAt - FirstFrameAt;
    public TimeSpan Decode => DecodedAt - CompleteFrameAt;
    public TimeSpan Total => DecodedAt - EnqueuedAt;
}

public sealed record PdtInfoObservation(
    PdtInfoSnapshot Snapshot,
    PdtInfoDisposition Disposition,
    long RequestConnectionGeneration,
    long CurrentConnectionGeneration,
    PdtInfoTiming? Timing,
    string Detail)
{
    public bool IsAuthoritative => Disposition == PdtInfoDisposition.Authoritative;
}

/// <summary>
/// Exact PDT_INFO request/response correlation. Timed-out entries are retained long enough to
/// classify the 9-12 minute replies observed in live LUBA captures instead of presenting them
/// as the result of a newer button press.
/// </summary>
internal sealed class PdtInfoCorrelationLedger
{
    private enum RequestState
    {
        Active,
        TimedOut,
        Completed,
        Late
    }

    private sealed class Entry
    {
        public required string SessionId { get; init; }
        public required int PdtType { get; init; }
        public required long ConnectionGeneration { get; init; }
        public required DateTimeOffset EnqueuedAt { get; init; }
        public DateTimeOffset? TxStartedAt { get; set; }
        public DateTimeOffset? TxCompletedAt { get; set; }
        public DateTimeOffset LastTransitionAt { get; set; }
        public RequestState State { get; set; } = RequestState.Active;
    }

    private readonly object _sync = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly int _capacity;
    private readonly TimeSpan _retention;

    public PdtInfoCorrelationLedger(int capacity = 256, TimeSpan? retention = null)
    {
        if (capacity < 8) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
        _retention = retention ?? TimeSpan.FromMinutes(30);
    }

    public void Register(string sessionId, int pdtType, long connectionGeneration,
        DateTimeOffset enqueuedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        lock (_sync)
        {
            Prune(enqueuedAt);
            if (_entries.ContainsKey(sessionId))
                throw new InvalidOperationException($"PDT_INFO sessionId уже зарегистрирован: {sessionId}");
            _entries.Add(sessionId, new Entry
            {
                SessionId = sessionId,
                PdtType = pdtType,
                ConnectionGeneration = connectionGeneration,
                EnqueuedAt = enqueuedAt,
                LastTransitionAt = enqueuedAt
            });
            EnforceCapacity();
        }
    }

    public void MarkTransmitted(string sessionId, DateTimeOffset txStartedAt,
        DateTimeOffset txCompletedAt)
    {
        lock (_sync)
        {
            if (!_entries.TryGetValue(sessionId, out var entry) || entry.State != RequestState.Active)
                return;
            entry.TxStartedAt = txStartedAt;
            entry.TxCompletedAt = txCompletedAt;
            entry.LastTransitionAt = txCompletedAt;
        }
    }

    public bool MarkTimedOut(string sessionId, DateTimeOffset timedOutAt)
    {
        lock (_sync)
        {
            if (!_entries.TryGetValue(sessionId, out var entry) || entry.State != RequestState.Active)
                return false;
            entry.State = RequestState.TimedOut;
            entry.LastTransitionAt = timedOutAt;
            return true;
        }
    }

    public PdtInfoObservation Observe(PdtInfoSnapshot snapshot, long currentConnectionGeneration,
        DateTimeOffset firstFrameAt, DateTimeOffset completeFrameAt, DateTimeOffset decodedAt)
    {
        lock (_sync)
        {
            Prune(decodedAt);
            if (!_entries.TryGetValue(snapshot.SessionId, out var entry))
                return new PdtInfoObservation(snapshot, PdtInfoDisposition.Orphan, -1,
                    currentConnectionGeneration, null,
                    "sessionId не зарегистрирован в текущем журнале корреляции");

            var timing = new PdtInfoTiming(entry.EnqueuedAt, entry.TxStartedAt,
                entry.TxCompletedAt, firstFrameAt, completeFrameAt, decodedAt);
            if (snapshot.PdtType != entry.PdtType)
                return new PdtInfoObservation(snapshot, PdtInfoDisposition.Orphan,
                    entry.ConnectionGeneration, currentConnectionGeneration, timing,
                    $"тип ответа {snapshot.PdtType?.ToString() ?? "?"} не совпадает с ожидаемым {entry.PdtType}");
            if (entry.ConnectionGeneration != currentConnectionGeneration)
                return new PdtInfoObservation(snapshot, PdtInfoDisposition.StaleConnection,
                    entry.ConnectionGeneration, currentConnectionGeneration, timing,
                    "ответ относится к предыдущему BLE-подключению");

            return entry.State switch
            {
                RequestState.Active => CompleteAuthoritative(entry, snapshot,
                    currentConnectionGeneration, timing, decodedAt),
                RequestState.TimedOut => CompleteLate(entry, snapshot,
                    currentConnectionGeneration, timing, decodedAt),
                _ => new PdtInfoObservation(snapshot, PdtInfoDisposition.Duplicate,
                    entry.ConnectionGeneration, currentConnectionGeneration, timing,
                    "повторный ответ уже завершённой сессии; актуальные данные не изменены")
            };
        }
    }

    private static PdtInfoObservation CompleteAuthoritative(Entry entry, PdtInfoSnapshot snapshot,
        long currentConnectionGeneration, PdtInfoTiming timing, DateTimeOffset decodedAt)
    {
        entry.State = RequestState.Completed;
        entry.LastTransitionAt = decodedAt;
        return new PdtInfoObservation(snapshot, PdtInfoDisposition.Authoritative,
            entry.ConnectionGeneration, currentConnectionGeneration, timing,
            "точное совпадение активного sessionId и BLE-подключения");
    }

    private static PdtInfoObservation CompleteLate(Entry entry, PdtInfoSnapshot snapshot,
        long currentConnectionGeneration, PdtInfoTiming timing, DateTimeOffset decodedAt)
    {
        entry.State = RequestState.Late;
        entry.LastTransitionAt = decodedAt;
        return new PdtInfoObservation(snapshot, PdtInfoDisposition.Late,
            entry.ConnectionGeneration, currentConnectionGeneration, timing,
            "ответ пришёл после тайм-аута; актуальные данные не изменены");
    }

    private void Prune(DateTimeOffset now)
    {
        var expired = _entries.Values
            .Where(entry => entry.State != RequestState.Active &&
                            now - entry.LastTransitionAt > _retention)
            .Select(entry => entry.SessionId)
            .ToArray();
        foreach (var sessionId in expired) _entries.Remove(sessionId);
    }

    private void EnforceCapacity()
    {
        if (_entries.Count <= _capacity) return;
        foreach (var entry in _entries.Values
                     .Where(entry => entry.State != RequestState.Active)
                     .OrderBy(entry => entry.LastTransitionAt)
                     .Take(_entries.Count - _capacity)
                     .ToArray())
            _entries.Remove(entry.SessionId);
    }
}

/// <summary>Bounded timeout backoff for manual/automatic PDT_INFO 54 retries.</summary>
internal sealed class Pdt54Backoff
{
    private readonly object _sync = new();
    private int _consecutiveTimeouts;
    private DateTimeOffset _nextAllowedAt = DateTimeOffset.MinValue;

    public TimeSpan Remaining(DateTimeOffset now)
    {
        lock (_sync) return _nextAllowedAt > now ? _nextAllowedAt - now : TimeSpan.Zero;
    }

    public TimeSpan RecordTimeout(DateTimeOffset now)
    {
        lock (_sync)
        {
            _consecutiveTimeouts = Math.Min(_consecutiveTimeouts + 1, 6);
            var seconds = Math.Min(300, 15 * (1 << (_consecutiveTimeouts - 1)));
            var delay = TimeSpan.FromSeconds(seconds);
            _nextAllowedAt = now + delay;
            return delay;
        }
    }

    public void RecordAuthoritativeSuccess()
    {
        lock (_sync)
        {
            _consecutiveTimeouts = 0;
            _nextAllowedAt = DateTimeOffset.MinValue;
        }
    }
}
