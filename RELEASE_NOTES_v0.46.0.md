# LUBA Service Lab v0.46.0 — MamoSuite 2.10 diagnostics

## Main change: complete service problem history

The user-supplied MamoSuite 2.10.1 Error Code Prompt demonstrated that the service application keeps both structured ErrorCode rows and timestamped generic fault/abnormal events. Earlier Service Lab builds de-duplicated an unchanged notification indefinitely, so repeated wheel-motor faults could disappear from the visible history.

v0.46:
- captures repeated identical problem events at a bounded 5-second cadence;
- changed faults are recorded immediately;
- repeated copies do not spam toast notifications;
- stores up to 2000 observed events per robot;
- adds **ВСЕ** and **КОДЫ ОШИБОК** views;
- ALL merges persistent ErrorCode memory with observed self-check/error/fault events and preserves separate timestamps;
- ErrorCode rows use the official catalog for name, recommendation and subsystem;
- generic self-check/fault rows do not pretend their self-check state is an ErrorCode;
- error table now shows timestamp, error, code, subsystem, recommendation and source.

## MamoSuite 2.10 service definitions added

- 130/10: C/N0 average + vehicle satellite count; service thresholds >=43 and >=90.
- 130/60: RTK AGC L1/L2/L5 reference range 0..70.
- 130/6 `ir_test`: canonical left/right station IR alignment result.
- 130/40: charging-current functional result `success:1`.
- 130/9: charger-to-IC and IC-to-battery voltage/current thresholds, evaluated only when numeric data is actually returned.
- 130/24: official Line/WAng acceptance ranges added to wheel diagnostics.
- 130/25: service RPM reference profiles documented/model-aware where mapping is available.
- 130/43: official height ranges added; no current criterion is fabricated because MamoSuite's test does not define one.
- 130/62 remains a legacy IR probe and cannot produce canonical IR PASS from ACK-only data.

## Safety/provenance

Only read-only definitions with a clear service payload are added as direct probes. Long-cycle ultrasonic and other actuator/debug commands found in the APK are documented but are not auto-enabled. Every PASS requires the expected data fields, not merely an ACK.

This is a technician preview until the new paths are exercised against a real robot and compared side-by-side with MamoSuite 2.10.1.
