# LUBA Service Lab v0.55.0 — Electronics visual diagnostic integration

## Electronics interface
- Four graphic diagnostic areas: Ultrasonic, Front Bumper, Rain Sensor and Control Buttons (STOP, HOME, UNLOCK, START).
- Animations are initiated **only after actual telemetry changes / genuine factory response**; absent data remains neutral. The button factory test result is a snapshot of observed transitions, not a claimed continuous key stream.
- Integrates original MamoSuite `rain` and `all_key` tests (plus `safe_key` where supported) into Electronics; preserves individual bumper and ultrasonic quick tests. The dangerous wheel-moving `ultra_1000` shortcut is removed from the quick sensor view.
- Standalone MCU/compute SoC and IMU metric cards are relocated into expandable detail of Connect Checking, preserving their actual status/detail bindings and IMU temperature.
- Connect Checking is a vertical list with hardware RAW, time, data source and manufacturer result distinct from live telemetry. Known unsupported LiDAR nodes for recognized no-LiDAR models are grey and disabled; missing `PDT_INFO 54` fields are **NO DATA**, not automatically NOT SUPPORTED.
- The separate MamoSuite 2.10 tab and workspace menu entry are hidden. OEM test services, descriptors and validation workflows remain in the project, as do all other service tabs.
- v0.54.2 END TASK at the bottom of Electronics and header Wi-Fi menu remain in place.

## Verification and limitations
- This package integrates firmware-backed sensors and existing verified factory workflows; it does **not** add a fictitious live original internal-process log, unauthorized cloud MQTT access, undocumented CAN commands or guessed RTK/AGLX engineering units.
- Real robot validation required for 4-zone ultrasound animation, bumper FL/FR mapping, STOP/START/HOME/UNLOCK manual factory test completeness, model gating and rain sensor transitions.
- Cloud remote full raw diagnostic stream, new unknown AGLX record IDs and additional high-risk factory tests stay research-only pending authorized access and verified transport.

## Security
- The functionality does not invoke undocumented motor commands for illustration, infer PASS from passive telemetry, or disable hardware STOP. END TASK still requires explicit operator confirmation.
