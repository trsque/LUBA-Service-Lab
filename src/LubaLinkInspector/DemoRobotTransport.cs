using System.Collections.Concurrent;

namespace LubaLinkInspector;

/// <summary>In-memory robot transport for DEMO; it never opens BLE or hardware.</summary>
public sealed class DemoRobotTransport
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastCommands = new(StringComparer.Ordinal);
    public bool IsConnected => true;
    public Task ExecuteDiagnosticAsync(string command) => ExecuteAsync("diagnostic:" + command);
    public Task ExecuteAsync(string command)
    {
        _lastCommands[command] = DateTimeOffset.UtcNow;
        return Task.Delay(120);
    }
    public bool WasExecuted(string command) => _lastCommands.ContainsKey(command);
}
