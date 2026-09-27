# LUBA Service Lab v0.44.0 — Windows test release

**Implementation status:** code complete for the v0.44.0 AGLX/BMS/Electronics scope, pending validation against real robots and large real-world archives. A green Windows build confirms compilation and static protocol/UI guardrails, **not** live actuator or BLE hardware validation.

## AGLX ARCHIVE
- CRC8 Dallas/Maxim + CRC16 Modbus validated streaming scanner, using the proven v0.43.0 checks. Handles `mcu_nav_*.raw` in folders and ZIP; TAR/ZST extraction uses the existing archive service.
- Decodes actual `0x0190`: six motor **Phase Current RAW** channels, all four wheel temperatures, all six MOS temperatures; `0x0191`: raw wheel speed/control commands and cutter RPM; `0x0078`: battery voltage, current, SOC, charge voltage and charging state.
- Dedicated **AGLX · ARCHIVE** tab with synchronized groups of motor/drive MOS thermal plots, six phase currents, wheel speeds and commands, cutter RPM, pack/charger voltage, current and SOC.
- Keeps per-file and detected reboot/reset segments separate; marks telemetry gaps >15 s and CRC failures. Bounded display decimation is marked; sources are never altered.
- No fictional live BLE getter for MOS; extended `134/4` remains unvalidated and is shown RAW only on actual receipt.

## Battery / BMS
- Grouped `PDT_INFO 53` raw-field grid with *all actually received fields* (no invented values), categorized by pack/capacity, cell/AFE, charging/FET, temperatures/BQ and protections/limits.
- Separates real type252 `bat_req_` **LIVE** provenance from lightweight `PDT 46/derived` values. LIVE becomes STALE after 12 seconds without a new validated response. Exact field count is shown after normalization rather than claiming a constant 46 fields from incomplete packets.

## Electronics — passive Self Check
- 19 rows: original subsystem checks, separate left/right cutter controls and all four individual wheel channels (LF/LB/RF/RB), retaining driver-side summaries.
- Motor PASS now means **fresh numeric telemetry**, never mechanically verified running under load. Idle 0 RPM is normal. Missing right-side readings are NO DATA instead of hardware FAIL. Per-motor timestamps expire the response if no new data arrives.
- Native `selfCheckStatus=26` (wheel group), `27` (cutter group) produce visible group-level warnings with no invented per-wheel attribution. Actual extended `134/4` Status/Err/ErrHigh data, if received, appears only as RAW evidence.
- Disconnected Wi-Fi/4G are OFFLINE (not hardware FAIL); RTK without confirmed corrections is a warning (not proven antenna damage). IR PASS requires real PDT62 values, not only ACK. Lift AS5600 readings prove position feedback, not loaded lift actuation.
- Entering Electronics remains **passive**. No new actuator opcode or automatic motor start; original safety prompts and STOP controls are preserved.

## Retained functionality
RTK Field Monitor source merge, AGCL thresholds, cycle-based docking/charging validation, independent multi-robot workspaces, diagnostic history and existing read-only probe/actuator whitelist remain in place.

## Distribution
- The repository's GitHub Actions Windows workflow verifies protocol/UI assumptions and publishes a **.NET 8 self-contained win-x64 single-file EXE** in a downloadable artifact.
- GitHub Release is available when a matching `v0.44.0` tag is created after acceptance.

## Validation limits
- No live hardware validation has yet been performed for this version. Data ranges and diagnostic interpretations not established from captured firmware are displayed as RAW or NO DATA. Six MOS temperatures from AGLX are ARCHIVE, not LIVE.
- Full before/after archive comparisons, standalone driver-board proof and physically exercising each actuator remain future hardware-supported steps, not claims of this release.
