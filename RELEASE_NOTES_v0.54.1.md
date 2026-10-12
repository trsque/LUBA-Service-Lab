# LUBA Service Lab v0.54.1 — MINI-removal and staging cleanup

## ChatGPT ZIP preparation
- Source TAR, TAR.ZST and ZIP entries under userdata/log/mini are excluded before extraction to staging, with a second filesystem filter as defense in depth.
- All excluded entry counts and uncompressed byte totals are reflected in PACKAGE_MANIFEST.json and the UI.
- Prepared ZIP files must pass post-write checks for MINI-free entry paths, preserved FULL log paths/lengths, and required manifest/charging forensic files. Multipart parts are checked separately.
- Supported nested archive containers containing another MINI path fail explicitly; no false success is reported.
- Only MINI payload is filtered, all other original data is preserved. Large results continue to split into uploadable parts.

## Large source archive retention policy
- The app-owned incoming TAR.ZST source is removed only after successful prepared ZIP verification.
- If preparation fails or is cancelled, source is preserved and its path shown.
- Full EXPORT FULL ARCHIVE, Desktop originals and other user-managed files are never deleted as a side effect.

## Regression coverage
- Synthetic real .tar.zst fixture includes userdata/log/mini and normal userdata/log/full journal files.
- A second test covers source ZIP.
- Both execute the actual archive packager and confirm MINI removal, byte counts and retention of non-MINI entries.
- Windows CI runs these tests before publishing.

Note: real customer archive Luba-VPSWU693 has not been supplied; live exact-file acceptance requires the technician to verify produced ZIP.
