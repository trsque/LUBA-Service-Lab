# LUBA Service Lab v0.50.0

## AI Diagnostics — robot archive first

- **Analyze connected robot** no longer sends the current live diagnostic snapshot/capture to AI.
- The application first requests and receives the real service archive from the connected LUBA through the existing local log receiver, validates that the downloaded file exists and is non-empty, and only then starts the OpenAI session.
- If archive download fails or is cancelled, the OpenAI analysis is not started.
- Selected local archives continue to use the same archive-analysis path.
- AI analysis uses GPT-5.6 Sol with Code Interpreter and the existing Mammotion/LUBA evidence rules.

### Long-running analysis reliability
- Responses now start in OpenAI background mode and are polled by response ID until completion.
- A long analysis is no longer represented as a user cancellation merely because one foreground HTTP request exceeded the previous waiting window.
- Explicit user cancellation and transport/timeout failure are reported separately.
- Best-effort Responses cancellation is sent when a real local cancellation occurs.

### Cost / usage visibility
- Completed archive analyses show archive size, elapsed time, input tokens, output tokens and total tokens.
- Model, Code Interpreter usage, response ID, source size and elapsed time are appended to a local AI usage JSONL history for real-world cost testing.

## Notifications

- Replaced the warning-triangle presentation with a round unread badge.
- The unread count is centered inside the badge and displays **99+** above 99.
- Opening Notifications marks the current events as read and clears the unread badge without deleting notification history.
- New robot notifications after that increment the unread counter from zero.
- Robot-tab unread status now uses unread events rather than the count of currently active faults.

## Electronics service checks

### Ultrasonic sensors
- Added **Repeat poll** manual refresh.
- Added **Automatic fast polling** for live service testing.
- Fast polling is serialized: a new request is not queued while the previous service probe is still running.
- Existing live PDT_INFO 4 channels remain: front-left, front-right, left and right.
- Missing data remains **NO DATA**, never an inferred hardware FAIL.

### Front bumper
- Added a dedicated front-bumper service card.
- Added manual repeat poll and automatic fast polling.
- The read-only PDT_INFO bumper response is shown as RAW until live evidence confirms field/state semantics.
- The UI does not invent FREE/PRESSED/PASS/FAIL mappings for unknown raw values.
- When ultrasonic and bumper auto-polling are both enabled, requests alternate instead of being stacked concurrently.

## Battery / BMS

- Removed the visible **PDT_INFO 53 raw table** from the Battery workspace.
- Detailed BMS collection remains enabled internally.
- Useful received values continue to populate the existing Battery cards:
  - main pack values;
  - cells and balance;
  - temperatures and protection;
  - battery resource/capacity/SOH/cycles;
  - BMS identity;
  - charge/FET/limits/AFE.
- Unconfirmed raw fields remain available internally for captures/reverse engineering instead of cluttering the service UI.

## Cutter test

- Hid the visible **Firmware Cutter PDT 25** technical panel.
- Confirmed 130/25 knife telemetry remains active internally and continues to feed the normal cutter cards, RPM/current logic and diagnostics.

## Workspace navigation

- Added vertical scrolling to the left navigation menu.
- The menu supports normal WPF wheel/touchpad/scrollbar scrolling while the main content remains independent.
