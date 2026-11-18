# MamoSuite 2.13.1.0: simulated mowing session (static APK audit)

Source: `MamoSuite_2.13.1.0.apk` supplied by the user on 2026-11-12. The APK is a Flutter release build. This is static evidence, not a robot trace.

## Confirmed in APK

`assets/flutter_assets/component_module/debug_tools/assets/json_files/device_test_tools.json` (duplicated under `packages/debug_tools`) defines a **Simulator** tab with:

| option | Chinese label | Meaning | UI type |
| --- | --- | --- | --- |
| 0 | 室内模拟器 | indoor simulator | switch |
| 1 | 仿真倍速 | simulation speed multiplier | selection: 500, 1000, 1500 |
| 2 | 仿真时是否开刀 | run blades during simulation | switch |
| -1 | 进入室内无星跑机模式 | enter indoor no-satellite treadmill mode | action |
| -2 | 进入室内视觉无星跑机模式 | enter indoor vision no-satellite treadmill mode | action |

The same file has a separate `otherTools` entry, option 103, 室内跑机 (indoor treadmill). These option numbers are UI configuration values; **they are not proven BLE opcodes**.

The ARM64 Flutter AOT library `lib/arm64-v8a/libapp.so` contains the following relevant symbols and text: `IndoorRunDropMowPage`, `IndoorRunVisionNoStarPage`, `IndoorRunRoute`, `indoorRunDropMow`, `indoorRunVisionNoStar`, `Auto Map Run(DropMow)0`, `Auto Map Run(Vision NoStar)`, `_DropMowTestPhase`, `_DropMowEndPhase`, `Auto Map Run Test Report`, `NAV_SIMULATION_CMD`, `SYS_SIMULATION_CMD`, `simulationCmd`, `SimulationCmdData`, `NAV_TODEV_MOW_TASK`, `NAV_TODEV_TASKCTRL`, `NAV_TOAPP_TASK_INFO`, and `NAV_PLAN_TASK_EXECUTE`. The library also contains checks/messages for at least a 2×2 m open area and placing the mower on its charging station, residual device status reset before an Auto Map Run test, and an unexpected stop / stop button / task timeout.

## Interpretation and limits

The APK exposes at least two related service paths: simulation controls in Debug Tools, and an indoor Auto Map Run workflow with DropMow and Vision NoStar variants. The strings show task lifecycle and report components, but do **not** establish their exact call order, BLE payload fields, result criteria, timing, or the mapping between UI options and `NAV_SIMULATION_CMD` / `SYS_SIMULATION_CMD`. Flutter AOT code is compiled; the JSON is menu configuration, not the implementation.

The blade switch is separate from the simulator switch. Do not assume it is enabled by default or that simulation is purely virtual. The APK explicitly warns that wheels or blades may rotate during tests.

## Evidence needed for an exact implementation

Capture one complete MamoSuite session for each path (indoor simulator / DropMow / Vision NoStar), including connection, switch configuration, start, task telemetry, normal stop, emergency stop, and report. Correlate raw BLE TX/RX with timestamps and robot model/firmware. Only then can command payloads, acknowledgments, transitions, and safety behavior be specified reliably for LUBA Service Lab.
