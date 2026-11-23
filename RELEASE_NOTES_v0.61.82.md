# LUBA Service Lab v0.61.82-test — compact stacked BMS bench dashboard

**Experimental Windows x64 prerelease; physical motor-stand validation pending.**

## Display revision

- Replaced the previous **three separate** progress bars (wheel group, knife group and total BMS current) with **one full-width cumulative segmented bar** directly under the motor/temperature/lift dashboard.
- Blue = estimated four-wheel group current; purple = estimated two-knife group current; grey = remaining measured BMS discharge not explained by those estimates.
- Each coloured bar width is its group's estimated current as a **percentage of the CURRENT observed whole-pack BMS discharge** (not the former 6 A visualization scale). The actual BMS current remains visible in amperes at the right of the bar.
- Under the bar, a compact colour-key gives each group's estimated amperes and individual **group** percentage. There is **no invented per-motor BMS current**.
- If some groups lack calibration, grey means **unallocated**, not confirmed electronics consumption. When modelled group amps sum to >100% of the observed BMS amps, actual computed group percentages are **preserved** in the legend, the visible segments are clipped to the 100% boundary, and an explicit warning appears. No fake normalization.
- When BMS is charging, nearly zero, stale/invalid, the bar shows missing BMS data instead of made-up percentages.

## Compact layout

- Four wheel cards remain in the left column in a tighter 2×2 layout, keeping real speed, phase current (RAW) and temperature per wheel.
- Two knife cards now fit side by side in a tighter centre column, keeping RPM, phase current (RAW), and temperature.
- Seven temperature readings are arranged in a right-side two-column mini-grid.
- The **lift card is moved to the right column, immediately below temperatures**, full column width.
- The single stacked BMS bar sits **below all three top columns** and above the existing detailed telemetry graphs.

## Preserved behaviour and safety

- Motor test control remains the verified group-only PDT protocol; no independent wheel or knife current measurement is claimed.
- The earlier settling and initial calibration remain: 3 seconds waiting after starting a motor group followed by 5 seconds averaging distinct fresh BMS samples, with multi-speed wheel-group calibration.
- Wheel command limit 1.2 m/s and periodic cutting ON/OFF profile are unchanged.
- The new segmented bar is **visualization only**. Protective battery current limits, sensor fault handling, and physical-stop requirements are unchanged.
- CI exercises layout guardrails, BMS aggregation tests, current-model overbudget handling, .NET/WPF build and Windows self-contained single-file release.

Test only with mechanically guarded lifted robot and an effective external emergency stop. Automated build checks are not a substitute for a live hardware validation.
