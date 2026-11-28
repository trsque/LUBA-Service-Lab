using LubaLinkInspector;

var transport = new DemoRobotTransport();
Assert(transport.IsConnected, "DEMO must report connected");
var commands = new[] { "sync", "snapshot", "diagnostic:Battery", "diagnostic:WheelMotors", "diagnostic:CuttingMotors", "diagnostic:LiftMechanism", "lift.set:55", "lift.cycle:2:5", "lift.stop", "wheel.start:1.5", "wheel.command:1.2", "wheel.stop", "cutters.start", "cutters.stop", "error-history", "lidar.model", "lidar.health", "lidar.uart", "polling.on", "polling.off", "logs.download", "logs.analyze", "logs.forensic", "logs.ai", "logs.export", "discharge.start:0.5", "discharge.speed:0.7", "discharge.stop", "charging.delete:x", "charging.complete", "scenario.start:LiftCycle", "scenario.stop", "guided:Communication", "firmware-pdt:pdtinfo:4", "mamosuite:rain_auto", "mamosuite.endpoint:repair-tools/report", "connect-checking", "quick-motor-links", "bms-discovery:1:5", "task-end:Automatic", "cloud-error-history:LUBA DEMO", "automap.start:OutdoorRtk", "automap.stop", "automap.reset:1", "stress.start", "stress.stop" };
foreach (var command in commands) await transport.SendAsync(command);
Assert(transport.WasExecuted("sync") && transport.WasExecuted("stress.stop"), "all command families must be recorded");
Assert(transport.LiftHeight == 55, "lift state must be shared");
Assert(transport.WheelSpeed == 0, "wheel stop must update shared state");
Assert(!transport.CuttersRunning, "cutter stop must update shared state");
await transport.SendAsync("battery.set:81");
await transport.SendAsync("polling.on");
await transport.SendAsync("scenario.start:LiftCycle");
Assert(transport.BatterySoc == 81 && transport.AutoPolling && transport.ActiveScenario == "LiftCycle",
    "battery, polling and scenario state must share the same transport");
await transport.SendAsync("fault.inject:wheel-overcurrent");
Assert(transport.Faults.Contains("wheel-overcurrent"), "fault injection must change virtual state");
await transport.SendAsync("fault.inject:WheelOvercurrent");
await transport.SendAsync("wheel.start:1.5");
Assert(transport.WheelSpeed == 0, "wheel overcurrent must block virtual wheel motion");
await transport.SendAsync("fault.inject:CutterStall");
await transport.SendAsync("cutters.start");
Assert(!transport.CuttersRunning, "cutter stall must block virtual cutter motion");
await transport.SendAsync("fault.inject:LiftStuck");
await transport.SendAsync("lift.set:80");
Assert(transport.LiftHeight == 55, "lift stuck must hold the virtual position");
await transport.SendAsync("fault.clear:wheel-overcurrent");
await transport.SendAsync("fault.clear:WheelOvercurrent");
await transport.SendAsync("fault.clear:CutterStall");
await transport.SendAsync("fault.clear:LiftStuck");
Assert(transport.Faults.Count == 0, "fault clear must restore virtual state");
Console.WriteLine($"DEMO transport regression: PASS ({commands.Length} commands; no BLE/network dependencies)");

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
