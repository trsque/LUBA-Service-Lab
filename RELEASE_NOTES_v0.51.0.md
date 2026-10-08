# LUBA Service Lab v0.51.0

## MamoSuite 2.10 Service Lab

This release turns the reverse-engineered MamoSuite 2.10.1.0 service configuration into a model-aware test laboratory. Command identity now preserves command, sub-command, receiver/target, payload and product scope instead of assuming that every `130/x` means the same thing on every mower.

### Runnable MamoSuite tests
- Complete 51-entry `funtion_test_config.json` source catalog is preserved in the UI. Safe/known mappings are runnable; unresolved or potentially mutating entries stay CATALOG ONLY until their model scope is proven.
- The separate `function_test_group_pool.json` is also retained as an UNMAPPED reference instead of guessing that its reused command IDs belong to current LUBA generations.
- GNSS satellite C/N0: 130/10, factory rules `cno avg >= 43` and `car satelites >= 90`.
- Front bumper left/right/center transition tests using official 130/0 fields.
- Per-port ultrasonic service tests using 130/41. MamoSuite contains two source variants: tuned payloads in `funtion_test_config.json` and generic 60–70 cm payloads in `funtion_test_group.json`; Service Lab preserves both instead of silently reconciling them.
- 1000-cycle ultrasonic durability test using 130/42, with both source variants retained. This remains a separate MOTION test and is never part of automatic polling.
- Rain sensor test using 130/47 with `rainSet 1`, MamoSuite range 0..0.8 and guaranteed `rainSet 0` cleanup.
- Chassis roll/pitch service tests using 130/92 with 4..15 factory range and `off_check` cleanup.
- 230-family lift safety trigger test with `keySet -> 130/95 -> keyClr`.
- Charging information/status, station temperature and station IR service tests. Both MamoSuite charge-limit variants are retained: the stricter function-config limits and the wider function-group limits.
- Button/safety-key/lift-trigger transition tests plus MamoSuite factory wheel, cutter and lift-motion checks with source thresholds.
- Model-scoped LiDAR sleep, EEPROM, temperature, PPS/sync, zero-angle and UART tests for the HM431 / 232 / HM442 / HM432 flows found in the APK.
- HM432 sub-cutter test is represented separately from LiDAR despite reusing 130/110, because its receiver and payload are different.

### Safety
- READ-ONLY tests can be run as a batch.
- MANUAL tests show the required technician interaction first.
- MOTION tests require the existing actuator safety confirmation dialog.
- Potentially mutating after-sale endpoints such as unbind, upgrade and upload remain CATALOG ONLY.

### Electronics
- Existing fast passive ultrasonic and bumper polling remains available.
- Official MamoSuite LEFT/MID/RIGHT ultrasonic and LEFT/CENTER/RIGHT bumper tests are available directly from the Electronics screen.
- The 1000-cycle ultrasonic test is explicitly marked as a motion hazard and cannot enter the fast polling loop.

### MamoSuite knowledge catalog
- Full PDT module symbol catalog, including MAIN/BACKUP BMS, PMU, SC8815, front bumper, LiDAR/LiDAR function, charge IC and cutter2.
- Full service-check point (SCP) catalog.
- Full QC test identifier catalog.
- After-sale endpoint catalog with read-probe vs catalog-only separation.
- Battery curve profiles from the APK retain their 100-point count and RAW X/Y extents as reference metadata; their X-axis physical semantics remain deliberately unassigned until live validation.

### Product profiles
- Embedded LUBA 4 AWD 3000 / 5000 / 10000 and LUBA 4 Pro AWD 3000 profiles are represented as APK-derived service reference profiles.
- MamoSuite lift/path/speed limits are displayed as reference data without claiming commercial availability.
- HM442 9.4 Ah is added to battery capacity matching.

### After-sale read data
- Remote profile loading now also attempts device activation-time and bind-status endpoints.
- A generic experimental endpoint probe is available only for read-oriented MamoSuite paths and requires the existing Mammotion Service authorization.
