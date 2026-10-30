using LubaLinkInspector.Services;

await PriorityIsStrictAndFifoAsync();
await BackgroundIsCoalescedAsync();
await BackgroundQueueIsBoundedAsync();
await StaleBackgroundIsDroppedAsync();
await QueuedCancellationPreventsTransmitAsync();
await TransientBusyUsesBoundedBackoffAsync();
Console.WriteLine("BLE TX scheduler regression: PASS");

static async Task PriorityIsStrictAndFifoAsync()
{
    await using var scheduler = new BleTxScheduler(8, 4);
    var order = new List<string>();
    var entered = NewSignal();
    var release = NewSignal();
    var blocker = scheduler.ScheduleAsync("blocker", BleTxPriority.Normal, async _ =>
    {
        order.Add("blocker");
        entered.TrySetResult();
        await release.Task;
    });
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

    var background1 = Queue("background-1", BleTxPriority.Background);
    var service1 = Queue("service-1", BleTxPriority.Service);
    var background2 = Queue("background-2", BleTxPriority.Background);
    var service2 = Queue("service-2", BleTxPriority.Service);
    var critical1 = Queue("critical-1", BleTxPriority.Critical);
    var critical2 = Queue("critical-2", BleTxPriority.Critical);
    release.TrySetResult();
    await Task.WhenAll(blocker, background1, service1, background2, service2, critical1, critical2);

    AssertSequence(order, "blocker", "critical-1", "critical-2", "service-1", "service-2",
        "background-1", "background-2");
    return;

    Task<BleTxProfile> Queue(string name, BleTxPriority priority) =>
        scheduler.ScheduleAsync(name, priority, _ =>
        {
            order.Add(name);
            return Task.CompletedTask;
        });
}

static async Task BackgroundIsCoalescedAsync()
{
    await using var scheduler = new BleTxScheduler(8, 4);
    var entered = NewSignal();
    var release = NewSignal();
    var blocker = scheduler.ScheduleAsync("blocker", BleTxPriority.Normal, async _ =>
    {
        entered.TrySetResult();
        await release.Task;
    });
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
    var count = 0;
    var first = scheduler.ScheduleAsync("battery-1", BleTxPriority.Background, _ =>
    {
        Interlocked.Increment(ref count);
        return Task.CompletedTask;
    }, deduplicationKey: "poll:battery");
    var duplicate = scheduler.ScheduleAsync("battery-2", BleTxPriority.Background, _ =>
    {
        Interlocked.Increment(ref count);
        return Task.CompletedTask;
    }, deduplicationKey: "poll:battery");
    release.TrySetResult();
    await blocker;
    var profiles = await Task.WhenAll(first, duplicate);
    Assert(count == 1, $"dedupe executed {count} writes");
    Assert(profiles.Count(profile => profile.Outcome == BleTxOutcome.Sent) == 1,
        "original deduplicated write was not sent exactly once");
    Assert(profiles.Count(profile => profile.Outcome == BleTxOutcome.DroppedDuplicate) == 1,
        "duplicate was not reported");
}

static async Task BackgroundQueueIsBoundedAsync()
{
    await using var scheduler = new BleTxScheduler(4, 1);
    var entered = NewSignal();
    var release = NewSignal();
    var blocker = scheduler.ScheduleAsync("blocker", BleTxPriority.Normal, async _ =>
    {
        entered.TrySetResult();
        await release.Task;
    });
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
    var first = scheduler.ScheduleAsync("background-1", BleTxPriority.Background,
        _ => Task.CompletedTask);
    var overflow = await scheduler.ScheduleAsync("background-overflow", BleTxPriority.Background,
        _ => throw new InvalidOperationException("overflow item executed"));
    Assert(overflow.Outcome == BleTxOutcome.DroppedQueueLimit, "background limit did not drop overflow");
    release.TrySetResult();
    await Task.WhenAll(blocker, first);
}

static async Task StaleBackgroundIsDroppedAsync()
{
    await using var scheduler = new BleTxScheduler(8, 4);
    var entered = NewSignal();
    var release = NewSignal();
    var blocker = scheduler.ScheduleAsync("blocker", BleTxPriority.Normal, async _ =>
    {
        entered.TrySetResult();
        await release.Task;
    });
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
    var executed = false;
    var stale = scheduler.ScheduleAsync("stale", BleTxPriority.Background, _ =>
    {
        executed = true;
        return Task.CompletedTask;
    }, maxQueueAge: TimeSpan.FromMilliseconds(20));
    await Task.Delay(60);
    release.TrySetResult();
    await blocker;
    var profile = await stale;
    Assert(profile.Outcome == BleTxOutcome.DroppedStale && !executed,
        "stale background request was transmitted");
}

static async Task QueuedCancellationPreventsTransmitAsync()
{
    await using var scheduler = new BleTxScheduler(8, 4);
    var entered = NewSignal();
    var release = NewSignal();
    var blocker = scheduler.ScheduleAsync("blocker", BleTxPriority.Normal, async _ =>
    {
        entered.TrySetResult();
        await release.Task;
    });
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
    using var cancellation = new CancellationTokenSource();
    var executed = false;
    var cancelled = scheduler.ScheduleAsync("cancelled", BleTxPriority.Background, _ =>
    {
        executed = true;
        return Task.CompletedTask;
    }, cancellationToken: cancellation.Token);
    cancellation.Cancel();
    await AssertCancelledAsync(cancelled);
    release.TrySetResult();
    await blocker;
    Assert(!executed, "cancelled queued request was transmitted");
}

static async Task TransientBusyUsesBoundedBackoffAsync()
{
    await using var scheduler = new BleTxScheduler(8, 4);
    var attempts = 0;
    var profile = await scheduler.ScheduleAsync("retry", BleTxPriority.Service, _ =>
    {
        if (Interlocked.Increment(ref attempts) < 3)
            throw new BleTransientTransportException("ATT queue full");
        return Task.CompletedTask;
    }, maxRetries: 2);
    Assert(profile.Outcome == BleTxOutcome.Sent && profile.Attempts == 3 && attempts == 3,
        "bounded retry/backoff did not complete on third attempt");
    Assert(profile.TxDuration >= TimeSpan.FromMilliseconds(200), "backoff delays were not measured");
}

static TaskCompletionSource NewSignal() =>
    new(TaskCreationOptions.RunContinuationsAsynchronously);

static async Task AssertCancelledAsync(Task task)
{
    try
    {
        await task;
        throw new InvalidOperationException("expected cancellation");
    }
    catch (OperationCanceledException)
    {
        // Expected.
    }
}

static void AssertSequence(IReadOnlyList<string> actual, params string[] expected)
{
    if (actual.SequenceEqual(expected)) return;
    throw new InvalidOperationException(
        $"unexpected TX order: [{string.Join(", ", actual)}], expected [{string.Join(", ", expected)}]");
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
