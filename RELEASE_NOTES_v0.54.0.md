# LUBA Service Lab v0.54.0 — Service Forensics

## Prepared robot log archives: keep all main logs, split safely

- One-click **PREPARE ZIP <512 MB** continues to download the robot's official full archive and remove **only MINI** payloads. Full original export remains available and unchanged.
- If the final ZIP would be >=500,000,000 bytes, the new packager deletes that oversized output and creates **multiple ZIP parts** instead of rejecting the data, each verified below 500,000,000 bytes on disk. No extra source files are removed.
- Each ZIP part contains `PACKAGE_MANIFEST.json` with the part index, original relative paths, exact byte offsets and fragment numbers for lossless reconstruction of source files larger than the safe per-part limit. All parts must be uploaded to ChatGPT together.
- Includes `CHARGING_FORENSIC.json` — **OFFLINE SNAPSHOT**, computed only from original internal process lines in the downloaded archive, never from local BLE TX/RX or simulated messages.
- Preserves `CHATGPT_STARTER.txt` and displays every part's exact path/size inside Service Lab. No automatic browser, Explorer or clipboard action.

## Charging Failure Analyzer — original archived process evidence

- Scans `mcu_system*.txt`, `system_io*.txt`, `navigation*.txt` for the original lines and timestamps of charging exits/entries, retries, docking, planned departure, full charge and operator reboot.
- Builds a bounded event ledger with relative path, line number and available original robot-local time, paired `st_charges=2 → 0` intervals, short-interval counts and evidence labels.
- Emits uncertainty when event caps are reached, source clock is unavailable or observed state cannot establish actual positive BMS charge current. **Not** a definitive hardware/board fault verdict.
- The report remains embedded in the user-prepared ZIP, not presented as a newly verified live internal text-log channel.

## MamoSuite 2.10.1.0 error metadata

- Adds **726 exact-matching manufacturer annotations** from the APK as a second embedded data set; does not overwrite the 741 existing app error definitions.
- Each annotation preserves original English/Chinese meaning/remedy, raw module/level/show fields and productKeys, when available.
- Selected history error now shows module/level as RAW and manufacturer meaning. Model-scoped advice is withheld until compatible productKey is validated. Code 0 ('Request succeeded') is omitted; 15 app-only error codes remain intact.

## Complex test: begin docked, undock before first PARK

- From a physical robot already on the station, START now confirms fresh dock evidence, runs the existing guarded service-wheel exit, waits for observed dock/charge state clearing, **then** issues the already-supported PARK command. The first cycle follows the same sequence as later cycles.
- Waits for return telemetry and sustained dock/charge evidence; no inferred state is considered a firmware internal log. Preserves STOP and safe wheel-motor cleanup after failure or cancellation.
- Requires **real robot validation** (first cycle, repeated cycles, return-state variations, telemetry freshness). A green build is not field validation.

## Unimplemented / not confirmed

- Direct live Linux `mcu_system`/navigation process-log streaming by ordinary BLE remains unsupported by the available proof. No SSH unlocking, debug_enable toggling, guessed service opcodes or app TX/RX monitor was added.
- Previous research notes and safe offline firmware decoder stay in the planning branch; there is no need to package large firmware images or third-party service binaries with this application.
