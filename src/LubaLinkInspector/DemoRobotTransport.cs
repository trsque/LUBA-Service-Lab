using System.Collections.Concurrent;
using System.Globalization;

namespace LubaLinkInspector;

/// <summary>Small transport contract shared by a physical and an in-memory robot.</summary>
public interface IRobotTransport
{
    bool IsConnected { get; }
    Task<RobotTransportResponse> ExecuteAsync(RobotTransportCommand command, CancellationToken cancellationToken = default);
    async Task SendAsync(string command, CancellationToken cancellationToken = default) =>
        await ExecuteAsync(new RobotTransportCommand(command), cancellationToken);
}

public sealed record RobotTransportCommand(string Name, IReadOnlyDictionary<string, string>? Arguments = null);
public sealed record RobotTransportResponse(bool Succeeded, string Status, IReadOnlyDictionary<string, string> Values);

public enum DemoFaultScenario
{
    BatteryLow,
    WheelOvercurrent,
    CutterStall,
    LiftStuck,
    LidarDegraded,
    BleTimeout,
    NetworkUnavailable
}

/// <summary>Deterministic virtual robot; it has no BLE, socket, HTTP, process or device dependencies.</summary>
public sealed class DemoRobotTransport : IRobotTransport
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _commands = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private double _liftHeight = 25;
    private double _wheelSpeed;
    private bool _cutters;
    private double _batterySoc = 72;
    private bool _autoPolling;
    private string? _activeScenario;
    private string _lastCommand = "—";
    private readonly HashSet<string> _faults = new(StringComparer.OrdinalIgnoreCase);
    public event EventHandler? StateChanged;
    public bool IsConnected => true;
    public double LiftHeight { get { lock (_gate) return _liftHeight; } }
    public double WheelSpeed { get { lock (_gate) return _wheelSpeed; } }
    public bool CuttersRunning { get { lock (_gate) return _cutters; } }
    public double BatterySoc { get { lock (_gate) return _batterySoc; } }
    public bool AutoPolling { get { lock (_gate) return _autoPolling; } }
    public string? ActiveScenario { get { lock (_gate) return _activeScenario; } }
    public string LastCommand { get { lock (_gate) return _lastCommand; } }
    public IReadOnlyCollection<string> Faults { get { lock (_gate) return _faults.ToArray(); } }
    public bool LidarHealthy => !HasFault(DemoFaultScenario.LidarDegraded);
    public bool ConnectivityHealthy => !HasFault(DemoFaultScenario.BleTimeout);
    public double EffectiveBatterySoc => HasFault(DemoFaultScenario.BatteryLow) ? Math.Min(BatterySoc, 12) : BatterySoc;

    public Task SetFaultScenarioAsync(DemoFaultScenario? scenario, CancellationToken cancellationToken = default)
    {
        return SendAsync(scenario is null ? "fault.clear-all" : "fault.inject:" + scenario, cancellationToken);
    }

    private bool HasFault(DemoFaultScenario scenario)
    {
        lock (_gate) return _faults.Contains(scenario.ToString());
    }
    public IReadOnlyCollection<string> Commands => _commands.Keys.ToArray();
    public Task ExecuteDiagnosticAsync(string command) => SendAsync("diagnostic:" + command);
    public Task ExecuteAsync(string command) => SendAsync(command);
    public async Task<RobotTransportResponse> ExecuteAsync(RobotTransportCommand command, CancellationToken cancellationToken = default)
    {
        await SendCoreAsync(command.Name, cancellationToken);
        return new RobotTransportResponse(true, "DEMO_RX", new Dictionary<string, string>
        {
            ["command"] = command.Name,
            ["battery_soc"] = EffectiveBatterySoc.ToString("0.0", CultureInfo.InvariantCulture),
            ["lift_mm"] = LiftHeight.ToString("0.0", CultureInfo.InvariantCulture),
            ["wheel_speed"] = WheelSpeed.ToString("0.0", CultureInfo.InvariantCulture),
            ["cutters"] = CuttersRunning ? "running" : "stopped",
            ["lidar"] = LidarHealthy ? "healthy" : "degraded"
        });
    }
    public Task SendAsync(string command, CancellationToken cancellationToken = default)
        => SendCoreAsync(command, cancellationToken);

    private Task SendCoreAsync(string command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parts = command.Split(':', 2);
        lock (_gate)
        {
            _lastCommand = command;
            switch (parts[0])
            {
                case "lift.set" when parts.Length == 2 && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var height):
                    if (!_faults.Contains(nameof(DemoFaultScenario.LiftStuck))) _liftHeight = Math.Clamp(height, 0, 100);
                    break;
                case "wheel.start" when parts.Length == 2 && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var speed):
                    _wheelSpeed = _faults.Contains(nameof(DemoFaultScenario.WheelOvercurrent)) ? 0 : speed;
                    break;
                case "wheel.stop": _wheelSpeed = 0; break;
                case "cutters.start": _cutters = !_faults.Contains(nameof(DemoFaultScenario.CutterStall)); break;
                case "cutters.stop": _cutters = false; break;
                case "battery.set" when parts.Length == 2 && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var soc): _batterySoc = Math.Clamp(soc, 0, 100); break;
                case "battery.tick" when parts.Length == 2 && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var delta): _batterySoc = Math.Clamp(_batterySoc + delta, 0, 100); break;
                case "polling.on": _autoPolling = true; break;
                case "polling.off": _autoPolling = false; break;
                case "scenario.start" when parts.Length == 2: _activeScenario = parts[1]; break;
                case "scenario.stop": _activeScenario = null; break;
                case "fault.inject" when parts.Length == 2: _faults.Add(parts[1]); break;
                case "fault.clear" when parts.Length == 2: _faults.Remove(parts[1]); break;
                case "fault.clear-all": _faults.Clear(); break;
            }
        }
        _commands[command] = DateTimeOffset.UtcNow;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }
    public bool WasExecuted(string command) => _commands.ContainsKey(command);
    public void ClearHistory() => _commands.Clear();
}
