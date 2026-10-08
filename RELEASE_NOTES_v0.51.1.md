# LUBA Service Lab v0.51.1

## Live validation — VA32XZEJ · 2026-10-08

This maintenance release updates the MamoSuite 2.10 service runner from real v0.51.0 capture evidence.

### Multipart MamoSuite responses
- MamoSuite factory commands can return an empty/acknowledgement MessageBus packet first and useful service data in later packets.
- The service runner now keeps a target-aware multipart collector keyed by command, sub-command and expected response sender.
- Empty ACK packets no longer terminate a factory test.
- Useful response chunks are accumulated before the verdict is calculated.

### Correct evidence states
- Missing required fields no longer become an automatic **FAIL**.
- Results now distinguish:
  - **PASS** — complete evidence satisfies the MamoSuite rule;
  - **FAIL** — required evidence exists and violates a confirmed rule;
  - **INCONCLUSIVE** — some evidence exists but the complete criterion is not available;
  - **NO DATA** — no useful response was collected.
- Multi-rule numeric tests no longer reuse a single scalar as if it satisfied several named fields.

### Motion tests
- Wheel, cutter, lift and scoped sub-cutter factory tests now wait for physical telemetry instead of executing SET → GET → DONE almost immediately.
- Motion tests receive a short physical settling interval before the first measurement.
- Cleanup remains guaranteed in the existing finally path.

### IR channel verdict
- Charging-station IR LEFT now requires exactly `ir0_pass:pass`.
- Charging-station IR RIGHT now requires exactly `ir1_pass:pass`.
- A PASS from one IR channel can no longer accidentally make the other channel pass.

### Connect Checking / PDT_INFO 54
VA32XZEJ returned an extended generation-specific 20-module set:
- PDT_4G
- PDT_4G_HUB
- PDT_WIFI
- PDT_IMU
- PDT_CAMERA
- PDT_LIDAR
- PDT_LIDAR_FUNC
- PDT_MCU
- PDT_IR
- PDT_BMS
- PDT_DEVICE_RTK
- PDT_LEFT_MOTOR
- PDT_RIGHT_MOTOR
- PDT_CUTTER_MOTOR
- PDT_LORA
- PDT_FRONT_BUMPER
- PDT_CHARGE_IC
- PDT_LEFT_PROTECT_KEY
- PDT_RIGHT_PROTECT_KEY
- PDT_LIFT_MOTOR

These rows are now first-class Connect Checking cards. The older 13-row set remains supported; module absence is not interpreted as FAIL.

### Additional live observations retained for testing
- 130/0 front-bumper channels are live-confirmed on VA32XZEJ.
- 130/9 returned real charging voltages/currents when docked.
- 130/6 IR is confirmed multipart.
- 130/10 C/N0, 130/41/42 ultrasonic, 130/47 rain, 130/92 chassis angle and model-scoped LiDAR tests remain subject to further live validation where this capture did not provide the complete expected payload.
