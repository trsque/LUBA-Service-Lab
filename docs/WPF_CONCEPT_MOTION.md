# Approved WPF Service Control Dashboard — motion pass

This is a continuation of the approved 1410×687 dashboard concept in PR #66,
**not** the abandoned Three.js/WebView2 experiment (PR #67).

## Design
- Preserve the original six-card overview, central LUBA vector schematic, four motor
  cards, cutting-motor cards and diagnostic sidebar.
- Add six thin in-place WPF halos on the vector chassis: LF, RF, LR, RR, left
  cutter and right cutter. They pulse only when their respective `TelemetryGauge`
  is active from **fresh motor-specific** RX (wheel speed ≥ 0.01 m/s; cutter RPM ≥ 100).
- Unknown, stale, or stopped motor measurements remove the halo immediately.
- Halo colour is an activity cue only, not a motor health/PASS assessment. The
  source-independent RX dots and device-originated notifications remain separate.
- Continue using the existing WPF telemetry gauges for rate-sensitive movement;
  do not add another render loop, WebView, browser runtime or external assets.
- Correct the main-versus-extended cutter RPM timestamp pairing in the
  existing card and animation path, so a recent extended packet cannot reactivate
  an outdated main-speed value.

## Acceptance checks
- WPF XAML parses; native controls and telemetry field bindings still exist.
- No movement halo with missing or stale speed; fresh nonzero motion activates
  the corresponding halo without activating other motors.
- Fresh zero speed is an intentional stop, not missing data.
- Preserve full precision in recorded telemetry; visuals must not alter BLE,
  packet decoding, active service commands, or saved logs.
- A physical mower is still needed to verify proportions, directions and RX
  responsiveness on both LUBA 2 and LUBA 3.

## Next design passes
1. Refine the LUBA vector silhouette and wheel/cutter detail while preserving
   individual hit targets and firmware-specific sensor availability.
2. Make activity rings and cards more readable at 900p/1080p without shrinking
   text or introducing horizontal scrolling.
3. Add subtle per-measurement easing for SOC, temperatures and deck height,
   sourced only from actual fresh RX values.

## Iteration 2 — detailed native schematic (31 October)
- Added four independently animated tyre-tread overlays on the original top-down WPF LUBA schematic, with LF/RF/LR/RR labels.
- Translation direction follows signed wheel speed; animation period is bounded for readability rather than intended as a wheel-rotation measurement.
- Each tread is stopped immediately when its own `WMSpe` timestamp exceeds the 12-second freshness window or the measured value falls below 0.01 m/s. Other wheel fields cannot revive it.
- Added independent deck-lift RX dot (LIVE / STALE / NO DATA), with last measured millimetres in the tooltip. This is **not** a lift health test.
- Updated chassis seams and WPF card hover borders while keeping the approved Dashboard proportions, BLE, tests and logging intact.
- Added structural regression checks to `tools/verify_ui_architecture.py`; a Windows compilation smoke test does not publish a user EXE.

## Iteration 3 — interactive diagnostics on the original 2D schematic (1 November)
- Added eight keyboard/mouse accessible inspection targets to the **existing WPF** LUBA vector canvas: LF/RF/LR/RR wheel drives, both cutter discs, BMS module and deck lift.
- Hover outlines and a selected-node highlight identify the currently inspected component. A native WPF popup opens near the selected node. Clicking outside or the close control dismisses it.
- The popup updates from the existing dashboard refresh cycle, without new BLE requests, active diagnostics, motor commands or polling.
- Each wheel reports signed measured speed, firmware phase-current RAW and temperature using **independent** RX times (12 s TTL).
- Cutter data chooses actual primary/extended RPM/current/temperature fields based on their corresponding RX timestamps. It does not revive an older primary value based on a fresh extended packet.
- BMS shows voltage, current, SOC (25 s TTL) and battery temperature (30 s TTL); the deck shows its measured height and timestamp (12 s TTL).
- Missing, stale and live fields are labeled separately; LIVE RX is not a PASS result. Unsupported information is not fabricated.
- Original Professional Dashboard remains the only interface; no Three.js, WebView2, additional runtime, or 3D mode is reintroduced.

## Iteration 4 — active-error localisation and bounded Full HD scaling (2 November)
- Eight separate red dashed WPF outlines can mark LF, RF, LR, RR, both cutters, BMS and deck lift **only when a current unresolved robot-originated manufacturer error explicitly identifies that exact component**.
- Source is the workspace's active error snapshot plus explicit nonzero `SYS_TOAPP_ERR_CODE` notifications. Stored journals, resolved notifications and other numeric status IDs are never used for localisation.
- An intentionally narrow catalogue maps verified codes: LF 111, LR 131, left cutter 313/314/315/316/318, right cutter 323/325/326/328, lift 2711/2741/2742/2747/2748, battery system 2705–2709/2713–2716.
- Generic error 1028 (wheel motor unspecified), 1202 (cutting disk unspecified), routine low-SOC event 1005, RTK/vision/LiDAR/system errors and unknown codes do **not** illuminate an arbitrary hardware node. They remain in the normal errors journal and are counted in the unobtrusive active-fault summary badge.
- The existing read-only component popup now displays the matched active error code and name independently from the LIVE/STALE/NO DATA telemetry. Red means an active reported code, **not a proven failed part**; green means fresh data, **not PASS**.
- A bounded `Viewbox` change preserves the 1410×687 canvas, downscales freely for smaller layouts, and allows at most ~7% enlargement on 1080p screens (1510×738 limit). No horizontal scroll was added and no instrumentation changed.
- Added `tools/SchematicFaultRegression` with representative code/ambiguity tests, and a Windows verify-only job; no EXE publication and no changes to `main`.

### Safety
Fault overlays never run a motor, command movement, issue a BLE request, or infer that an error has been resolved. Clearing active error input clears the red highlight. Component-localisation is conservative and can be expanded only with validated manufacturer evidence.
