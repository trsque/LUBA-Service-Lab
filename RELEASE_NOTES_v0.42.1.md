# LUBA Service Lab v0.42.1

Build-fix release for the v0.42 telemetry integration.

## Fixed
- Resolved CS0136 in `BleRobotClient.RequestFirmwarePdtProbeAsync` by separating the PDT_INFO response variable from the generic firmware-PDT response variable.
- Added the missing `NodesWindow.FormatMileage` helper used by the Maintenance live card.
- Added the missing `_lastImuTelemetryAt` field used by live IMU telemetry.

## Validation
- `tools/verify_protocol.py`: PASS.
- `tools/verify_ui_architecture.py`: PASS.
- Full Windows/.NET build must be run on a machine with the .NET SDK installed.
