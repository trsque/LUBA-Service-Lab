# MamoSuite 2.10.1.0 service findings

Source: user-supplied `MamoSuite_2.10.1.0.apk`. This document records only service definitions and UI/protocol evidence that were present in that APK. It is not a claim that every mower firmware returns every field.

## Error Code Prompt

The service app contains a 727-entry `error_code.json` with per-code product filters and presentation metadata:
`code`, `productKeys`, `showType`, `showWork`, `showTime`, `module`, `subModule`, `level`, localized implication and solution.

The Error Code Prompt UI combines more than a single current ErrorCode. A screenshot and AOT strings show structured ErrorCode records together with abnormal/fault/notification records (`errorCodeRecords`, `abnormal_records`, `iMsgFault`, `iMsgNotify`). Repeated generic faults are preserved as separate timestamped rows. Exact protobuf field numbers for every `iMsgFault/iMsgNotify` route are not established from this APK alone.

Concrete screenshot/database examples:
- 115 — “The Hall sensor on the left front wheel hub error”; restart the robot, contact after-sales if persistent.
- 1201 — “The robot is stuck”; robot needs help.

Service Lab v0.46 therefore:
- keeps persistent robot ErrorCode memory;
- keeps timestamped observed error/self-check/fault occurrences;
- no longer suppresses the same fault forever;
- provides **ALL** and **ERROR CODES** views;
- resolves live `SYS_TOAPP_ERR_CODE` values through the existing official catalog;
- keeps event source/provenance visible.

## Confirmed LUBA service definitions

### RTK / GNSS
`sat_cno`
- MessageBus: 130/10, empty payload
- expected `cno avg >= 43`
- expected `car satelites >= 90` (spelling preserved from MamoSuite config)

`rover_agc`
- MessageBus: 130/60
- data: `agc 1 5`
- `l1_avg`, `l2_avg`, `l5_avg`: 0..70

### Wheel test
`wheel_forward`
- 130/24 `wheelShow`
- set `wheelSet 1 0`
- expected `Line 0.8..1.2`
- expected `WAng -0.2..0.2`
- done `wheelSet 0 0`

`wheel_back`
- set `wheelSet -1 0`
- expected `Line -1.2..0.8` (exact service config)
- expected `WAng -0.2..0.2`

### Cutter
Profiles recovered from service configuration:
- profile 240/241: left +3400..+4000 RPM, right -4000..-3400 RPM
- profile 430: `KMSpe` 2800..3200 RPM
- profile 441: left +2800..+3200 RPM, right -3200..-2800 RPM

Service Lab shows these as model/reference criteria but does not mark a right motor FAIL merely from sign until raw-direction preservation is validated end-to-end.

### Lift
130/43 `liftMotorShowEnable`
- target 25 -> accepted height 20..25 mm
- target 70 -> accepted height 65..70 mm

The MamoSuite 2.10.1 lift tests define a **height criterion only**; no lift-current acceptance range is present. Service Lab must not invent one.

### Charging
`charge_info`
- 130/9, empty payload
- `charger2ic_V`: 24..28 V
- `charger2ic_A`: >= 1.3 A
- `ic2battery_V`: 21..26 V
- `ic2battery_A`: >= 1.3 A

Some live firmware tested previously returns ACK-only to 130/9. Service Lab evaluates the above only when the numeric fields actually arrive.

`charge_current`
- 130/40, empty payload
- expected `success:1`

`ir_left` / `ir_right`
- 130/6
- data `ir_test`
- expected `ir0_pass :pass` / `ir1_pass :pass`

This makes 130/6 the canonical IR alignment test from this service app. Existing 130/62 support remains explicitly legacy/unvalidated for LUBA alignment.

`station_temperature`
- 130/68 `getChargeStationTempture`
- service range 20..50 °C

## Additional service definitions not auto-enabled

The APK also contains ultrasonic, bumper, rain, tilt, 4G, LEDs, fan, collector/drop-grass, wiper and long-cycle tests. Some of them move wheels, actuate mechanisms, change device state or execute diagnostic shell commands. They are not automatically exposed merely because their configuration is visible.

Notably:
- per-port ultrasonic: 130/41 with fixed calibration payloads and expected `ULTRA_RESULT:PASS`;
- 1000-cycle ultrasonic: 130/42 and explicitly involves wheel movement;
- rain test writes `rainSet 1`;
- a 4G diagnostic route invokes `cat /tmp/mnet_nlink`.

These require separate safety/transport validation before inclusion.

## RTK state simulation names

Debug tooling includes simulation states BAD_LOCALIZATION=0, RTK_SINGLE=1, RTK_PSRDIFF=2, RTK_FIX=4, RTK_FLOAT=5. These are useful cross-check evidence, but they are simulation/debug enum values and are not automatically assigned to unrelated live numeric fields without transport-level validation.
