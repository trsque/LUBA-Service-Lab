# LUBA Service Lab v0.60.0 — Forensic Lab sessions first

## Implemented
- Replace aggregate-first Forensic Lab with a **chronologically ordered session table** (newest first). Select a session to show its motor/subsystem problems, counts of raw error records, independent episodes and occurrence times.
- Detect technical log session boundaries from the verified timestamped folder identifiers shared across FULL/MINI. Do not conflate independent folders with the same day into a fictitious mowing job. Show uncertain timestamp coverage explicitly.
- Classify **working session** only on logged mowing/task state transitions; otherwise distinguish charging, error-bearing and unconfirmed sessions. Display observed elapsed time separately from **completed, bracketed working intervals**.
- Count a post-work recharge only from a transition into charging after established work activity; repeating the same charge state does not count as a second recharge. A charge signal without work evidence is not a recharge.
- Short error-free sessions with no confirmed work or charge activity (<=5 minutes) are hidden by default; a user toggle reveals them. Show their total and explicit restart/watchdog-related message counts separately. Short sessions are NOT proved reboots.
- Match log errors to the exact session before aggregating and split same error signature by its identified LF/RF/LR/RR motor or cutting drive. Ambiguous multi-wheel errors remain in UNKNOWN wheel group.
- Recognize explicitly labelled Mammotion public error codes from existing official ErrorCatalog.en.jsonl (for example left-front wheel overload code 113). Attach named unit and official description without displaying raw code or log excerpt. Never interpret unlabelled integers as error codes.
- Export session-centric JSON technician summary without raw source log lines or binary data. Full original robot logs stay intact, and 'Выгрузить и анализировать' still performs end-to-end analysis.

## Limitations
- A log-folder capture session is not necessarily an entire robot mowing job. Only verified work start/end and charge start/exit markers support working-duration/recharge metrics. Open intervals are explicitly incomplete.
- Numeric BlackBox payloads and vendor-independent physical motor telemetry are not yet comprehensively time-decoded. Error-free is not fault-free.
- Error counts mean matching log messages; incidents group repeated messages within 12 seconds. Charging cycles use state transitions rather than raw line counts.

## Validation
- Regression covers 3 sorted sessions including empty short session, verified 105-min mowing intervals, exactly one recharge despite duplicated charge markers, LF/RF split motor errors, RTK in the latest session, and manufacturer code 113.
- Windows GitHub Actions CI must pass before merging or publishing v0.60.0-test.