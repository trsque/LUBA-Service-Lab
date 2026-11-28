using System.Collections.Concurrent;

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
    public bool IsConnected => true;
    public double LiftHeight { get { lock (_gate) return _liftHeight; } }
    public double WheelSpeed { get { lock (_gate) return _wheelSpeed; } }
    public bool CuttersRunning { get { lock (_gate) return _cutters; } }
    public IReadOnlyCollection<string> Commands => _commands.Keys.ToArray();
    public Task ExecuteDiagnosticAsync(string command) => SendAsync("diagnostic:" + command);
    public Task ExecuteAsync(string command) => SendAsync(command);
    public Task SendAsync(string command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parts = command.Split(':', 2);
        lock (_gate)
        {
            switch (parts[0])
            {
                case "lift.set" when parts.Length == 2 && double.TryParse(parts[1], out var height): _liftHeight = Math.Clamp(height, 0, 100); break;
                case "wheel.start" when parts.Length == 2 && double.TryParse(parts[1], out var speed): _wheelSpeed = speed; break;
                case "wheel.stop": _wheelSpeed = 0; break;
                case "cutters.start": _cutters = true; break;
                case "cutters.stop": _cutters = false; break;
            }
        }
        _commands[command] = DateTimeOffset.UtcNow;
        return Task.CompletedTask;
    }
    public bool WasExecuted(string command) => _commands.ContainsKey(command);
    public void ClearHistory() => _commands.Clear();
}
