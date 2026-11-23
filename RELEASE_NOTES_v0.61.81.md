# LUBA Service Lab v0.61.81-test — group BMS telemetry

Experimental Windows x64 workshop test build. Physical robot verification is still pending.

- **Whole-group shares only.** Removed every individual wheel/knife BMS share bar. Instead show one estimated battery-side current and percent below the four-wheel group, and one below the combined two-knife group. Verified PDT control does not independently command wheels or knives. Existing individual **RAW** phase-current / speed / temperature readouts remain (RAW is not amperes).
- **Settled calibration.** Idle BMS baseline: 5-second sampling window. After each verified group starts (or a wheel test speed is commanded and confirmed), wait **3 seconds** for settling, then capture distinct fresh BMS-current samples for a **full 5 seconds** and use their arithmetic mean. At least two fresh readings are required; missing/charging/stale data aborts calibration through the established fail-stop path.
- **BMS progress bar = 0–6 A.** The scale is visualization-only and saturates visually beyond 6 A while the numeric BMS current remains uncapped. **The actual protective current threshold and fail-stop rules remain unchanged.**
- Estimated group current is the excess BMS discharge above the initial idle baseline. Wheel group estimates interpolate among measured commanded speeds; knife group uses ON/OFF calibration. Each group share is expressed as a percent of the **real total signed BMS discharge**, not renormalized to 100%. Group estimates are not measurement and cannot be used for safety decisions.
- Retained the previous 1.2 m/s maximum command, repeating knife ON/OFF, header progress, and full-width lift display.

GitHub Actions runs .NET planner/estimator regression, stress-specific UI/measurement guardrails, protocol/UI guardrails, and Windows x64 WPF publish. Validation on a shielded raised service stand is required before service use.
