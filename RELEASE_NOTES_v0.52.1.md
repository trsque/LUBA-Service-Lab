# LUBA Service Lab v0.52.1

## AI Diagnostics — forensic multi-stage analysis

v0.52.1 replaces the previous "attach every archive part to one huge response" workflow.

The v0.52.0 large-archive repackager remains unchanged, but the prepared parts are now analyzed **sequentially** so one request no longer tries to ingest all 10–20 archive parts at once.

### Stage 1 — forensic analysis of every archive part
Each package part is uploaded and analyzed independently with GPT-5.6 Sol / high reasoning / Code Interpreter.

For every part the model is explicitly required to build:
- complete file inventory and time range;
- clock/timezone notes;
- boot/reboot, work/mowing, idle, charging/docking, service/factory-test and reconnect/recovery sessions;
- node coverage for every subsystem present, not only failures;
- numeric min/max/median, state transitions, peaks and drops;
- exact error/event timestamps;
- before / at-event / after context;
- counterevidence / normal behavior around failures;
- a chronological event ledger;
- cross-node correlations.

The mandatory subsystem inventory includes:
- Battery/BMS;
- Charging / station / IR / Charge IC;
- Main board;
- Drive board / power;
- LF/RF/LB/RB wheel motors;
- left/right/sub cutter;
- lift;
- GNSS / RTK / LoRa;
- VIO / INS / IMU;
- LiDAR;
- camera;
- ultrasonic / bumper / rain;
- BLE / Wi-Fi / 4G;
- Linux / CPU / RAM / storage;
- firmware / PDT / connectivity / error history.

### Stage 2 — global session/time correlation
The individual part ledgers are merged into a **GLOBAL FORENSIC DOSSIER**.

The AI must:
- align clocks and detect offsets using common events;
- merge local session IDs into global BOOT/WORK/CHARGE/DOCK/SERVICE/RECOVERY sessions;
- de-duplicate only true duplicates;
- preserve independent repeated events;
- correlate subsystems in ±1 s, ±5 s, ±30 s and ±5 min windows where data supports it;
- calculate recurrence intervals, duration, counts and ordering;
- build a complete node coverage matrix;
- keep normal neighboring behavior as counterevidence;
- generate causal candidates with evidence for and against, without jumping directly to a final cause.

If the combined part ledgers are still too large, Service Lab performs an additional hierarchical merge in groups of six before the global timeline stage. This keeps the final request bounded without discarding timestamps/session evidence.

### Stage 3 — final diagnosis
Only the compact global forensic dossier is passed into the main AI conversation for the final service report.

The final report must include:
- verdict;
- data/node coverage;
- global session map;
- exact event chronology;
- PASS / WARNING / FAIL / NO DATA subsystem table;
- quantitative statistics and recurrence;
- cross-node correlation matrix;
- causal chains and root-cause ranking;
- HIGH/MEDIUM/LOW confidence;
- evidence FOR and AGAINST every candidate;
- exclusions based on normal behavior;
- optimal checks before replacement;
- AFTER REPAIR validation;
- remaining uncertainty.

This design preserves the detailed forensic reasoning while avoiding the previous single huge model request.

## TPM rate-limit handling

The v0.52.0 workflow could reach OpenAI TPM limits near the end of a large analysis because all archive parts were attached to one response.

v0.52.1:
- analyzes one archive part per model request;
- spaces independent part analyses slightly;
- detects TPM/rate-limit failures;
- reads the API's suggested retry delay when present;
- automatically waits and retries up to 8 times;
- shows **TPM LIMIT · WAITING** in the progress UI instead of immediately failing the whole analysis;
- gives a clean service message if the TPM bucket still does not recover after all retries.

The raw OpenAI organization identifier is no longer needed for the service workflow.

## Follow-up questions

After the final report, follow-up chat uses the forensic dossier already stored in the main conversation.

The application no longer re-attaches all original archive parts for every follow-up question, avoiding another large TPM spike.

## Progress stages

The existing progress bar now reflects the deeper workflow:
1. robot archive download;
2. extraction / repackaging;
3. upload part N/M;
4. FORENSIC PART N/M;
5. optional FORENSIC LEDGER MERGE;
6. GLOBAL TIMELINE;
7. FINAL DIAGNOSIS;
8. COMPLETE.

## Evidence rules

No subsystem is marked failed only because data is missing.
Correlation is not promoted to causation without temporal ordering.
Clock differences, missing files, unavailable channels and unparsed formats remain explicit limitations.
