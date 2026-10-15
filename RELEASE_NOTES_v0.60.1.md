# LUBA Service Lab v0.60.1 — FULL/MINI preservation hotfix

## Fixed: compact ChatGPT export removed legitimate MINI contents
- The **only** excluded content is `*.raw` inside `MINI/.../sensorpub/`. No deletion of any other MINI/FULL source member is permitted.
- Preserve **all other MINI files**, including BlackBox `.record` across multiple robot log sessions, INS, IMU, RTK, GNSS, VIO and other folders. Non-sensorpub `.raw`, zero-length files and explicit empty directories are retained.
- Previously the repacker dropped all zero-byte files and did not write directory entries to the output ZIP, making portions of the MINI hierarchy disappear. Both issues are corrected.
- The original ZIP/TAR/TAR.ZST/TAR.GZ is extracted without any MINI-wide filtering. The source-file inventory is captured during extraction and compared with the staged files **before filtering**. If anything is missing or has a different length, packaging aborts rather than claiming success.
- ZIP output now contains all staged directories (including folders emptied by image RAW exclusion), with per-directory integrity validation. Multipart outputs carry the directories in the first part and verify the complete contents.
- TAR archive links/special entries that cannot be safely materialized cause explicit failure, not silent omission.
- Manifest reports retained directory count and retained empty-file count. Existing robot original remains unchanged.

## Regression
- Both ZIP and TAR.ZST fixtures include multiple MINI sessions/BlackBox directories, separate GNSS, INS, IMU, VIO, RTK files, unrelated `.raw` files, zero-byte files and empty folders.
- Confirm that only known `MINI/sensorpub/*.raw` files disappear, verify exact retained file bytes and count, and verify all expected MINI directories.
- Old FULL-only export and forensic session regression coverage remain in place.

## Caution
- The archive-size limit remains strictly <500,000,000 bytes per uploaded ZIP; multipart splitting never permits dropping unrelated files.
- For nested containers that still contain excluded sensorpub RAW, refuse misleading export rather than silently omitting that nested archive.