using System.Collections.Concurrent;
using LubaLinkInspector.Services;

namespace LubaLinkInspector;

/// <summary>In-memory robot transport for DEMO; it never opens BLE or hardware.</summary>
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
