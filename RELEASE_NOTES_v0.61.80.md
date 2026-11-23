# LUBA Service Lab v0.61.80-test — workshop stress monitor

**Experimental, Windows x64. Hardware bench verification is pending.**

## Changes
- Max wheel-command slider defaults to 100%, corresponding to a verified PDT wheel command ceiling of 1.2 m/s (actual speed may be thermally derated).
- Knife motors now cycle together (approximately 28 seconds ON / 14 seconds OFF in seven-second profile phases). There is no verified independent knife control.
- Removed the old adaptive-bench heading/subheading and duplicate 'main load' progress tile. Stress duration progress and time now appear in the top header.
- Full-width lift-position bar in the cutting/lift column; BMS current/limit bar below four wheel cards.
- Added separate motor-card BMS share bars and percentage labels.

## Preliminary BMS calibration (before the configured stress duration)
1. Read three **fresh**, distinct BMS idle samples with actuators OFF.
2. Exercise the **verified four-wheel group** on several commanded speeds, from 0.3 m/s up to the selected maximum (up to 1.2 m/s); record signed BMS discharge-current deltas after each speed settles.
3. Stop wheels. Exercise the **verified two-cutter group** ON, record its additional BMS discharge draw, then STOP.
4. Keep BMS current samples in their signed discharge convention; refuse charging or stale readings. Safety fault checks, motor-group isolation and fail-stop still apply during calibration.
5. Begin the configured stress-duration timer **after** calibration. Display interpolated group-current estimates and their *equal-split per-motor approximation* as a percentage of total actual BMS discharge current. Current shares are **not force-normalized to 100%**.

## Physical and telemetry limitations
- The current verified PDT protocol provides only a common speed command for all four wheels and one ON/OFF command for both cutters. This software **cannot command each motor separately**, so individual motor currents cannot be calibrated one-by-one using the requested method.
- The displayed per-wheel estimates are group delta / 4, and per-cutter estimates are group delta / 2. These are **ESTIMATES**, not independent measurements, and are explicitly labeled on the UI.
- Wheel MotorPhaseCurrent and knife MotorPhaseCurrent telemetry are RAW values; they are **not calibrated battery-side amperes**. The dashboard keeps them separately labeled RAW.
- BMS estimates may deviate during simultaneous loading, low SOC, voltage/temperature changes, acceleration or stalls. Safety shutdowns use **real total BMS current and real safety telemetry**, never synthetic per-motor estimates.
- Verify wheel speed and knife ON/OFF/STOP, BMS sampling and emergency behavior on a protected raised workshop rig before routine use. Never test with accessible blades or loose cables.

## Verification
- BenchStressPlannerRegression now covers 100% speed reachability, repeating knife ON/OFF and BMS estimate/sign/normalization policies.
- Windows WPF compilation and automated release checks are enforced by GitHub Actions. No physical robot test has been performed by this release note.
