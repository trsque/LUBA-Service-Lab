namespace LubaLinkInspector.Services;

internal enum BleWorkloadMode
{
    Live,
    Service,
    Archive
}

internal sealed record BlePollingProfile(
    BleWorkloadMode Mode,
    TimeSpan LoopDelay,
    TimeSpan BmsInterval,
    TimeSpan DetailedBmsInterval,
    TimeSpan SnapshotInterval,
    TimeSpan StationTemperatureInterval,
    bool LightweightMotorCycle,
    bool SuppressSlowPdt)
{
    public static BlePollingProfile Create(BleWorkloadMode mode, bool mini, bool highSpeedTelemetry)
    {
        if (highSpeedTelemetry && mode != BleWorkloadMode.Archive)
            return new BlePollingProfile(BleWorkloadMode.Service,
                TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(3),
                TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(3),
                TimeSpan.FromSeconds(5), false, true);

        return mode switch
        {
            BleWorkloadMode.Service => new BlePollingProfile(mode,
                TimeSpan.FromSeconds(mini ? 6 : 5), TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(20), true, true),
            BleWorkloadMode.Archive => new BlePollingProfile(mode,
                TimeSpan.FromSeconds(mini ? 15 : 10), TimeSpan.FromSeconds(15),
                TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(30), true, true),
            _ => new BlePollingProfile(BleWorkloadMode.Live,
                TimeSpan.FromSeconds(mini ? 5 : 3), TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(mini ? 30 : 25), TimeSpan.FromSeconds(mini ? 5 : 3),
                TimeSpan.FromSeconds(20), mini, false)
        };
    }
}

/// <summary>
/// Reference-counted mode scopes let nested service operations and archive transfers restore
/// the previous cadence reliably. ARCHIVE always wins over SERVICE; otherwise LIVE is default.
/// </summary>
internal sealed class BleWorkloadController
{
    private readonly object _sync = new();
    private int _serviceScopes;
    private int _archiveScopes;

    public BleWorkloadMode CurrentMode
    {
        get
        {
            lock (_sync) return CurrentModeUnsafe();
        }
    }

    public IDisposable Enter(BleWorkloadMode mode)
    {
        if (mode == BleWorkloadMode.Live) return EmptyScope.Instance;
        lock (_sync)
        {
            if (mode == BleWorkloadMode.Archive) _archiveScopes++;
            else _serviceScopes++;
        }
        return new Scope(this, mode);
    }

    private void Exit(BleWorkloadMode mode)
    {
        lock (_sync)
        {
            if (mode == BleWorkloadMode.Archive)
                _archiveScopes = Math.Max(0, _archiveScopes - 1);
            else
                _serviceScopes = Math.Max(0, _serviceScopes - 1);
        }
    }

    private BleWorkloadMode CurrentModeUnsafe() => _archiveScopes > 0
        ? BleWorkloadMode.Archive
        : _serviceScopes > 0 ? BleWorkloadMode.Service : BleWorkloadMode.Live;

    private sealed class Scope(BleWorkloadController owner, BleWorkloadMode mode) : IDisposable
    {
        private BleWorkloadController? _owner = owner;

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Exit(mode);
    }

    private sealed class EmptyScope : IDisposable
    {
        public static readonly EmptyScope Instance = new();
        public void Dispose() { }
    }
}
