# LUBA Service Lab v0.56.4-test — firmware module visibility for HM442 / LUBA 3

## Source of reference
User-provided original firmware ZIP **Luba-VA_2_3_31_69.zip**, `firmwares.json`. The package declares `device_version=2.3.31.69`, `HM442`, Linux middleware and multiple OEM module variants. **This release does not flash any firmware or assume all alternative hardware is physically installed.**

## Changes
- **Electronics → "ПРОШИВКИ МОДУЛЕЙ · LUBA 3 / HM442"**: an expandable module/version table. Live module names and installed versions come exclusively from `report_info_data.firmware` of the connected robot. The comparison column uses the uploaded HM442 VA 2.3.31.69 manifest. Missing modules do **not** imply disconnected or failed hardware; alternate BMS/GNSS/LiDAR/modem types are not auto-added.
- Normalizes `HM442xxxxx` factory model labels to **LUBA 3**, and gives HM442 chassis components priority when firmware also reports shared `LB2PL...` subsystem identifiers.
- Avoids presenting an old, incompatible `LUBA 2` cached label when the actual connected controller hardware is explicitly HM442. Exact retail model requires a verified service source.
- Firmware version matrix is refreshed **only on changed real robot version data**. No extra BLE commands, no polling inflation and no WPF table rebuilding for each unchanged firmware report.
- Existing read-only motor diagnostics, BMS, RTK, VIO, laser status and Connect Checking remain unchanged. No speculative BMS/laser/CAN commands have been added.

## Research findings, not claimed live features
- The firmware manifest lists middleware **6.0.0.1735**, MCU chassis **5.1.2.3039**, front/rear wheel **1.2.0.520**, FOC cutter **1.2.0.516**, X5 BSP **1.0.0.439**, Mid360 **35.01.0111**, LoRa **5.1.2.64**, GNSS UM960/UM960E variants.
- MCU binary strings include `wheelIndShow`, `cutterIndShow`, CAN bus-off/disconnect reports and motor thermal diagnostics. They are **research leads only**. Presence of a string is not evidence of an authenticated, supported or safe BLE command and no new opcodes are transmitted.
- The middleware OTA uses an OEM container with a compressed/enclosed payload not validated as directly extractable by a stock zstd parser; no undocumented Linux runtime log stream is claimed.
- To expose additional **actual numeric LUBA 3 parameters**, a robot-generated v0.56.4 BLE capture or normal log archive is needed to confirm exact field mapping and response semantics. An OTA manifest cannot establish telemetry wire schema.

## Related responsiveness
- The previous v0.56.3 build already addressed the measured ~1.1-second WPF stall caused by redundant identity reinitialization. This release maintains that guard and does not move firmware package parsing into the UI thread; the firmware ZIP is never opened during a live robot connection.
- Full UI performance remains hardware-dependent. Test scrolling with LUBA 3 and inspect `UI PERFORMANCE` capture events if slow.

## Validation
- Windows CI build, static protocol tests and regression tests required.
- Field verification on a physical HM442 with this firmware has **not** been performed yet.
