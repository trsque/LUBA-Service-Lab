namespace LubaLinkInspector.Services;

using LubaLinkInspector;

/// <summary>Command transport facade for the live BLE client.</summary>
public sealed class BleRobotTransportAdapter : IRobotTransport
{
    private readonly BleRobotClient _client;
    public BleRobotTransportAdapter(BleRobotClient client) => _client = client;
    public bool IsConnected => _client.IsConnected;
    public async Task<RobotTransportResponse> ExecuteAsync(RobotTransportCommand command, CancellationToken cancellationToken = default)
    {
        await SendAsync(command.Name, cancellationToken);
        return new RobotTransportResponse(true, "BLE_RX", new Dictionary<string, string> { ["command"] = command.Name });
    }
    public Task SendAsync(string command, CancellationToken cancellationToken = default) => command switch
    {
        "sync" => _client.SendSyncAsync(),
        "snapshot" => _client.RequestSystemSnapshotAsync(),
        "wheel.stop" => _client.StopWheelMotorsImmediatelyAsync(),
        "cutters.stop" => _client.StopCuttingMotorsImmediatelyAsync(),
        _ => throw new InvalidOperationException($"Unsupported transport command: {command}")
    };
}
