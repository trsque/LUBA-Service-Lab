using System.Collections.Concurrent;

namespace LubaLinkInspector;

/// <summary>
/// In-memory robot transport used by DEMO. It never opens BLE, sockets, or hardware.
/// Commands complete with deterministic virtual responses so the normal UI flow can run.
/// </summary>
public sealed class DemoRobotTransport
{
    private readonly ConcurrentDictionary<SafeDiagnosticCommand, DateTimeOffset> _lastCommands = new();

    public bool IsConnected => true;

    public Task ExecuteDiagnosticAsync(SafeDiagnosticCommand command)
    {
        _lastCommands[command] = DateTimeOffset.UtcNow;
        return Task.Delay(180);
    }

    public bool WasExecuted(SafeDiagnosticCommand command) => _lastCommands.ContainsKey(command);
}
