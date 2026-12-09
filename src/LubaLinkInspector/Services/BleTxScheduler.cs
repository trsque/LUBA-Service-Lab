using System.Diagnostics;

namespace LubaLinkInspector.Services;

public enum BleTxPriority
{
    Critical = 0,
    Service = 1,
    Normal = 2,
    Background = 3
}

public enum BleTxOutcome
{
    Sent,
    DroppedStale,
    DroppedDuplicate,
    DroppedQueueLimit,
    Cancelled,
    Failed
}

public sealed record BleTxProfile(
    long Id,
    string Summary,
    BleTxPriority Priority,
    string? DeduplicationKey,
    DateTimeOffset EnqueuedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset CompletedAt,
    TimeSpan QueueWait,
    TimeSpan TxDuration,
    int Attempts,
    BleTxOutcome Outcome,
    string? Detail);

internal sealed class BleTransientTransportException : Exception
{
    public BleTransientTransportException(string message) : base(message) { }

    public BleTransientTransportException(string message, Exception innerException)
        : base(message, innerException) { }
}

/// <summary>
/// One bounded sender for all FF01 traffic.  Only background work may be dropped;
/// safety and service commands wait for capacity and are then selected by priority.
/// </summary>
internal sealed class BleTxScheduler : IAsyncDisposable
{
    private sealed class WorkItem
    {
        public required long Id { get; init; }
        public required string Summary { get; init; }
        public required BleTxPriority Priority { get; init; }
        public required DateTimeOffset EnqueuedAt { get; init; }
        public required Func<CancellationToken, Task> TransmitAsync { get; init; }
        public required TaskCompletionSource<BleTxProfile> Completion { get; init; }
        public string? DeduplicationKey { get; init; }
        public TimeSpan? MaxQueueAge { get; init; }
        public int MaxRetries { get; init; }
        public CancellationToken CancellationToken { get; init; }
        public CancellationTokenRegistration CancellationRegistration { get; set; }
        public LinkedListNode<WorkItem>? Node { get; set; }
    }

    private readonly object _sync = new();
    private readonly LinkedList<WorkItem>[] _queues =
        Enumerable.Range(0, 4).Select(_ => new LinkedList<WorkItem>()).ToArray();
    private readonly Dictionary<string, WorkItem> _deduplicated = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _ready = new(0);
    private readonly SemaphoreSlim _queueCapacity;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _worker;
    private readonly int _backgroundQueueLimit;
    private bool _disposed;
    private long _nextId;
    private int _backgroundQueued;

    public BleTxScheduler(int queueCapacity = 96, int backgroundQueueLimit = 24)
    {
        if (queueCapacity < 4) throw new ArgumentOutOfRangeException(nameof(queueCapacity));
        if (backgroundQueueLimit < 1 || backgroundQueueLimit >= queueCapacity)
            throw new ArgumentOutOfRangeException(nameof(backgroundQueueLimit));
        _queueCapacity = new SemaphoreSlim(queueCapacity, queueCapacity);
        _backgroundQueueLimit = backgroundQueueLimit;
        _worker = Task.Run(ProcessAsync);
    }

    public event Action<BleTxProfile>? Profiled;

    public int QueuedCount
    {
        get
        {
            lock (_sync) return _queues.Sum(queue => queue.Count);
        }
    }

    public async Task<BleTxProfile> ScheduleAsync(
        string summary,
        BleTxPriority priority,
        Func<CancellationToken, Task> transmitAsync,
        string? deduplicationKey = null,
        TimeSpan? maxQueueAge = null,
        int? maxRetries = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        ArgumentNullException.ThrowIfNull(transmitAsync);
        cancellationToken.ThrowIfCancellationRequested();

        WorkItem? existing;
        lock (_sync)
        {
            ThrowIfDisposed();
            existing = FindDuplicate(deduplicationKey);
            if (existing is null && priority == BleTxPriority.Background &&
                _backgroundQueued >= _backgroundQueueLimit)
                return CreateDroppedProfile(summary, priority, deduplicationKey,
                    BleTxOutcome.DroppedQueueLimit, "background queue limit");
        }
        if (existing is not null)
            return await AwaitDuplicateAsync(existing, summary, cancellationToken).ConfigureAwait(false);

        // Background telemetry never waits and therefore cannot build an unbounded backlog.
        if (priority == BleTxPriority.Background)
        {
            if (!_queueCapacity.Wait(0))
                return CreateDroppedProfile(summary, priority, deduplicationKey,
                    BleTxOutcome.DroppedQueueLimit, "TX queue full");
        }
        else
        {
            await _queueCapacity.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        WorkItem item;
        lock (_sync)
        {
            if (_disposed)
            {
                _queueCapacity.Release();
                throw new ObjectDisposedException(nameof(BleTxScheduler));
            }

            existing = FindDuplicate(deduplicationKey);
            if (existing is not null)
            {
                _queueCapacity.Release();
                item = existing;
            }
            else if (priority == BleTxPriority.Background &&
                     _backgroundQueued >= _backgroundQueueLimit)
            {
                _queueCapacity.Release();
                return CreateDroppedProfile(summary, priority, deduplicationKey,
                    BleTxOutcome.DroppedQueueLimit, "background queue limit");
            }
            else
            {
                item = new WorkItem
                {
                    Id = Interlocked.Increment(ref _nextId),
                    Summary = summary,
                    Priority = priority,
                    DeduplicationKey = string.IsNullOrWhiteSpace(deduplicationKey)
                        ? null
                        : deduplicationKey,
                    EnqueuedAt = DateTimeOffset.UtcNow,
                    TransmitAsync = transmitAsync,
                    MaxQueueAge = maxQueueAge,
                    MaxRetries = maxRetries ?? DefaultRetries(priority),
                    // Once accepted, a STOP must finish even when its UI caller stops awaiting it.
                    CancellationToken = priority == BleTxPriority.Critical
                        ? CancellationToken.None
                        : cancellationToken,
                    Completion = new TaskCompletionSource<BleTxProfile>(
                        TaskCreationOptions.RunContinuationsAsynchronously)
                };
                item.Node = _queues[(int)priority].AddLast(item);
                if (priority == BleTxPriority.Background) _backgroundQueued++;
                if (item.DeduplicationKey is not null)
                    _deduplicated.Add(item.DeduplicationKey, item);
                if (item.CancellationToken.CanBeCanceled)
                    item.CancellationRegistration = item.CancellationToken.Register(
                        () => CancelQueued(item));
                _ready.Release();
            }
        }

        if (existing is not null)
            return await AwaitDuplicateAsync(item, summary, cancellationToken).ConfigureAwait(false);
        return await item.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public int DropPendingNonCritical(string reason)
    {
        List<WorkItem> dropped;
        lock (_sync)
        {
            dropped = _queues.Skip(1).SelectMany(queue => queue).ToList();
            foreach (var queue in _queues.Skip(1)) queue.Clear();
            foreach (var item in dropped)
            {
                item.Node = null;
                if (item.DeduplicationKey is not null)
                    _deduplicated.Remove(item.DeduplicationKey);
            }
            _backgroundQueued = 0;
        }

        foreach (var item in dropped)
        {
            item.CancellationRegistration.Dispose();
            _queueCapacity.Release();
            var profile = CreateProfile(item, null, DateTimeOffset.UtcNow, TimeSpan.Zero, 0,
                BleTxOutcome.DroppedStale, reason);
            item.Completion.TrySetResult(profile);
            Publish(profile);
        }
        return dropped.Count;
    }

    public int DropPendingBackground(string reason)
    {
        List<WorkItem> dropped;
        lock (_sync)
        {
            var queue = _queues[(int)BleTxPriority.Background];
            dropped = queue.ToList();
            queue.Clear();
            foreach (var item in dropped)
            {
                item.Node = null;
                if (item.DeduplicationKey is not null)
                    _deduplicated.Remove(item.DeduplicationKey);
            }
            _backgroundQueued -= dropped.Count;
        }

        foreach (var item in dropped)
        {
            item.CancellationRegistration.Dispose();
            _queueCapacity.Release();
            var profile = CreateProfile(item, null, DateTimeOffset.UtcNow, TimeSpan.Zero, 0,
                BleTxOutcome.DroppedStale, reason);
            item.Completion.TrySetResult(profile);
            Publish(profile);
        }
        return dropped.Count;
    }

    private async Task ProcessAsync()
    {
        try
        {
            while (true)
            {
                await _ready.WaitAsync(_lifetime.Token).ConfigureAwait(false);
                WorkItem? item;
                lock (_sync)
                {
                    item = DequeueNext();
                }
                if (item is null) continue;
                _queueCapacity.Release();

                var now = DateTimeOffset.UtcNow;
                if (item.CancellationToken.IsCancellationRequested)
                {
                    Complete(item, CreateProfile(item, null, now, TimeSpan.Zero, 0,
                        BleTxOutcome.Cancelled, "request cancelled before TX"));
                    continue;
                }
                if (item.Priority == BleTxPriority.Background && item.MaxQueueAge is { } maxAge &&
                    now - item.EnqueuedAt > maxAge)
                {
                    Complete(item, CreateProfile(item, null, now, TimeSpan.Zero, 0,
                        BleTxOutcome.DroppedStale, $"queue age exceeded {maxAge.TotalMilliseconds:0} ms"));
                    continue;
                }

                var startedAt = DateTimeOffset.UtcNow;
                var stopwatch = Stopwatch.StartNew();
                var attempts = 0;
                try
                {
                    using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                        _lifetime.Token, item.CancellationToken);
                    while (true)
                    {
                        attempts++;
                        try
                        {
                            await item.TransmitAsync(linkedCancellation.Token).ConfigureAwait(false);
                            break;
                        }
                        catch (BleTransientTransportException) when (attempts <= item.MaxRetries)
                        {
                            await Task.Delay(RetryDelay(attempts), linkedCancellation.Token).ConfigureAwait(false);
                        }
                    }
                    stopwatch.Stop();
                    Complete(item, CreateProfile(item, startedAt, DateTimeOffset.UtcNow,
                        stopwatch.Elapsed, attempts, BleTxOutcome.Sent, null));
                }
                catch (OperationCanceledException) when (item.CancellationToken.IsCancellationRequested)
                {
                    stopwatch.Stop();
                    Complete(item, CreateProfile(item, startedAt, DateTimeOffset.UtcNow,
                        stopwatch.Elapsed, attempts, BleTxOutcome.Cancelled, "request cancelled"));
                }
                catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
                {
                    stopwatch.Stop();
                    Complete(item, CreateProfile(item, startedAt, DateTimeOffset.UtcNow,
                        stopwatch.Elapsed, attempts, BleTxOutcome.Cancelled, "scheduler stopped"));
                    break;
                }
                catch (Exception error)
                {
                    stopwatch.Stop();
                    var profile = CreateProfile(item, startedAt, DateTimeOffset.UtcNow,
                        stopwatch.Elapsed, attempts, BleTxOutcome.Failed, error.Message);
                    RemoveDeduplication(item);
                    item.CancellationRegistration.Dispose();
                    item.Completion.TrySetException(error);
                    Publish(profile);
                }
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Normal scheduler shutdown.
        }
        finally
        {
            CancelRemaining();
        }
    }

    private WorkItem? DequeueNext()
    {
        foreach (var queue in _queues)
        {
            if (queue.First is not { } node) continue;
            queue.RemoveFirst();
            node.Value.Node = null;
            if (node.Value.Priority == BleTxPriority.Background) _backgroundQueued--;
            return node.Value;
        }
        return null;
    }

    private WorkItem? FindDuplicate(string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : _deduplicated.GetValueOrDefault(key);

    private async Task<BleTxProfile> AwaitDuplicateAsync(
        WorkItem existing, string duplicateSummary, CancellationToken cancellationToken)
    {
        var original = await existing.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        var duplicate = original with
        {
            Id = Interlocked.Increment(ref _nextId),
            Summary = duplicateSummary,
            Outcome = original.Outcome == BleTxOutcome.Sent
                ? BleTxOutcome.DroppedDuplicate
                : original.Outcome,
            Detail = original.Outcome == BleTxOutcome.Sent
                ? $"coalesced with TX #{existing.Id}"
                : original.Detail
        };
        Publish(duplicate);
        return duplicate;
    }

    private BleTxProfile CreateDroppedProfile(string summary, BleTxPriority priority,
        string? key, BleTxOutcome outcome, string detail)
    {
        var now = DateTimeOffset.UtcNow;
        var profile = new BleTxProfile(Interlocked.Increment(ref _nextId), summary, priority, key,
            now, null, now, TimeSpan.Zero, TimeSpan.Zero, 0, outcome, detail);
        Publish(profile);
        return profile;
    }

    private static BleTxProfile CreateProfile(WorkItem item, DateTimeOffset? startedAt,
        DateTimeOffset completedAt, TimeSpan txDuration, int attempts, BleTxOutcome outcome,
        string? detail) =>
        new(item.Id, item.Summary, item.Priority, item.DeduplicationKey, item.EnqueuedAt,
            startedAt, completedAt, startedAt is { } started ? started - item.EnqueuedAt : TimeSpan.Zero,
            txDuration, attempts, outcome, detail);

    private void Complete(WorkItem item, BleTxProfile profile)
    {
        RemoveDeduplication(item);
        item.CancellationRegistration.Dispose();
        item.Completion.TrySetResult(profile);
        Publish(profile);
    }

    private void CancelQueued(WorkItem item)
    {
        var removed = false;
        lock (_sync)
        {
            if (item.Node is not { } node) return;
            _queues[(int)item.Priority].Remove(node);
            item.Node = null;
            if (item.Priority == BleTxPriority.Background) _backgroundQueued--;
            if (item.DeduplicationKey is not null &&
                _deduplicated.TryGetValue(item.DeduplicationKey, out var current) &&
                ReferenceEquals(current, item))
                _deduplicated.Remove(item.DeduplicationKey);
            removed = true;
        }
        if (!removed) return;
        _queueCapacity.Release();
        var profile = CreateProfile(item, null, DateTimeOffset.UtcNow, TimeSpan.Zero, 0,
            BleTxOutcome.Cancelled, "request cancelled while queued");
        item.Completion.TrySetCanceled(item.CancellationToken);
        Publish(profile);
    }

    private void RemoveDeduplication(WorkItem item)
    {
        if (item.DeduplicationKey is null) return;
        lock (_sync)
        {
            if (_deduplicated.TryGetValue(item.DeduplicationKey, out var current) &&
                ReferenceEquals(current, item))
                _deduplicated.Remove(item.DeduplicationKey);
        }
    }

    private void Publish(BleTxProfile profile)
    {
        try { Profiled?.Invoke(profile); }
        catch { /* Profiling must never break BLE safety traffic. */ }
    }

    private void CancelRemaining()
    {
        List<WorkItem> remaining;
        lock (_sync)
        {
            remaining = _queues.SelectMany(queue => queue).ToList();
            foreach (var queue in _queues) queue.Clear();
            _deduplicated.Clear();
            _backgroundQueued = 0;
        }
        foreach (var item in remaining)
        {
            item.CancellationRegistration.Dispose();
            _queueCapacity.Release();
            var profile = CreateProfile(item, null, DateTimeOffset.UtcNow, TimeSpan.Zero, 0,
                BleTxOutcome.Cancelled, "scheduler stopped");
            item.Completion.TrySetCanceled();
            Publish(profile);
        }
    }

    private static int DefaultRetries(BleTxPriority priority) => priority switch
    {
        BleTxPriority.Critical => 3,
        BleTxPriority.Service => 2,
        BleTxPriority.Normal => 1,
        _ => 0
    };

    private static TimeSpan RetryDelay(int attempt) =>
        TimeSpan.FromMilliseconds(Math.Min(600, 75 * (1 << Math.Min(attempt - 1, 3))));

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(BleTxScheduler));
    }

    public async ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _lifetime.Cancel();
        _ready.Release();
        try { await _worker.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        _lifetime.Dispose();
        _ready.Dispose();
        _queueCapacity.Dispose();
    }
}
