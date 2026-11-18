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
    /// <summary>
    /// Charging-only read-only acquisition: lightweight 130/46 first, independently
    /// throttled detailed PDT53. One serialized BLE loop prevents overlapping TX.
    /// The UI stopwatch uses its own clock and does not fabricate BMS RX samples.
    /// </summary>
    public static BlePollingProfile CreateCharging(bool mini) => new(
        BleWorkloadMode.Live,
        TimeSpan.FromMilliseconds(mini ? 250 : 150),
        TimeSpan.FromMilliseconds(mini ? 800 : 600),
        TimeSpan.FromSeconds(mini ? 8 : 6),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(12),
        true, true);

    public static BlePollingProfile Create(BleWorkloadMode mode, bool mini, bool highSpeedTelemetry)
    {
        if (highSpeedTelemetry && mode != BleWorkloadMode.Archive)
            return new BlePollingProfile(BleWorkloadMode.Service,
                TimeSpan.FromMilliseconds(mini ? 250 : 150), TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(8), false, true);

        return mode switch
        {
            BleWorkloadMode.Service => new BlePollingProfile(mode,
                TimeSpan.FromMilliseconds(mini ? 300 : 200), TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(mini ? 12 : 10), TimeSpan.FromSeconds(3),
                TimeSpan.FromSeconds(12), mini, true),
            BleWorkloadMode.Archive => new BlePollingProfile(mode,
                TimeSpan.FromSeconds(mini ? 2 : 1), TimeSpan.FromSeconds(mini ? 4 : 3),
                TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(6),
                TimeSpan.FromSeconds(20), true, true),
            // Fast bounded live acquisition. Mini uses one motor node per pass;
            // detailed BMS and factory checks are never repeated at motor rate.
            _ => new BlePollingProfile(BleWorkloadMode.Live,
                TimeSpan.FromMilliseconds(mini ? 300 : 180), TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(mini ? 12 : 10), TimeSpan.FromSeconds(3),
                TimeSpan.FromSeconds(15), mini, true)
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
