# LUBA Service Lab v0.45.0 — Live diagnostic update

Release type: **technician preview**. Windows x64 self-contained direct EXE. CI compilation and static protocol/UI tests do not replace physical hardware validation.

## 1. RTK and positioning
- A separate lossless PDT_INFO read-only response path preserves strings and numeric RAW state codes; each robot tab keeps its own response data.
- Verified PDT_INFO 7 reports LoRa identifier, LoRa/RTK connection/status/quality RAW codes, rover/base/co-view satellite counts.
- Verified PDT_INFO 60 reports MainL1/MainL2/MainL5; connects to existing AGC graphs with source attribution.
- Robot workspace requests these two verified modules on a slow, backoff-protected schedule; active/high-speed test sessions take priority. Manual refresh buttons are available.
- Fresh confirmed rover/base/co-view counts populate existing Field Monitor and RTK cards, with a 130-second validity window. These module state numbers are **not** reinterpreted as confirmed FIX/FLOAT or physical connection quality.
- Existing legacy extended RTK telemetry remains supplemental, not fabricated when absent.

## 2. Wheel and cutting tests
- Preserve real 130/24 LF/RF/LB/RB speeds, RAW phase currents and measured motor temperatures; real 130/25 left/right cutter RPM and phase-current channels.
- Verified PDT_INFO 4 supplies four wheel states and group-wide cutter/lift states, presented RAW until status-code interpretation is confirmed.
- DriverBoard PDT_INFO 4 is now automatically sampled on a slow ~120-second cadence (after 7-second warmup), never during an active/high-speed test.
- Electronic self-check continues to distinguish responsive telemetry from actual active actuator validation. Per-wheel passive freshness logic is retained.
- Do not invent LIVE motor/knife temperatures or individual cutter states that are not in these validated reports.

## 3. Lift electrical measurement
- Confirmed 130/43 height tracks real movement. On the reference capture 130/43 current was 0 during movement; no measured lift amperage can be claimed from that field on this firmware.
- The v0.45 UI flags 0 during movement as **UNVALIDATED RAW** rather than graphing a fake measured zero or presenting a BMS aggregate estimate as direct lift amperage.
- If a real extended motor 134/4 response arrives, its `extendedCurrent`, voltage, temperatures, status and fault fields are captured by the existing decoder. A live getter for 134/4 has NOT been confirmed; no unvalidated actuator or probe opcode is transmitted.
- Further resolution requires a synchronized real-robot RAW capture including motor movement and any actual extended 134/4 RX. There is no supportable proof of a real lift current from the supplied session.

## 4. Charging
- In the reference capture 130/9, 130/62 and 130/67 returned ACK-only, not confirmed independent charger/IR measurements.
- Do not auto-poll ACK-only charging-circuit queries. The primary charging card now uses **actual BMS pack voltage/current/SOC** and the measured station temperature (where received), explicitly without calling the BMS current a separate charger-loop current.
- If a future firmware returns real numeric charger-circuit values, display them with their independent source and RAW marking. ACK-only IR is not a functional IR sensor PASS.

## 5. Electronics decoding
- DriverBoard PDT_INFO 4: wheel/cutter/lift motor states, heartbeat, collector sensor/motor and ultrasonic readings, keeping unverified numeric code semantics and ultrasonic units RAW.
- PDT_INFO 8/9/11/12: preserve multi-word SSIDs, firmware revisions, MAC/hex IP fields, literal IMU and camera states. Prevent numeric-prefix artifacts such as converting a dotted LoRa version to 868 or a hexadecimal IP to 0.
- PDT_INFO 50 has transport-confirmed responses but the captured all-zero motor temperatures conflicted with live 130/24 temperatures: never use those zeroes to override confirmed motor temperature data.
- Unknown native system-status codes are displayed as explicit RAW numeric codes instead of generic UNKNOWN.

## 6. New Battery & BMS section
- Separate "Аккумулятор" navigation item after Electronics, isolated for each robot.
- Full grouped RAW BMS field grid with source attribution for detailed PDT_INFO 53 and lightweight 46.
- Summary cards: signed pack voltage/current/power, SOC, cycle count, six individual cell voltages and calculated cell spread (only when two or more valid cell readings exist), battery/BQ/MOS and cell temperatures, protection bits/flags, charge/voltage/current limits, available capacity/design fields.
- LIVE pack V/A/SOC/power charts append only values actually contained in incoming RX packets. Stale detailed-BMS source is explicitly shown.
- **SOH is not inferred from equal remaining and design capacities.** It appears only if the device supplies a validated native SOH value.

## 7. Transport and distribution
- Passive and active robot safety guards, multi-robot tabs, RTK/AGCL existing logic and AGLX ARCHIVE graphs remain.
- Added sanitized protocol regressions for PDT_INFO 4/7/60, multi-word strings, exact numeric parsing, battery UI and EXE distribution.
- Avoids exhausted GitHub Actions Artifacts storage: build job verifies and publishes **`LubaLinkInspector.exe` directly as a GitHub Release asset** for successful main/tag builds. Test release: `v0.45.0-test` (may be reuploaded after further changes).

## Remaining real-robot validation
- Verify the automatic PDT_INFO 7/60/4 slow polls do not interfere with actual mowing or high-speed test.
- Verify 130/43 during height travel, investigate whether the target firmware emits 134/4 extended motor current at all; do not infer its existence from offline formatter code.
- Confirm native LoRa/RTK numeric state code semantics from controlled paired connected/disconnected experiments before assigning labels.
- Perform charging station loop measurements independently if supported; do not mislabel BMS pack current as circuit-specific charger current.
- Test all 19 passive electronics indicators and battery values on additional models/firmware generations.
