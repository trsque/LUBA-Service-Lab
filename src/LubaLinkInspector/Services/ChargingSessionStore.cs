using System.Globalization;
using System.Text.Json;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Services;

public sealed class ChargingSessionStore : IAsyncDisposable
{
    private const double ChargingStartCurrentAmps = 0.15;
    private const int ChargingStartSamples = 3;
    private static readonly TimeSpan ChargingStartConfirmation = TimeSpan.FromSeconds(1.5);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Queue<ChargingSample> _preRoll = new();
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };
    private ChargingSessionRecord? _active;
    private string _robotName = "LUBA";
    private string _robotKey = string.Empty;
    private string _productName = "Unknown product";
    private string _hardwareProfile = "UNKNOWN";
    private int _notChargingSamples;
    private DateTimeOffset? _chargingStoppedAt;
    private DateTimeOffset _lastSaveAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastNotificationAt = DateTimeOffset.MinValue;
    private DateTimeOffset? _chargingCandidateStartedAt;
    private int _chargingCandidateSamples;

    public string DirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUBA Link Inspector", "ChargingSessions");

    public event Action<ChargingSessionRecord>? SessionChanged;
    public bool HasActiveSession => _active is not null;
    public bool ObservationEnabled { get; set; } = true;

    public ChargingSessionStore() => Directory.CreateDirectory(DirectoryPath);

    public void SetRobot(string? robotName)
    {
        if (!string.IsNullOrWhiteSpace(robotName)) _robotName = robotName.Trim();
    }

    public void SetRobot(RobotIdentity identity)
    {
        var robotChanged = !string.Equals(_robotKey, identity.StableKey,
            StringComparison.OrdinalIgnoreCase);
        _robotName = identity.RobotName;
        _robotKey = identity.StableKey;
        _productName = identity.ProductName;
        _hardwareProfile = identity.HardwareProfile;
        if (!robotChanged) return;

        // Connecting must not revive an unfinished file as a currently running test.
        // Start a new session only after fresh, stable charging-current telemetry.
        _active = null;
        _notChargingSamples = 0;
        _chargingStoppedAt = null;
        _preRoll.Clear();
        ResetChargingCandidate();
        _lastSaveAt = DateTimeOffset.MinValue;
        _lastNotificationAt = DateTimeOffset.MinValue;
        CloseStaleSessionsForCurrentRobot();
    }

    public IReadOnlyList<ChargingSessionRecord> LoadSessions(string? robotKey = null, string? robotName = null)
    {
        Directory.CreateDirectory(DirectoryPath);
        var sessions = new List<ChargingSessionRecord>();
        foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var session = JsonSerializer.Deserialize<ChargingSessionRecord>(File.ReadAllText(path));
                if (session is not null && session.Samples.Count > 0)
                {
                    sessions.Add(session);
                }
            }
            catch
            {
                // One damaged service log must not block the remaining charging history.
            }
        }
        return sessions.Where(session =>
                string.IsNullOrWhiteSpace(robotKey) && string.IsNullOrWhiteSpace(robotName) ||
                !string.IsNullOrWhiteSpace(robotKey) &&
                string.Equals(session.RobotKey, robotKey, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(session.RobotKey) && !string.IsNullOrWhiteSpace(robotName) &&
                string.Equals(session.RobotName, robotName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(session => session.StartedAt).ToArray();
    }

    public async Task ObserveAsync(BmsSnapshot snapshot, DateTimeOffset time, int? robotSystemStatus,
        double? stationTemperature = null)
    {
        if (!ObservationEnabled)
        {
            ResetChargingCandidate();
            return;
        }
        if (!TryNumber(snapshot, "voltage", out var voltage) ||
            !TryNumber(snapshot, "current", out var current) ||
            !TryNumber(snapshot, "level", out var soc)) return;

        var rawCurrent = current;
        // Some firmware families expose charging with the opposite BMS sign. Normalize it only
        // when the BMS itself confirms a charge state; dock/system status alone is not proof,
        // because a parked robot may remain on the station while actually discharging.
        var bmsConfirmsCharge = TryNumber(snapshot, "charge_state", out var chargeState) && chargeState > 0;
        if (bmsConfirmsCharge && current < -0.10) current = Math.Abs(current);
        var phase = current > 0.10 ? "Зарядка" : current > 0.03 ? "Поддержание" :
            current < -0.10 ? "Разряд" : robotSystemStatus == 6 ? "На станции, ток отсутствует" : "Покой";
        double? batteryTemperature = TryBatteryTemperature(snapshot);
        double? bqTemperature = TryTemperature(snapshot, "bq_temperature");
        double? mosTemperature = TryTemperature(snapshot, "mos_temperature");
        int? cycleCount = TryNumber(snapshot, "cycle_times", out var cycles)
            ? (int)Math.Round(cycles) : null;
        var (stateOfHealth, stateOfHealthSource) = ResolveStateOfHealth(snapshot, cycleCount);
        var sample = new ChargingSample(time, voltage, current, soc, phase,
            batteryTemperature, stationTemperature, rawCurrent, bqTemperature, mosTemperature,
            stateOfHealth, cycleCount, stateOfHealthSource);

        await _gate.WaitAsync();
        try
        {
            _preRoll.Enqueue(sample);
            while (_preRoll.Count > 3) _preRoll.Dequeue();

            if (_active is null)
            {
                // Reject one-packet spikes: a charge must be confirmed by several consecutive
                // samples and by elapsed time, not by a stale dock status alone.
                if (current < ChargingStartCurrentAmps)
                {
                    ResetChargingCandidate();
                    return;
                }
                _chargingCandidateStartedAt ??= time;
                _chargingCandidateSamples++;
                if (_chargingCandidateSamples < ChargingStartSamples ||
                    time - _chargingCandidateStartedAt.Value < ChargingStartConfirmation)
                    return;
                _active = new ChargingSessionRecord
                {
                    RobotName = _robotName,
                    RobotKey = _robotKey,
                    ProductName = _productName,
                    HardwareProfile = _hardwareProfile,
                    StartedAt = _chargingCandidateStartedAt.Value,
                    EndReason = "Идёт зарядка",
                    Samples = _preRoll.ToList()
                };
                _notChargingSamples = 0;
                _chargingStoppedAt = null;
                ResetChargingCandidate();
                await SaveCoreAsync(_active);
                _lastSaveAt = time;
                _lastNotificationAt = time;
                SessionChanged?.Invoke(_active);
                return;
            }

            if (_active.Samples.Count == 0 || _active.Samples[^1].Time != sample.Time)
                _active.Samples.Add(sample);

            var interruptionStateChanged = false;
            if (current <= 0.05)
            {
                if (_notChargingSamples == 0)
                {
                    _chargingStoppedAt = time;
                    interruptionStateChanged = true;
                }
                _notChargingSamples++;
                _active.EndReason = robotSystemStatus == 6
                    ? "Зарядка прервана · робот остаётся на станции · ожидание возобновления или ручного завершения"
                    : "Зарядка прервана · ожидание возобновления или ручного завершения";
            }
            else
            {
                interruptionStateChanged = _notChargingSamples > 0;
                _notChargingSamples = 0;
                _chargingStoppedAt = null;
                _active.EndReason = "Идёт зарядка";
            }

            // Rewriting a multi-hour JSON record for every high-frequency BMS packet can
            // eventually block the receive pipeline. Persist periodically and on every
            // interruption transition; live charts continue to receive every sample.
            if (interruptionStateChanged || time - _lastSaveAt >= TimeSpan.FromSeconds(5))
            {
                await SaveCoreAsync(_active);
                _lastSaveAt = time;
            }
            if (interruptionStateChanged || time - _lastNotificationAt >= TimeSpan.FromSeconds(1))
            {
                SessionChanged?.Invoke(_active);
                _lastNotificationAt = time;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static (double? Value, string? Source) ResolveStateOfHealth(BmsSnapshot snapshot, int? cycles)
    {
        if (TryNumber(snapshot, "soh", out var direct) && direct is >= 0 and <= 100) return (direct, "bms");
        if (TryNumber(snapshot, "full_charge_capacity", out var capacity) &&
            TryNumber(snapshot, "design_cap", out var design) && design > 0)
            return (Math.Clamp(capacity / design * 100, 0, 100), "capacity_ratio");
        if (cycles is null) return (null, null);
        var estimate = cycles <= 700 ? 100 - cycles.Value * 20d / 700d :
            cycles <= 1200 ? 80 - (cycles.Value - 700) * 60d / 500d : 10;
        return (Math.Round(Math.Clamp(estimate, 0, 100), 1), "cycle_estimate");
    }

    public async Task CompleteActiveAsync(string reason)
    {
        await _gate.WaitAsync();
        try
        {
            if (_active is null) return;
            _active.EndedAt = _active.Samples.LastOrDefault()?.Time ?? DateTimeOffset.Now;
            _active.EndReason = reason;
            await SaveCoreAsync(_active);
            SessionChanged?.Invoke(_active);
            _active = null;
            _notChargingSamples = 0;
            _chargingStoppedAt = null;
            _preRoll.Clear();
            ResetChargingCandidate();
            _lastSaveAt = DateTimeOffset.MinValue;
            _lastNotificationAt = DateTimeOffset.MinValue;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return false;
        await _gate.WaitAsync();
        try
        {
            if (string.Equals(_active?.Id, sessionId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Активный сеанс зарядки сначала необходимо завершить.");
            var path = Directory.EnumerateFiles(DirectoryPath, "*.json", SearchOption.TopDirectoryOnly)
                .FirstOrDefault(candidate => Path.GetFileNameWithoutExtension(candidate)
                    .EndsWith("_" + sessionId, StringComparison.OrdinalIgnoreCase));
            if (path is null) return false;
            File.Delete(path);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveCoreAsync(ChargingSessionRecord session)
    {
        Directory.CreateDirectory(DirectoryPath);
        var safeRobot = string.Concat(session.RobotName.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        var fileName = $"{session.StartedAt:yyyyMMdd_HHmmss}_{safeRobot}_{session.Id}.json";
        var path = Path.Combine(DirectoryPath, fileName);
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(session, _jsonOptions));
        File.Move(temporary, path, true);
    }

    private static bool TryNumber(BmsSnapshot snapshot, string key, out double value) =>
        double.TryParse(snapshot.Value(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static double? TryBatteryTemperature(BmsSnapshot snapshot)
    {
        foreach (var key in new[]
                 {
                     "temperature", "bat_temperature", "battery_temperature", "battery_temp",
                     "bms_temperature", "bq_temperature", "mos_temperature"
                 })
            if (TryNumber(snapshot, key, out var value) && value is > -40 and < 150)
                return value;
        return null;
    }

    private static double? TryTemperature(BmsSnapshot snapshot, string key)
    {
        if (!TryNumber(snapshot, key, out var value)) return null;
        if (Math.Abs(value) > 150 && Math.Abs(value) <= 1500) value /= 10d;
        return value is > -40 and < 150 ? value : null;
    }

    private void ResetChargingCandidate()
    {
        _chargingCandidateStartedAt = null;
        _chargingCandidateSamples = 0;
    }

    private void CloseStaleSessionsForCurrentRobot()
    {
        foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json", SearchOption.TopDirectoryOnly)
                     .OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try
            {
                var session = JsonSerializer.Deserialize<ChargingSessionRecord>(File.ReadAllText(path));
                if (session is null || session.EndedAt is not null) continue;
                var sameRobot = !string.IsNullOrWhiteSpace(_robotKey) &&
                                string.Equals(session.RobotKey, _robotKey, StringComparison.OrdinalIgnoreCase) ||
                                string.IsNullOrWhiteSpace(session.RobotKey) &&
                                string.Equals(session.RobotName, _robotName, StringComparison.OrdinalIgnoreCase);
                if (!sameRobot) continue;
                session.EndedAt = session.Samples.LastOrDefault()?.Time ?? DateTimeOffset.Now;
                session.EndReason = "Предыдущая запись закрыта при новом подключении; зарядный ток подтверждается заново";
                var temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(session, _jsonOptions));
                File.Move(temporary, path, true);
            }
            catch
            {
                // Ignore a damaged individual service record.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_active is not null) await SaveCoreAsync(_active);
        _gate.Dispose();
    }
}
