using System.Collections.Concurrent;
using System.Globalization;

namespace LubaLinkInspector;

/// <summary>Small transport contract shared by a physical and an in-memory robot.</summary>
public interface IRobotTransport
{
    bool IsConnected { get; }
    Task SendAsync(string command, CancellationToken cancellationToken = default);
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
    public event EventHandler? StateChanged;
    public bool IsConnected => true;
    public double LiftHeight { get { lock (_gate) return _liftHeight; } }
    public double WheelSpeed { get { lock (_gate) return _wheelSpeed; } }
    public bool CuttersRunning { get { lock (_gate) return _cutters; } }
    public double BatterySoc { get { lock (_gate) return _batterySoc; } }
    public bool AutoPolling { get { lock (_gate) return _autoPolling; } }
    public string? ActiveScenario { get { lock (_gate) return _activeScenario; } }
    public string LastCommand { get { lock (_gate) return _lastCommand; } }
    public IReadOnlyCollection<string> Commands => _commands.Keys.ToArray();
    public Task ExecuteDiagnosticAsync(string command) => SendAsync("diagnostic:" + command);
    public Task ExecuteAsync(string command) => SendAsync(command);
    public Task SendAsync(string command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parts = command.Split(':', 2);
        lock (_gate)
        {
            _lastCommand = command;
            switch (parts[0])
            {
                case "lift.set" when parts.Length == 2 && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var height): _liftHeight = Math.Clamp(height, 0, 100); break;
                case "wheel.start" when parts.Length == 2 && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var speed): _wheelSpeed = speed; break;
                case "wheel.stop": _wheelSpeed = 0; break;
                case "cutters.start": _cutters = true; break;
                case "cutters.stop": _cutters = false; break;
                case "battery.set" when parts.Length == 2 && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var soc): _batterySoc = Math.Clamp(soc, 0, 100); break;
                case "battery.tick" when parts.Length == 2 && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var delta): _batterySoc = Math.Clamp(_batterySoc + delta, 0, 100); break;
                case "polling.on": _autoPolling = true; break;
                case "polling.off": _autoPolling = false; break;
                case "scenario.start" when parts.Length == 2: _activeScenario = parts[1]; break;
                case "scenario.stop": _activeScenario = null; break;
            }
        }
        _commands[command] = DateTimeOffset.UtcNow;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }
    public bool WasExecuted(string command) => _commands.ContainsKey(command);
    public void ClearHistory() => _commands.Clear();
}
