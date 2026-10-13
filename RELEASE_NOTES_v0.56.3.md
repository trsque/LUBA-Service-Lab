# LUBA Service Lab v0.56.3-test — avoid unnecessary identity re-initialization during WPF telemetry

## Source of the current stutter

The real LUBA 2 capture from **2026-10-13 12:34–12:36** identifies app **v0.56.2**, and includes repeated `UI PERFORMANCE · slow telemetry flush` markers with **1110–1158ms** on the UI dispatcher.

The existing logs rate-limit these warnings to roughly one per 15 seconds. This is **not evidence that the stall occurs only once in 15 seconds**: the recording may omit repeated expensive passes between warnings.

### Code issue

`RobotWorkspaceControl.ApplySnapshot` was calling `_robot.ConfigureProductModel(...)` and then **`ApplyRobotIdentity(...)` on every firmware-status snapshot containing `HardwareProfile`**. That heavy identity path calls `NodesWindow.SetRobotIdentity`, which reloads saved charging/discharge history, rescans model test catalogs, reinitializes charts/gauges and refreshes various WPF element bindings, even though the robot and hardware hadn't changed. This was synchronous UI dispatcher work and could freeze scrolling.

## Fix

- Normalize the incoming firmware hardware component name with `RobotProfileCatalog.Resolve`, so `LB2PMcuH5` and `LB2P` are treated as the same verified LUBA 2 family. **Only reconfigure the device/profile when the resolved hardware code actually changes**.
- An additional idempotence guard in `NodesWindow.SetRobotIdentity` avoids expensive reloads for the unchanged robot name, product name and hardware family if another caller invokes it again.
- Instrument per-stream WPF application costs for robot snapshot, BMS, station temperature and node telemetry, and include any slow stream list in the existing rate-limited UI PERFORMANCE marker. This can isolate remaining heavy paths after testing.
- Preserve the model display/source precedence and user-selected lift height. No manufacturer protocol changes, no changes to active motor commands, battery diagnostics, stop semantics, log-archive contents or input packet capture.

## Hardware validation and known status

- The 12:34–12:36 v0.56.2 capture shows **`ГОТОВ`** for firmware work state 11, not the previous `RAW 11` UI issue. It shows **three responses, 20 decoded history entries each**, demonstrating that v0.56.2 can now receive at least some persistent history; it does not independently guarantee that every possible historical event was retrieved.
- The robot model family `LUBA 2` is recognized by verified `LB2P` components; exact AWD model 3000/5000/10000 remains unverified without service-source data. Hardware factory ID `HM44102` should not be shown as the retail product name.
- Check actual scroll responsiveness for a few minutes in v0.56.3 under idle/motor telemetry. Look for `UI PERFORMANCE` slow segments. Windows compilation/static tests **do not prove** the UI is smooth on the user's specific GPU/machine.
- Active short wheel/cutter pulse tests remain disabled without verified independent on-controller safety timeouts; the read-only quick motor status test stays available.
