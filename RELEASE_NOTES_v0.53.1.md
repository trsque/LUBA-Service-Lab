# LUBA Service Lab v0.53.1

## One-click upload archive — strip MINI, verify real size

This release simplifies the ChatGPT-log workflow exactly around the 512 MB upload limit.

### Connected robot workflow
Press **PREPARE ZIP <512 MB**:
1. Service Lab downloads the full service archive from the connected robot into app-local temporary storage.
2. No source-file picker and no destination-folder dialog are shown.
3. The source archive is unpacked locally.
4. Payloads whose path/file token is **MINI** are removed.
5. Everything else is repacked into one ZIP with original relative paths preserved.
6. The ZIP is closed and its **actual on-disk size is checked**.
7. A prepared file is accepted only when it is below the safe 500,000,000-byte ceiling, leaving headroom under 512 MB.
8. The large temporary source archive is deleted after successful preparation.

### Important size behavior
- The application no longer trusts an estimated/uncompressed size.
- Size is checked only after the final ZIP has been completely written and closed.
- If the final ZIP is still >= 500,000,000 bytes, it is deleted immediately and the UI reports the real size and how much MINI data was removed.
- An oversized package is never presented as ready for upload.

### What is removed
- The compact workflow removes **only MINI payload paths/files**.
- It does not sample log lines, remove arbitrary diagnostic nodes, or perform the previous broad "main-log" filtering.
- Remaining source files are repacked as-is, preserving relative paths.
- A tiny `PACKAGE_MANIFEST.json` records source size, removed MINI paths/bytes and the upload limit.
- `CHATGPT_STARTER.txt` remains inside the ZIP with the deep forensic instructions for:
  - all-node inventory;
  - BOOT / WORK / DOCK / CHARGE / SERVICE / RECOVERY sessions;
  - exact timestamp correlation;
  - ±1 s / ±5 s / ±30 s / ±5 min event windows;
  - baseline/min/max/median and state transitions;
  - PRECURSOR → TRIGGER → PRIMARY EVENT → SECONDARY EFFECT → RECOVERY chains;
  - timestamp + session + source file + node evidence;
  - PASS/WARNING/FAIL/NO DATA coverage and root-cause ranking.

### No automatic external UI
- Service Lab does **not** open ChatGPT.
- Service Lab does **not** open Explorer.
- Service Lab does **not** copy a prompt to the clipboard.
- The "prepare from an existing archive" file-picker workflow was removed from the visible UI.
- The final path and size are shown directly inside Service Lab.

### Full raw export remains separate
**EXPORT FULL ARCHIVE** remains available separately.
That button keeps the original archive unchanged and still lets the user choose the destination folder.
