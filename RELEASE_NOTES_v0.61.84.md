# LUBA Service Lab v0.61.84-test — stress duration, motor currents and compact dashboard

Experimental Windows x64 test release. Hardware validation on a guarded workshop stand is still required.

## Stress-test duration
- Presets are now **10, 20, 30, 40, 50, 60, 90 and 120 minutes**.
- Default selection and initial progress display are **10 minutes**.
- Removed manual duration entry.

## Motor-current display and calibration
- Visible motor cards and the overview current chart now show **negative consumption values in A**, without RAW labels.
- Prefer verified extended current channels averaged across the same settled **10-second window** (at least two fresh telemetry frames, absolute current at least **0.05 A**):
  - Left/right drive controller channels: `lWMExtCur` / `rWMExtCur`.
  - Left/right cutter channels: `lKMExtCur` / `rKMExtCur`.
- If a direct channel is missing, stale or near zero, use the corresponding BMS group calibration captured after **3 seconds settling + 10 seconds averaging**.
- The two wheel-side controller currents are split evenly across the front/rear wheel cards on that side; those per-wheel figures are explicitly approximate. The verified PDT control remains group-only (four wheels together, both cutters together).
- Raw phase-current telemetry (`WMCur`, `KMCur`) is not relabelled as amperes and is hidden from stress chart legends.
- The BMS distribution strip contains only labels inside its own segments. Each visible segment places percentage and negative amperes together; labels are hidden if the segment is too narrow.

## Layout and charts
- Lift card moved below the knife motor cards.
- Wheel, knife/lift and temperature blocks are compacted to fit in one row.
- Temperature chart now includes all four wheel-motor temperatures and both knife-motor temperatures.
- Stress chart legends are placed below their plots.
- Lift direct/estimated current chart values are also negative and displayed in A; unscaled raw lift phase current stays hidden.

## Safety and validation
- Direct/estimated display values do **not** replace the real BMS safety current, temperature, stall or emergency-stop checks.
- A missing current channel does not become a fabricated direct reading: the estimator uses the BMS group fallback when available, otherwise the value remains unavailable.
- No individual motor command was added. The PDT interface still operates the wheel group and cutter group.
- GitHub Actions validates the source contracts, BMS-current estimator, WPF chart rendering and self-contained Windows x64 EXE publication.
- Physical robot validation remains pending.
