# LUBA Service Lab v0.41.6

## Build fix
- Fixed nullable current handling in `SetMotorMetricReadout`.
- Cutting telemetry may pass unavailable calculated current without compile errors.
- Wheel telemetry can explicitly display N/A for unavailable current.
- No protocol/actuator behavior changes.
