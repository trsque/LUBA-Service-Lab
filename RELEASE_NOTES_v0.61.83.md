# LUBA Service Lab v0.61.83-test — 10 s BMS calibration and embedded group labels

Experimental Windows x64 test release; hardware validation on a protected workshop stand is pending.

## Changes
- For every preliminary calibration measurement, BMS current is now averaged over a **full 10-second observation window**, instead of 5 seconds. This includes the idle baseline, each sequential wheel-group speed and the pair of cutter motors.
- Preserve the existing **3-second settling delay** after sending each wheel-group or cutter-group start command, before opening the 10-second observation window. Every value used must come from a distinct fresh BMS RX timestamp inside that window. Missing readings/charging conditions continue to invoke the safety fail-stop path.
- In the full-width **single stacked BMS distribution bar**, add prominent bold **black** text directly inside the blue wheel group and purple cutter group segments, e.g. `КОЛЁСА 56%` and `НОЖИ 28%`.
- The labels are automatically hidden in segments too narrow for legibility (measured in actual display pixels). The detailed group current and percentage remain visible in the legend.
- Keep grey unallocated/remaining BMS budget, error indicator if estimates exceed the actually measured BMS current, raw group percentages in the legend, current in amps, and all other compact cards including the lift below the temperatures on the right.
- No changes to motor control commands, maximum wheel speed, cutter duty cycling, calibration current sign, BMS protective thresholds or emergency stop. Bar segments and labels are informational only.

## Validation
The workflow validates source-level contracts, the existing .NET bench stress planner/BMS distribution regression, full WPF compilation and self-contained Windows x64 EXE publication.

**Live robot proof of safety and correctness is still required.** Use a physically guarded, lifted service test stand.
