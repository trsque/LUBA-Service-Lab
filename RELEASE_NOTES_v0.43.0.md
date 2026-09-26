# LUBA Service Lab v0.43.0

## Verified telemetry / archive analysis
- Added deterministic AGLX_DAT decoder for `mcu_nav_*.raw` with Dallas/Maxim CRC8 and Modbus CRC16 validation.
- Decodes verified records `0x0190` (6 MotorPhaseCurrent RAW + 4 wheel-motor temperatures + 6 MOS temperatures), `0x0191` (motor speeds/commands) and `0x0078` (battery/power).
- Log analysis now reports AGLX frame counts, CRC failures, wheel/MOS temperature maxima and battery voltage/current range.
- PhaseCurrent labels and graph units are now `RAW`; speculative ampere conversion is not used.

## Battery / BMS
- Extended Firmware BMS card with expandable RAW PDT_INFO 53 field list.
- Existing normalized BMS cards remain, while raw field names/values are preserved for service diagnostics.

## RTK / Field Monitor
- Fixed shared RTK state merge: Field Monitor now keeps the same robot/base/link/mode telemetry used by the RTK section instead of clearing those fields.
- Removed missing `OrangeBrush` runtime dependency; RTK FLOAT uses `WarnBrush`, preventing the v0.42.1 ResourceReferenceKeyNotFoundException crash.
- AGCL service thresholds: L1 green <=70, L2 green <=80, L5 green <=70; values above the green threshold through 100 are warning; values >100 are red.
- AGCL progress bars use an extended scale so >100 values remain visible instead of clipping at the green threshold.

## Complex test: Docking & Charging Cycle
- Parking/charging test is now configurable and cyclic.
- Parameters: cycle count, required stable charging duration, exit distance and verified service wheel-test speed.
- Per cycle: Return-to-Dock -> movement confirmation -> approach monitoring -> electrical/charging confirmation -> stable charge window -> service exit -> charging-state clear -> next cycle.
- Next cycle is blocked if charging state does not clear after exit.
- Wheel exit uses the already verified PDT wheel-test transport; no guessed docking/undocking opcode is introduced.
- Safe stop is sent on cancellation/failure.

## Validation
- `tools/verify_protocol.py`: PASS.
- `tools/verify_ui_architecture.py`: PASS.
- This environment does not contain the .NET SDK, so a native WPF Release build could not be executed here.
