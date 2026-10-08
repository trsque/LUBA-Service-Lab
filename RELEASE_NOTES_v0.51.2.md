# LUBA Service Lab v0.51.2

## Live validation — LUBA 3 VA32XZEJ · 2026-10-08

This release is based on the second long v0.51.x live capture and focuses on LUBA 3 battery diagnostics plus factory-test timing.

### LUBA 3 battery / BMS
- Confirmed that the battery itself is live and readable on VA32XZEJ through MessageBus **130/46**.
- The live packet identifies the BMS as **BmsBwCd6S5P** and provides pack voltage, signed current, SOC and charge state.
- Added a dedicated **BW 6S5P · LUBA 3** BMS family profile. The identifier alone does not imply cells, temperatures, SOH or cycle count.
- Confirmed that this firmware accepts PDT battery module **53** but does not return the detailed `pdt_data` expected by older BMS generations.
- Detailed BMS now waits for a real BMS payload instead of treating the request echo/ACK as data.
- On LUBA 3, when type 53 yields no detailed payload, Service Lab tries the MamoSuite legacy read-only battery enum **PDT_INFO 2** once as a discovery fallback.
- If neither path yields useful detailed data, background detailed-BMS polling is suppressed for the remainder of the BLE session. Manual **Refresh detailed BMS** resets the suppression and retries discovery.
- Standard 130/46 battery telemetry remains active regardless of detailed-BMS support.
- The Battery page explicitly states when the LUBA 3 detailed channel is unavailable instead of showing the entire battery as missing.
- Live **130/9 Charging Information** now also appears in the Battery charge path card: charger→IC V/A and IC→battery V/A.
- Missing cell voltages, temperatures, SOH and cycles remain NO DATA; no values are estimated or fabricated.

### Factory lift tests
- Live testing proved 130/43 lift control/telemetry is functional, but an 8-second test window was too short for a full 70→25 mm or 25→65 mm travel.
- Lift factory tests now receive a **25-second** evidence window.
- Other motion tests retain a shorter bounded service window.
- Cleanup still runs in `finally` so lift/wheel/cutter stop/disable commands are preserved on success, failure or cancellation.

### Chassis / IR / bumper
- Chassis roll and pitch 130/92 are live-confirmed on VA32XZEJ; the capture produced values inside the MamoSuite 4…15 factory interval.
- Charging-station IR 130/6 remains multipart and returns channel-specific RSSI/statistics/pass fields.
- Front bumper 130/0 transitions remain live-confirmed.

### Rain and ultrasonic
- The LUBA 3 rain command can return the explicit text **rain test fail**. This is now classified as a real FAIL instead of INCONCLUSIVE.
- Explicit `ULTRA_RESULT:FAIL` and `UltrasonicTest:FAIL` are also treated as actual failures.
- PDT_INFO 4 value **65535** for ultrasonic channels is displayed as **65535 RAW** / special-limit value and is never rendered as a physical distance.

### Still under live validation
- 130/10 C/N0 on this test setup did not return the expected named C/N0/satellite payload.
- Some HM442/LUBA 3 LiDAR factory commands returned no useful payload or scalar values outside the APK-defined criteria.
- 130/41 ultrasonic service test did not yet return the expected `ULTRA_RESULT` payload in this capture.
- These paths remain conservative: no alternate command or PASS state is invented without live evidence.
