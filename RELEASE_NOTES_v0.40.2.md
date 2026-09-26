# LUBA Service Lab v0.40.2

## AGCL progress-bar persistence hotfix

- Fixed AGCL L1/L2/L5 bars that filled correctly for a moment and then disappeared.
- Root cause: AGCL is sampled by a dedicated PDT diagnostic request about once per minute, but the generic 3-second streaming telemetry freshness watchdog was clearing the sample.
- AGCL now uses a separate 90-second sample freshness window, covering the normal 60-second poll cadence plus retry time.
- Disconnect/session reset still clears AGCL immediately.
- Stress Test positioning capture now uses the same AGCL sample freshness policy instead of dropping AGCL after three seconds.
- The custom `TelemetryProgressBar` remains responsible for deterministic fill rendering from `Value / Maximum`.
