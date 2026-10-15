# LUBA Service Lab v0.57.0 — service workflow improvements

## Implemented
- **Connect Checking:** compact read-only grid of all known model nodes, with hardware status, raw answer, live status and details visible at once; unsupported nodes remain present in grey/disabled state; verified FAIL/ERROR rows pulse red (no false fault for NO DATA).
- **GPT log export:** lossless MAIN / MINI companion packages in the same folder. The compressed source size no longer drops MINI. MAIN contains non-MINI files, MINI companion contains the complete MINI tree. Each archive or split part stays under 500,000,000 bytes; segmented files have manifests. Source files are never changed by the packager.
- **END TASK:** fixes READ ONLY blocking a separately confirmed end-of-active-task operation, updates old DeviceWorkState completion mapping to a fresh READY(11) plus no detected motor motion, and includes actual TX / ACK / state details. Work/task termination remains hardware-dependent; an ACK by itself cannot constitute task-completion proof.
- **Workshop Wi-Fi:** merged previously validated PR #33. Adds CGE WIFI default profile, per-user Windows DPAPI saved credentials, autofill, BLE-associated-SSID comparison and guarded automatic connect to the workshop AP only for an idle mower. Confirmation queries the mower's actual associated SSID.

## Safety and remaining live validation
- **Active short motor pulses remain DISABLED** until a reliable independent stop/watchdog, guarding, generation-specific command behavior and measured cessation are independently established on the physical mower. Existing read-only Motor Health Quick Check remains available. No invented per-motor or knife-control commands.
- Only genuine post-command state indicates END TASK success. If no fresh confirmation arrives, the result remains INCONCLUSIVE. Verify on LUBA 2 and LUBA 3 hardware in controlled conditions.
- Wi-Fi workshop default is distributed inside the EXE as requested; distribute this EXE only to authorized technicians, as bundled credentials can be extracted. Runtime copies are encrypted with DPAPI.
- Validate all Windows WPF and archive regression tests in CI; a passing automated build does not imply successful physical motor/END TASK operation.

## Test plan
- MAIN/MINI regression across TAR.ZST and ZIP; no MINI payload deleted and both outputs verified.
- Compact Connect Checking markup/model and stale/no-data semantics.
- Field acceptance for END TASK in active, paused, idle and reconnecting robot states.
