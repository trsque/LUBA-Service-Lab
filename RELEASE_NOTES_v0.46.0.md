# LUBA Service Lab v0.46.0

## MamoSuite 2.10.1.0 integration

- Added the Mammotion persistent error-ring layout used by `systemUpdateBuf` / `SYSTEM_ERR_CODE_ID=2`: buffer metadata is separated from repeated `[error code, Unix timestamp]` pairs.
- Repeated occurrences of the same error code are preserved when their timestamps differ, matching MamoSuite **Error Code Prompt** behavior.
- Live `SYS_TOAPP_ERR_CODE` events now use the error catalog title/recommendation and are debounced only for near-simultaneous transport duplicates.
- The header **Notifications** popup is now a persistent robot-event journal rather than a current-active-only list. Background history is imported without toast spam and live events still toast immediately.
- Live events and their later robot-memory copies are reconciled when they refer to the same occurrence.

## Charging / station diagnostics recovered from MamoSuite

- Added read-only **IR Align 6** (`130/6`, `ir_test`) with `ir0_pass` / `ir1_pass` decoding.
- Added read-only **Charge Check 40** (`130/40`) with `success=1` decoding.
- Documented MamoSuite Charging Info 9 service limits:
  - charger → IC: **24–28 V**, **>=1.3 A**
  - IC → battery: **21–26 V**, **>=1.3 A**
- Station Temperature 68 keeps the confirmed `getChargeStationTempture` request and now uses the MamoSuite factory service range **20–50 °C** for the high-temperature alert.
- Existing conservative behavior remains: an ACK-only Charging Info response is not shown as measured voltage/current.

## Safety

The MamoSuite 4G open/close service commands discovered in the APK are intentionally **not enabled**. They toggle modem/power state and are not needed for read-only diagnostics.

## Validation

The Windows CI continues to run protocol, UI architecture, live-capture, motor-presence, restore and self-contained x64 publish checks.
