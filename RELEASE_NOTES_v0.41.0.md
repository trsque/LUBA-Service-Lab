# LUBA Service Lab v0.41.0

Firmware PDT validation build based on v0.40.6 / original v0.40.3 FULL source.

## Added / expanded

- Firmware-derived PDT registry remains the single source of truth for confirmed H723 IDs: 10 RTK, 24 Wheels, 25 Cutting, 46 Battery, 47 Rain, 48 Tilt (context-sensitive), 60 AGC, 62 Station IR, 67 Charger/Other Circuit, 68 Station Temperature and 92 Chassis Angle.
- Manual read-only firmware probes for confirmed commands that are not transport-validated yet. Unknown actuator payloads are not guessed or sent.
- Wheels: four-wheel speed/direct current/phase current/temperature, controller extended current/voltage/motor temperature/MOS temperature/status/error, plus stress capture.
- Cutting: left/right RPM, target RPM, direct current, extended current, phase current, voltage, motor temperature, MOS temperature, status/error. Direct current now takes priority over BMS-estimated current when available.
- Lift: live height/current plus extended RPM/target RPM/direct current/voltage/power/motor temperature/MOS temperature/status/error telemetry. Firmware handler command names are shown, while its numeric ID remains explicitly unconfirmed.
- Battery/BMS: firmware family capability profile, native-field gating for SOH/Cycle/DesignCap, ChemID, SocBQ, AFE voltage/current, CFET/DFET and raw cell-voltage presentation.
- RTK/AGC: firmware L1/L2/L5 satellite counters, AGC/CN0-compatible probe parsing and stress traces.
- Charging: Station IR, charger-to-IC voltage/current, IC-to-battery voltage/current, IC temperature and station temperature; sub 68 is canonical with legacy 69 fallback.
- Sensors/chassis: Rain ADC/voltage, Tilt/Pitch/Roll, Station IR RSSI/valid/invalid and Chassis Angle readouts. Ultrasonic remains listed as firmware handler found / numeric ID unknown, so sending is disabled.
- Stress Test: firmware probe card, phase-current tracks, extended cutter/lift fields, charger traces, firmware satellite tracks, rain/IR/orientation traces and raw probe session recording.

## Safety / validation

- FirmwareConfirmed, TransportReady and ReadOnly remain separate flags.
- Newly recovered read-only PDT IDs that are not transport-validated are only exposed as manual empty-payload probes.
- Existing actuator commands (wheelSet/knifeSet/lift legacy flow) were not broadened with guessed payloads or ranges.
- Lift typeCommand in Luba-VS 1.30.29.26 is still not claimed as firmware-confirmed.

## Verification in this package

- `tools/verify_protocol.py`
- `tools/verify_ui_architecture.py`
- XAML/XML parse
- additional source guard checks

A full Windows WPF build still needs to be run on the technician PC because the current packaging environment does not provide the .NET SDK.
