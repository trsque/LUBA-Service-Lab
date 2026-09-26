# LUBA Service Lab v0.41.1

Live validation patch from real Luba-VS8EKG4G, firmware 1.30.29.26.

## Actuator confirmation
- Cutting start no longer relies only on a background snapshot. The app waits for the matching `130/25 knifeShow` response and parses RPM/current directly.
- Wheel start uses the matching `130/24 wheelShow` response directly.
- Spin-up confirmation window increased from 5 s to 8 s.
- Discharge/combined-load startup uses the same direct confirmation path.
- Existing emergency/safety stop behavior is retained when no live motion/current is confirmed.

## Motor telemetry
- `MessageBus 134/4` extended motor report is no longer auto-polled. A real VS 1.30.29.26 capture showed repeated requests without a validated extended motor response.
- Extended decoder code is retained for future captures, but unsupported target/MOS/phase/status/error fields are displayed as N/A rather than implied live data.
- Main wheel/cutter current charts now include the real direct currents from `wheelShow` / `knifeShow`; BMS-derived estimates remain secondary.

## BMS
- BW 6S4P v2.21 is identified from `softwareVer=221`.
- Native `cycle_times` and `design_cap` are enabled for this profile based on the real robot response.
- Native SOH remains disabled because no native SOH field was observed.
- Firmware/HW version, maximum charge/discharge current and temperature limits are exposed in firmware BMS details.

## RTK / firmware probes
- `130/10` is marked live-transport validated for VS 1.30.29.26.
- A bare numeric reply is preserved as `raw_metric`; its meaning is deliberately left TBD.
- General RTK UI now shows `STATUS —` rather than `NO DATA` when the packet contains RTK auxiliary data but no confirmed RTK state field.
- Manual firmware probes now report success only after the matching MessageBus reply is received; timeout is shown as a failure instead of merely saying the command was sent.

## Validation
- `tools/verify_protocol.py`: PASS
- `tools/verify_ui_architecture.py`: PASS
- Full Windows/.NET build must be confirmed on the user's Windows machine.
