# LUBA Service Lab 0.58.0 — LOCAL FORENSIC LAB (initial implementation)

## Implemented
- New **FORENSIC LAB** tab operates completely offline on a user-selected full ZIP, TAR.ZST, TAR, loose log file, or extracted log folder. An archive downloaded from a connected robot is automatically offered as the analysis source.
- **Evidence-first incident engine**: streaming text parsing with bounded evidence storage, timestamp and session reconstruction, named subsystem fault signatures for motors/chassis, RTK/GNSS, charging/BMS, connection and system failures; separate raw occurrence counters and time-clustered episodes (12-second gap).
- Each incident lists original filename, line number, timestamps, original text, related ±25-second incidents and neighboring ±20-second log parameters. Includes explicit recommendations as checks/hypotheses, not invented root causes.
- MINI BlackBox topic counts from verified framing (topic-NUL, timestamp double, uint32 payload length), without claiming undocumented payload fields are physical units.
- Exposes scan/coverage statistics, unparsed sensorpub images and other binaries; archive original never modified. Results can be exported locally to JSON. Preview contains original log lines; review before sharing.
- ZIP and TAR.ZST regression fixtures include repeated motor errors, RTK correlation, voltage/speed context, BlackBox topics, exclusion of encoded images and cancellation.

## Known limitations / next milestones
- Current engine is initial **Event/Session Forensics**. It does not yet resolve full BlackBox numerical GNSS/INS/IMU payload, map specific MCU raw motor commands against actual wheel currents/RPM over time, or compare before/after repair history.
- Incident counts are incomplete if evidence caps are hit, as explicitly warned. No text log is treated as a live connection.
- Fault signatures are conservative; an error code does not, by itself, prove failed hardware. Unknown timestamps (including 1970 resets) are not used as real chronology.
- Local analysis is read-only: no actuators, blades or motors are commanded.

## Verification
- Run Windows GitHub Actions CI, archive/forensic regression tests, and app single-file publish before merging or publishing EXE.
