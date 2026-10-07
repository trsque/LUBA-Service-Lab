# LUBA Service Lab v0.47.0

## MamoSuite Connect Checking

- Replaced the visible legacy **Connection Status** card matrix with a MamoSuite-style **Connect Checking** table.
- Hardware status and live/functional evidence are now deliberately separate:
  - **HARDWARE** = direct MamoSuite/PDT connectivity result (`SCP_*`).
  - **LIVE / FUNCTION** = Service Lab telemetry, network state, or active functional-test evidence.
- Network OFFLINE no longer means that the Wi-Fi/4G hardware module failed.
- A successful direct Connectivity response marks unreported nodes as **N/A**, never as FAIL.

## Read-only Connectivity discovery

- Added read-only discovery for MamoSuite `PDT_MOD_CONNECTIVITY`.
- MamoSuite places Connectivity after Battery=53 and before RTK_AGC=60; type 54 is the primary candidate but is not treated as proven until a real robot returns `SCP_*`.
- Service Lab safely probes PDT_INFO types **54–59** and accepts only a response containing `SCP_*` fields.
- Per-item PDT_INFO `data_state` is preserved losslessly. Unknown state semantics are displayed as **RAW STATE**, not guessed as PASS/FAIL.
- The check runs once automatically after PDT initialization and can also be started manually.

## MamoSuite hardware rows

The table includes direct rows for modules (4G/Wi-Fi/Camera/LiDAR/GNSS/LoRa/IMU), BMS/PMU/charging-chip links, MCU/sensors, IR/rain/ultrasonic/wheel sensors, wheel/cutter/lift/collection/unloader motor connectivity, and MCU log/data checks.

## Safety

Connect Checking is read-only. No 4G power-toggle or actuator command is used by this test.
