# LUBA Service Lab — Future Changes

## Complex Test · Parking & charging start

### Confirmed field issue
- On the **first cycle**, the complex test does not successfully send/execute the command that should make the robot start parking / return to the charging station.
- The technician has to initiate the **first parking manually**.
- After that first manual parking completes, the automated sequence works: the robot leaves the station and then parks again by itself, including the following charge-start flow.

### Planned investigation
1. Trace the very first parking command from UI click through the complex-test state machine, command dispatch, BLE TX log and robot acknowledgement.
2. Compare the first cycle with the second automatic cycle to identify which initialization/state/command differs.
3. Check whether the first command is:
   - never emitted;
   - blocked by a precondition/state guard;
   - emitted before PDT/service/robot state is ready;
   - sent with the wrong initial state/sequence;
   - acknowledged but ignored by the robot.
4. Add an explicit **TX confirmation + RX acknowledgement + state-transition timeout** for the initial parking step.
5. If the first command is not confirmed, retry only the parking-start command safely instead of forcing the technician to trigger it manually.
6. Preserve the already-working subsequent sequence: **exit station → park → charging starts**.
7. Record a dedicated timeline in the test result: requested parking, command TX, acknowledgement, motion start, dock detected, charge detected.
8. Validate on a real robot from a clean session/reconnect, because the bug is specific to the first cycle.

## GPT log export · FULL + MINI as separate companion archives (approved 2026-10-15)

### User requirement / supersedes old 500 MB MINI policy
- The **GPT analysis export** must **never delete, discard, or silently exclude MINI data** from the diagnostic export, regardless of the compressed size of the original robot archive.
- Instead, **separate MINI content** (normally `userdata/log/mini/**`, including case-insensitive path/name variants) from the primary log package and **package it separately**.
- Every export with MINI present must produce **two clearly identified companion archive sets in the same user-selected output folder**:
  1. `LUBA_LOGS_<robot>_<timestamp>_MAIN.zip` — all original non-MINI diagnostic files plus GPT starter / analysis summary / manifest where applicable.
  2. `LUBA_LOGS_<robot>_<timestamp>_MINI.zip` — complete original MINI contents, with original relative paths intact and its own manifest.
- Both sets share the same robot identifier and timestamp, are listed together in the UI as a single completed export and can be sent together to GPT. The main archive must not contain duplicated MINI payloads.
- **Replace** the current `ChatGptMainLogsPackagingService.ShouldRemoveMini(source.Length)` / `NO_MINI` versus `WITH_MINI` behavior. The original archive's 500 MB size must **not** decide whether MINI is kept or removed; MINI always becomes its own companion archive when present.
- If a source contains no MINI, export MAIN only and explicitly display `MINI: not found in source`. Do not invent or create an empty MINI diagnostic archive.

### Size limits and preservation
- Each resulting ZIP must be **strictly under 500,000,000 bytes** for GPT upload. If either MAIN or MINI would exceed the limit, automatically divide that archive set into numbered pieces (e.g. `..._MAIN_part01.zip`, `..._MINI_part01.zip`). Pieces remain together in the same folder and must preserve a reconstructable file manifest; split large individual files losslessly instead of dropping/truncating them.
- Preserve byte-identical original file content. Make a manifest listing source-relative paths, lengths, SHA-256 hashes and any split-file reconstruction order. Verify that all source files are represented exactly once across MAIN and MINI and all packaged parts pass integrity checks.
- Detect MINI entries even in nested ZIP/TAR/TAR.ZST where supported. If they cannot be safely separated, clearly fail with a descriptive error rather than falsely reporting a complete GPT package.
- Never mutate the original downloaded robot archive or full-source export. Delete only temporary staging **after** both companion sets have been fully written and verified; on partial failure report it and do not present incomplete output as successful.
- Keep local folder-selection support and display file names, sizes, MAIN/MINI counts, and a single `Open folder` action after completion. Exclude sensitive credentials/tokens from generated manifests and GPT helper text, as with existing archive-handling protections.

### Acceptance tests / next implementation
1. Small source (<500 MB) containing MINI produces distinct MAIN and MINI archives (new rule overrides prior retention of MINI inside main).
2. Large source (>=500 MB) containing MINI produces distinct MAIN and MINI; no MINI data removed.
3. Very large MINI and/or MAIN is split into multiple <500 MB uploadable parts without data loss; exact reconstruction and manifests verified.
4. Mixed-case MINI paths, nested archive variants, and no-MINI source are handled as specified.
5. Any ZIP failure/cancel leaves source intact and never reports a successful two-archive export unless both outputs validate.
6. Leave existing direct full original archive export unchanged. Only GPT-focused preparation/export follows these rules.
7. Do **not** compile, run release CI, or publish an EXE until the user explicitly asks for a build.
