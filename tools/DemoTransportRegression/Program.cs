using LubaLinkInspector;

var transport = new DemoRobotTransport();
Assert(transport.IsConnected, "DEMO must report connected");
var commands = new[] { "sync", "snapshot", "diagnostic:Battery", "lift.set:55", "wheel.start:1.5", "wheel.stop", "cutters.start", "cutters.stop", "automap.start", "automap.stop", "logs.download", "logs.analyze", "discharge.start:0.5", "discharge.speed:0.7", "discharge.stop", "charging.delete:x", "charging.complete", "scenario.start:LiftCycle", "scenario.stop", "guided:Communication", "stress.start", "stress.stop", "lift.stop" };
foreach (var command in commands) await transport.SendAsync(command);
Assert(transport.WasExecuted("sync") && transport.WasExecuted("stress.stop"), "all command families must be recorded");
Assert(transport.LiftHeight == 55, "lift state must be shared");
Assert(transport.WheelSpeed == 0, "wheel stop must update shared state");
Assert(!transport.CuttersRunning, "cutter stop must update shared state");
Console.WriteLine($"DEMO transport regression: PASS ({commands.Length} commands; no BLE/network dependencies)");

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
