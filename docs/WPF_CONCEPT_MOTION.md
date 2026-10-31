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
