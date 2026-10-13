# LUBA Service Lab v0.56.2-test — WPF scrolling and 1-Hz stall fixes

This test release is based on v0.56.1 and focuses ONLY on the technician-reported periodic lag, including stutter while scrolling. No new motor command paths and no changes to robot firmware or diagnostic archive protocol.

## Source-grounded performance changes

- The 1-Hz health/freshness timer no longer repeatedly resets positioning indicators and signals after the positioning state has already been marked STALE/NO DATA. The previous routine touched dozens of text, dot, and animation properties every second even after the first reset.
- The battery/power freshness path no longer rewrites its WPF gauge/status elements on every subsequent timer tick after it is already stale. Fresh incoming BMS telemetry immediately resumes normal UI updates.
- Passive motor communications/driver indicators refresh when their freshness window transitions (including expiring), rather than recomputing all per-motor row/card styles on every unchanging 1-Hz timer. Actual incoming wheel/cutter packets still refresh those controls.
- The robot-tab header updates only when its actual robot name/model/SOC/work state/radio/notification status changes. A periodic health tick no longer rebuilds the tab title, icons and border for no reason.
- The chart renderer is now dispatched at BACKGROUND priority (instead of Render priority) and with a 350-ms cadence. Live samples and capture remain at their original frequencies; this affects *visual redraws only*. Charts outside the current ScrollViewer viewport do not schedule unnecessary repaint work, while their bounded diagnostic history still collects.
- Preserve diagnostic safety controls, actual motor/RTK/BMS sampling, connection watchdog, field read-only restrictions, log capture and onboard STOP behavior.

## How to test
1. Start v0.56.2-test and confirm the version in the title bar. The previously supplied log `Luba-VP6TC3AX_20261013_113720.jsonl` identifies application version **0.56.0**, so it cannot prove what is slow in v0.56.1 or v0.56.2.
2. Connect the same LUBA 2, keep automatic polling enabled, and slowly scroll the Field Monitor, Electronics and wheel/cutter/chart sections for a couple of minutes.
3. Compare an idle robot and one with a legitimate active diagnostic. Check responsiveness and whether telemetry remains correct.
4. If any stall remains, send a fresh `JSONL` from this exact test version. v0.56.1 already records a rate-limited `UI PERFORMANCE · slow health timer` or `slow telemetry flush` marker if those specific paths exceed 120ms. These markers do not cover all causes (e.g., individual chart rendering/OS/GPU layout delays); follow-up ETW/WPF profiling may be needed.

**Windows CI compilation/protocol tests are necessary but do not prove smooth scrolling on a particular GPU/Windows laptop. Physical app validation remains required.**
