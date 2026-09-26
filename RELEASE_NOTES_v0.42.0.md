# LUBA Service Lab v0.42.0

## Confirmed motor telemetry

- Reclassified `lfWMCur`, `rfWMCur`, `lbWMCur`, `rbWMCur` from PDT `130/24 wheelShow` as the firmware-confirmed four wheel `MotorPhaseCurrent` values.
- Reclassified `lKMCur` / `rKMCur` from PDT `130/25 knifeShow` as `leftKnifeMotorPhaseCurrent` / `rightKnifeMotorPhaseCurrent`.
- Removed the obsolete cutter-current `K×7` scaling from live cards, charts, imbalance checks and Stress Test conclusions.
- Added real `lf/rf/lb/rbWMTemp` wheel-motor temperatures to the visible diagnostics.
- Stress Test now records and summarizes wheel/cutter phase-current maxima from the real firmware fields.
- MessageBus `134/4` remains disabled as an unvalidated transport.

## Lift, Battery and Charging

- PDT `130/43 liftMotorShowEnable` is treated as live height + lift-motor current on the validated legacy route.
- PDT `130/46` exposes `bat_level`, `bat_voltage`, `bat_current`, `bat_charge_state` and `bat_fw_identfy` to Battery diagnostics.
- Added PDT `130/9` Charging Info: `charger2ic_V`, `charger2ic_A`, `ic2battery_V`, `ic2battery_A` and `ic_T` where supplied.
- Charging Info is automatically polled on the same slow cadence as station temperature, keeping it away from high-rate motor traffic.
- Station temperature PDT `68` remains the canonical read-only route.

## RTK and Maintenance

- Extended `RIT_RTK` decoding/display with `pos_level`, correction age, latitude/longitude deviation fields, `top4_total_mean`, `co_view_stars`, `reset` and `rtcm_ready`.
- Nested RTK LoRa/MQTT/score messages are retained as compact raw protobuf summaries instead of guessed semantics.
- Added a visible extended RTK diagnostics card and graph values for the confirmed numeric fields.
- Added visible `RIT_MAINTAIN` mileage, work time, battery cycles, blade-used time and blade interval.

## PDT_INFO 252 read-only probes

- Added a generic `PdtInfoReq` request/response path through message type `252`, receiver `13`.
- Added manual module probes for `0 Modules`, `1 Version`, `2 Battrey`, `3 Keypad`, `4 DriverBoard`, `5 Bumper`, `6 UsageInfo`, `7 LoraRtk`, `8 Wifi_Ble`, `9 G4`, `10 Bus_Info`, `11 IMU_Info`, `12 Camera_Info`, `50 2-wheel`, `51 4-wheel`, `52 Drop/Collect`, `53 Battery`, and `60 RTK AGC`.
- Battery `53` is marked live-confirmed from Mammotion Kit. All other new module entries remain explicitly read-only/unconfirmed until a real response is captured.
- Decoder accepts repeated PDT data items and preserves their numeric text/data-state for inspection.

## Explicitly not implemented

- No separate PhaseCurrent PDT command: the real values are already present in `130/24` and `130/25`.
- No AGLX / raw `type=43,typeCommand=1,data=0x23` recorder route; that hypothesis is not supported by current evidence.
- No automatic MessageBus `134/4` extended-motor polling.
- Internal H723 MOS1/MOS2/MOS3 power-stage temperatures remain unresolved externally and are not synthesized.

No actuator protocol was broadened by this release; newly exposed module probes are read-only.
