# LUBA Service Lab v0.40.0

## Multi-robot tabs

- Active robot tab is intentionally compact: model + robot name/serial + close button.
- Inactive tabs become mini live dashboards with decoded robot state, SOC, BLE, Wi-Fi, 4G, VIO, LiDAR, RTK and an active-issue badge.
- Robot display names remove the redundant `Luba-` prefix where possible.
- The `+` new-robot button remains immediately after the final tab in browser style.
- Full warranty/service information is now available from the robot tab hover tooltip and is resolved from that tab's own workspace.

## Main robot header

- Robot model is no longer duplicated in the main panel; it lives in the tab.
- Decoded robot state moved from Field Monitor to the main panel.
- Unknown internal status integers are never shown as `КОД xx`; the UI uses `СОСТОЯНИЕ НЕИЗВЕСТНО` when no confirmed decoding exists.
- BLE/Wi-Fi/4G/VIO/LiDAR/RTK indicators remain in the main panel and are larger and easier to read.
- Battery and Notifications are grouped on the far right and have larger hit targets/readouts.
- Field Monitor's duplicate robot-state card is hidden.

## Current-only notifications

- The Notifications popup contains current active errors/warnings instead of a mixed transition log.
- Recovery/clear transitions such as `отклонение снято`, `ошибка устранена`, `состояние нормализовано`, `resolved` and `cleared` remove the current alert and are not presented as a new user notification.
- Queued toast messages are revalidated before display so an already-cleared problem is not shown later from the queue.
- Active issue count is shared with the robot tab/header state.

## Reliable progress bars

- Added `Controls/TelemetryProgressBar.cs`, a custom WPF-rendered progress element independent of the stock Windows ProgressBar template.
- GNSS AGCL L1/L2/L5 use a physical display scale of 0..70 and visibly fill from the actual live value.
- AGCL fill color remains tied to the same state/color logic as the numeric value.
- Stress Test stage progress also uses the same deterministic progress control.

## Error History / timeline

- `ВСЕГО СОБЫТИЙ` is an explicit reset target that restores the all-events view and timeline scale.
- Timeline has a real time X-axis with labels.
- Event markers are larger and easier to target.
- Events with the same node/time region are clustered and display a count badge instead of drawing unreadable overlapping points.
- Hover tooltip includes error name, exact local time, code, node and severity.
- Timeline header is simplified; zoom/hover help moved to an information tooltip.
- Error table keeps only useful columns and uses the available width with larger text/rows.
- Filter ComboBox popup items explicitly use black text on the light dropdown surface.
- Search/filter layout was compacted to avoid the former empty block below the timeline.

## Stress Test continuity

- Existing expanded live Stress Test cards, synchronized graphs, stage timeline and latency-aware RPM mismatch detection are preserved.
- RPM mismatch remains protected by motor ramp/grace time and consecutive-sample confirmation so ordinary telemetry delay is not promoted to a mechanical anomaly.
