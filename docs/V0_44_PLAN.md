# LUBA Service Lab v0.44.0 — implementation plan

Status: **PLANNED**. v0.43.0 in `main` is the confirmed implementation baseline. This document is a specification, not a claim that v0.44.0 is implemented.

## 1. AGLX archive diagnostics
- Extend the existing CRC8 Dallas/Maxim + CRC16 Modbus checked `AGLX_DAT` decoder, rather than duplicating it.
- Preserve verified records `0x0190` (6 raw phase currents, 4 wheel motor temperatures, 6 MOS temperatures), `0x0191` (motor speed and commands with as-yet unverified physical units) and `0x0078` (battery voltage/current/SOC/charging state).
- Persist actual decoded time-series for graphing, grouped by robot, recording and boot/session. Annotate sample gaps and distinguish missing/interpolated data.
- Build synchronized archive plots: 4 wheel and 6 MOS temperatures, raw phase currents, speeds, cutter RPM, charge voltage/current and BMS SOC. No speculative phase-current conversion into amperes.
- Every graph has source, time range and **ARCHIVE** badge; preserve independent robot workspaces.

## 2. Battery/BMS
- Expose the already supported read-only `PDT_INFO 53` response as grouped 46-field BMS diagnostics alongside existing normalized cards.
- Include pack/AFE voltage and current, charge limits, MOS/BQ/cell temperatures, protection registers and charging state, only with verified field names/scales.
- Preserve raw values and show **RAW** when unit/scale is not confirmed. Show **LIVE** only on an actual fresh BLE response.

## 3. Electronics — full self-check audit (requested addition)
### Confirmed v0.43.0 gaps in `NodesWindow`
- The existing 13-point `СОСТОЯНИЕ ПОДКЛЮЧЕНИЙ` panel conflates reply/presence with subsystem health. Left/right wheel PASS currently means **any** `lf/lb` or `rf/rb` telemetry key was present; an absent side in a partially populated wheel frame can be marked FAIL without proof of a fault.
- Wi-Fi and 4G disconnected may currently be rendered as FAIL, although OFFLINE alone does not establish hardware failure.
- Some presence checks (BMS numeric packet, IMU packet, camera VIO field, AS5600 lift height) likewise establish only that a channel responded, not full functional health.
- LoRa and 4G Hub have no confirmed independent live validation and should stay NOT TESTED/NO DATA unless a reliable source is established.
- Decode `rpt_dev_status.selfCheckStatus` (already present): code **26** = wheel motor fault; **27** = cutter motor fault. These are **group-wide** fault indications. Do not guess which wheel/cutter failed from a group code alone.

### Evidence and source rules
- Distinguish **RESPONDING / FUNCTIONAL PASS / WARNING / FAIL / OFFLINE / NOT TESTED / NO DATA / STALE** with summary counts matching the visible rows. Provide source, timestamp, last valid packet age and a short explanation in each node tooltip.
- `130/24 wheelShow`: confirmed LIVE wheel phase-current RAW, 4 wheel motor temperatures, wheel speeds and direction where present. A stationary motor at zero speed/current must not be labelled failed.
- `130/25 knifeShow`: confirmed LIVE left/right cutter phase-current RAW and RPM. Absence of rotation while no spin command is active is **not** a fault.
- `130/43 liftMotorShowEnable`: confirmed LIVE lift height and actual current, useful as a *response/feedback* check; do not assert an active lift test from a passive reading.
- `PDT_INFO 53`: confirmed LIVE battery fields; inspect actual BMS protection/status values when their interpretation is verified.
- Decoder already has candidate extended `MessageBus 134/4` motor records: `l/rWMStatus`, `l/rWMErr`, `l/rWMErrHigh`, `l/rKMStatus`, `l/rKMErr`, `l/rKMErrHigh`, `liftStatus`, `liftError`, `liftErrorHigh`, RPM/targets, voltage and temperatures. **Transport unvalidated on the tested firmware**: never send new/unverified commands; only use these fields when a real valid report is actually received, retaining source/recency. Do not equate an undocumented numerical status value with health without validation. Nonzero documented error fields should be displayed as raw error evidence before mapping them to FAIL.
- Archival `AGLX 0x0190/0x0191` motor and MOS data may be shown only as **ARCHIVE**. They do not establish fresh live self-check or an external BLE MOS getter.
- The manual read-only `PDT_INFO 50/51` motor probes remain experimental until actual RX validation; never promote a probe name or response placeholder to a motor PASS.

### Intended subsystem coverage
- Main MCU / SoC; IMU; BMS; GNSS/RTK; camera/VIO; Wi-Fi/BLE; 4G and hub as separately validated; LoRa; IR and relevant chassis safety sensors.
- Separate wheel channels **LF/LB/RF/RB** with left/right driver aggregation; separate **left/right cutter**; lift actuation vs lift position sensor **AS5600**; DriverBoard if verified `PDT_INFO 4` content permits.
- Correlate available native faults, real-time wheel/cutter speed/current/temperature, self-check code 26/27 and active error history, with no unsupported causal attribution.
- When multiple independent motor/sensor faults coexist, flag possible shared driver-board power, connector or corrosion issue as an inspection hypothesis, not as a confirmed replacement diagnosis.

### Active vs passive tests
- Passive Electronics Self Check never starts a motor, moves a deck, enters an actuator PDT mode or injects guessed opcodes. A passive telemetry response shows **RESPONDING**, not **FUNCTIONAL PASS**.
- Active functional verification is explicitly technician-initiated, uses only the current whitelist/verified service transport and safety confirmation, stops safely on failure/cancel and checks actual response under command (rpm/phase current, target if confirmed, temperature trend, fault state). Never initiate blades/wheels automatically when entering Electronics.
- Avoid hard-coded unverified alarm thresholds; report a measured excursion as such unless sourced from a verified firmware limit or configured technician safety limit.

### Acceptance tests
1. Disconnected Wi-Fi/4G, RTK FLOAT and stationary motors must not create false hardware FAIL.
2. Wheel packet with only left-side fields => right side NO DATA, never FAIL. Actual new right-side telemetry updates only right-side channel.
3. `selfCheckStatus=26` flags wheel group; `27` flags cutter group; no unproven assignment to a particular motor.
4. No extended `134/4` response => status/error/MOS derived from this path remains NO DATA; verified archival MOS never becomes LIVE.
5. Stale or interrupted telemetry invalidates live PASS/RESPONDING after an explicit interval without losing archived diagnostic history.
6. Separate workspaces for two robots never mix their self-check status, error memory or telemetry.
7. All existing RTK/AGCL, motor/cutter/lift and cyclic docking tests remain intact; static protocol/UI checks and Windows x64 build pass.

## 4. Regression and distribution
- Retain v0.43.0 RTK state merge, AGCL L1/L2/L5 thresholds, full-system stress diagnostics and safe cyclic docking/charging test.
- Add deterministic self-check tests/fixtures (partial packets, idle motors, stale signals, status 26/27, verified vs unverified telemetry).
- Land implementation as reviewed commits, run GitHub Actions Windows x64 self-contained build, publish versioned artifact and archive the FULL-source ZIP when v0.44.0 is actually complete.
