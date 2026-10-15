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

## Motor Health Quick Check · short physical motor pulse test (confirmed user requirement 2026-10-15)

### Goal
- The existing read-only MOTOR HEALTH QUICK CHECK is **not sufficient** as the requested end state.
- Implement a separate, explicitly started **ACTIVE QUICK MOTOR PULSE** mode: a **brief, controlled physical command** to each installed motor, with immediate live telemetry verification and reliable, verified stop. The test must actually attempt to turn motors, not merely request or display their status.
- Cover individual left-front / left-rear / right-front / right-rear **drive motors** according to actual robot hardware, and individual left/right **cutting-disc motors** only where supported and independently safe. Unsupported motors are grey/disabled, not falsely marked PASS.
- Run sequentially, **one motor at a time** (no simultaneous blade/drive commands). Show each motor's requested command, TX time, ACK, measured response and stop confirmation separately.

### Short pulses, without unsafe fixed assumptions
- Offer a compact one-click guided quick test, with a clearly labelled active/physical-movement mode distinct from the existing non-moving read-only sweep.
- The user's desired behavior is a **short pulse**; choose duration, motor command strength and observation/settling windows **per generation/firmware and only after validating them on a real compatible robot**. Do not assume a sub-second cutter command makes a blade rotate or stop within a second; observed cutter spin-up can take several seconds.
- For each motor: verify safe idle/preconditions -> issue independently validated start pulse -> observe actual motor RPM/speed and current -> send independent STOP -> wait until actual telemetry confirms stopped -> record PASS/FAIL/NO DATA with reason.
- ACK / "ok" alone never counts as real motor movement or confirmed stop. Detect current/speed spikes, slow/no start, asymmetric motor responses, timeout, lost data and residual rotation.

### Mandatory hardware and software safeguards
- **Do not enable active pulses by default**. Implement and validate safe, fail-closed stopping before exposing test controls.
- Require explicit technician arming and confirmation of a physically controlled service setup: nobody nearby, wheels supported/restrained appropriately, cutting assemblies guarded/clear, emergency-stop access, mower stationary and not mowing/docking/charging/moving. Do not treat a checkbox as sufficient protection against physical hazards.
- For cutters, require a separately validated hardware/firmware-side watchdog or equivalent independent stop path, supported guarding and trustworthy measured stop; BLE STOP alone is not a sufficient safety guarantee. If these requirements cannot be demonstrated, keep cutter pulses **disabled** with a clear explanation while preserving the read-only cutter tests. Apply the same stop assurance principle to drive motor movement.
- Reject active tests on BLE disconnect, abnormal robot state, unrecognized firmware/profile, read-only field mode, active task, unsafe sensor state, missed timeout or unverified post-stop state. Abort remaining pulses; invoke supported emergency/stop behavior and indicate clearly that physical motion may remain until confirmed stopped.
- No guessed factory commands or unsupported firmware operations. Reuse only hardware-proven motor actuation and independent stop mechanisms; do not bypass robot safety systems.

### Compact UI and diagnostic evidence
- Add a compact active test panel next to MOTOR HEALTH QUICK CHECK, with distinct sections **WHEELS** and **CUTTERS**, visible individual motor statuses and a prominent **STOP ALL / ABORT** control.
- For each attempted motor show command/ACK, measured peak speed or RPM, current, latency to movement, pulse duration and **time to confirmed zero speed**. Grey = unsupported, yellow = inconclusive, green = verified start + verified stop, animated red = actual fault/failed safe stop.
- Keep a timestamped TX/RX/telemetry timeline and export it in diagnostic results and GPT logs without exposing credentials. Compare motors only under supported comparable test conditions.
- A test is not PASS until actual movement and safe stop are both confirmed. A failed/unknown stop makes the overall test INCOMPLETE/UNSAFE, blocks subsequent active tests and requires manual intervention.

### Acceptance and release gate
1. Demonstrate validated actuation **and independently reliable automatic stop** for each supported motor on representative real LUBA generations/firmware; validate both normal completion and BLE interruption/reconnection cases.
2. Verify missing telemetry, missed ACK, blocked movement and safety-state changes do not report PASS or cause a second motor to start.
3. Prove that active cutter mode remains unavailable until blade guarding, independent stop and watchdog have been verified on physical hardware. Do not substitute an arbitrary short software timeout.
4. Preserve existing read-only Motor Health Quick Check as a safe fallback.
5. Add mock/regression tests for workflow/state/timeout/UI and document real-hardware measurements separately. **Do not compile or ship a build until the user explicitly requests one.**

## Electronics · END TASK button does not actually end the task (reported 2026-10-15)

### Field symptom / user requirement
- The "ЗАВЕРШИТЬ ЗАДАНИЕ · END TASK" button is effectively non-functional: the expected result is a real, verified end/cancellation of the **current job on the selected connected mower**, not just an ACK, physical STOP, pause or return to dock.
- Show explicit technician confirmation before discarding unfinished job progress.

### Likely code-level causes, pending live validation
- RobotWorkspaceControl.EndCurrentTaskFromElectronicsAsync blocks when _robot.ReadOnlyFieldMode is true; BleRobotClient.EndCurrentTaskAsync independently blocks READ ONLY too.
- During normal connect, the app enters READ ONLY for an active job based on system status 13/14/19/20/39/45/46/47 or actual wheel/cutter activity, so active jobs are exactly where END TASK is currently blocked.
- END TASK result verification presently expects legacy pre-status values 3/4/5/7/8 and post-status values 0/2/6, despite newer DeviceWorkState mapping (including 13=WORKING, 11=READY). This can falsely make completion appear unconfirmed. Verify generation-specific expected terminal states.
- Existing documented command is NavTaskCtrl type=1/action=4 via LubaProtocol.CreateEndTaskRequest; do not invent opcodes or assume firmware ACK means the task ended.

### Required implementation
1. Read fresh task/status information before END TASK. The technician explicitly confirms cancellation of the current job; display pre-state and warn about possible loss of job progress.
2. Allow only a specifically confirmed END TASK while an active job is running, without globally disabling READ ONLY or enabling motor commands. Retain robot identity, correct firmware/controller, active service-test interlocks and connection checks.
3. Verify correct routing/encoding for LUBA generations with genuine TX/RX captures; correlate TX time/sequence and matched NavTaskCtrl ACK (type, action, raw result and navState).
4. Poll fresh post-command state and verified task lifecycle indicators. Require independent confirmation that the job was *terminated*, not simply paused or docked. Stale telemetry, an ACK and a UI text change alone do not equal success.
5. Present explicit result states: TASK ENDED / PASS, REJECTED, NO ACK, TIMEOUT, NO STATE CHANGE, BLE LOST and INCONCLUSIVE, with error reason. Do not automatically retry a cancellation on timeout; check state first and let the operator retry manually.
6. Keep END TASK distinct from emergency STOP. Never imply moving wheels/blades are physically stopped until measured/confirmed; retain separate safety actions.
7. Disable repeat button presses during the pending command; after a confirmed result refresh task UI and recalculate field READ ONLY based on fresh status without auto-enabling physical motor tests.
8. Record a timestamped diagnostic timeline: pre-state, operator confirmation, command TX, ACK, live state transitions, final result. Include with service logs/GPT export.

### Acceptance tests / release gate
- Verify on a real mower with an active job that a deliberate END TASK click actually ends the job, and that fresh robot telemetry confirms it.
- Regression tests must cover active WORKING task, PAUSED task, no current task, READ ONLY interlocks, LUBA 2/3 controller routing, ACK with no state change, rejected ACK, stale snapshot, timeout and BLE loss.
- Mark TO IMPLEMENT / not yet validated on hardware. Do NOT compile or ship until the user explicitly requests the next build.
