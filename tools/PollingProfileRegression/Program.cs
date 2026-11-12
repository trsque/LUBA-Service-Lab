using LubaLinkInspector.Services;

static void Check(bool valid, string description)
{
    if (!valid) throw new Exception("Charging fast poll regression: " + description);
}

var luba2 = BlePollingProfile.CreateCharging(false);
var mini = BlePollingProfile.CreateCharging(true);
var normal = BlePollingProfile.Create(BleWorkloadMode.Live, false, false);
var service = BlePollingProfile.Create(BleWorkloadMode.Service, false, false);
var highSpeed = BlePollingProfile.Create(BleWorkloadMode.Service, false, true);

Check(luba2.Mode == BleWorkloadMode.Live, "charging must not change BLE session mode");
Check(luba2.BmsInterval <= TimeSpan.FromSeconds(1), "LUBA charging regular BMS must poll <= 1 second");
Check(mini.BmsInterval <= TimeSpan.FromMilliseconds(1200), "Mini gets load-aware fast BMS");
Check(luba2.DetailedBmsInterval >= TimeSpan.FromSeconds(5),
    "slow PDT53 shall not flood bridge");
Check(mini.DetailedBmsInterval >= TimeSpan.FromSeconds(8),
    "Mini slow PDT53 must remain independently throttled");
Check(luba2.SnapshotInterval >= TimeSpan.FromSeconds(2), "system request throttled");
Check(luba2.StationTemperatureInterval >= TimeSpan.FromSeconds(10),
    "station thermometer can't use motor rate");
Check(luba2.LoopDelay >= TimeSpan.FromMilliseconds(150),
    "tight unbounded BLE spin forbidden");
Check(normal.LoopDelay <= TimeSpan.FromMilliseconds(350) &&
      highSpeed.LoopDelay <= TimeSpan.FromMilliseconds(250),
    "live and active-motor automatic polling should use the faster bounded cadence");
Check(service.BmsInterval >= luba2.BmsInterval,
    "fast charging must be faster than old service cadence");
Check(normal.BmsInterval >= luba2.BmsInterval,
    "fast charging must be faster than old normal cadence");
Check(highSpeed.BmsInterval >= luba2.BmsInterval,
    "charging read-only must not bypass actuator-priority profile in app");
Check(luba2.SuppressSlowPdt, "factory PDT probes must not be auto-chained");
Check(luba2.LightweightMotorCycle, "no triple-motor command burst in charging mode");
Console.WriteLine("PASS: charging <=1s lightweight BMS, independent slow PDT, bounded BLE loop, Mini compatibility");
