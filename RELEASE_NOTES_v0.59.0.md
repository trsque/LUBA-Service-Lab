# LUBA Service Lab v0.59.0 — Aggregate-based technician diagnosis

## Forensic Lab redesigned for workshop use
- Lists key aggregates: four individual wheel-drive positions, cutting drives, battery/BMS, charging station, RTK/GNSS, communication, controllers and unknown/unclassified groups when needed.
- Per-unit separate incident counts, error-message counts, problem kinds and frequency based on measured time span or affected sessions.
- Select a unit to see named interpreted problems only. Select a problem to see concise diagnosis, next checks, limits of cause attribution.
- No raw source log lines, binary BlackBox topics, protocol identifiers, file/line references or error codes in the displayed Forensic dashboard.
- An unidentified motor alert is not falsely attributed to any particular wheel.
- JSON export is interpreted technician summary, not the raw source or unredacted internal incident evidence.
- Fix v0.58.1/v0.58.2 file-dialog crash: NodesWindow is detached with its content reparented into the workspace; WPF CommonDialog.ShowDialog(this) fails. File Open and Export now use guarded WinForms dialogs.
- Keep full robot-archive download-and-analyze and offline ZIP/TAR.ZST support.
- Regression exercises LF motor classification, unknown motor side, RTK event, episode/message distinct counts and readable diagnostics.

## Diagnostic limitations
- No detected error is not proof of good hardware. Raw code occurrence does not independently prove the failed component.
- Generation-specific full BlackBox numerical decoding, motor command/actual-speed/load charts and pre/post service comparison remain future phases.