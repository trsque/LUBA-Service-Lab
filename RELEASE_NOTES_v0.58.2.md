# LUBA Service Lab v0.58.2 — Forensic archive resilience & one-click download

## Fixes
- **FORENSIC LAB:** new **«Выгрузить и анализировать»** button saves the connected mower's complete, unfiltered original service archive and then starts local Forensic analysis automatically. No ChatGPT repack filtering or loss of MINI/sensorpub image evidence. Existing network preflight and log receiver are reused.
- Show archive download progress and allow abort via the same Forensic Lab Cancel control; a cancelled or failed download never launches analysis.
- Show actionable exception type, message and source path on the Forensic screen, plus timestamped local diagnostic stack trace in `%LocalAppData%/LUBA Service Lab/Forensic Errors/`. Never upload error logs automatically.
- Fix potentially large `mcu_nav_*.raw` causing excessive RAM usage: the AGLX MCU decoder now streams binary frames through a 256 KiB sliding buffer instead of loading complete raw files into `MemoryStream`.
- Recognize ZIP archives which themselves contain TAR, TAR.ZST or nested ZIP source files; parse nested evidence up to a bounded size/depth, and report skipped nested files explicitly.
- On damaged individual ZIP members, keep the valid log findings while recording incomplete coverage and precise offending paths. Malformed top-level archives still show their actual exception, not a fabricated pass.

## Regression coverage
- Original ZIP and TAR.ZST forensic incident data, exact source evidence and events.
- Nested TAR.ZST inside ZIP and malformed nested ZIP with valid sibling log; retained findings + warning.
- Large streaming MCU RAW crossing a 256 KiB buffer boundary; preserved CRC-validated 0x190 motor temperature decode.
- Forensic download action wiring, source preservation and cancellation; Windows x64 self-contained EXE build.

## Scope
- This is an offline read-only analyzer. It cannot claim unknown binary payload values are measured motor current. Some damaged or unfamiliar formats remain incomplete and are explicitly marked as such.
