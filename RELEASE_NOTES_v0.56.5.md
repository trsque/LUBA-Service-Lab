# LUBA Service Lab v0.56.5-test — LUBA 3 battery SOC and Connect Checking compatibility

## Field evidence

The supplied **Luba-VAG25P2T_20261013_152031.jsonl** capture was created by **v0.56.3**. It contains 77,823 JSONL events (RX/TX and UI markers). The robotic firmware returns these relevant confirmed messages:

- `PDT_INFO 2`: `battery_soc:81 battery_state:0` at 15:20, then `battery_soc:78 battery_state:0` in later replies (e.g. 15:49, 16:11, 16:24). Voltage, amperage, cell voltages and detailed battery temperature **were not in this response**.
- Explicit `PDT_INFO 54` Connect Checking requests at 17:39:24, 17:39:41 and 17:42:01 without a matching `PDT_INFO 54` reply. The robot **did respond to `PDT_INFO 4`** with `fl_wheel_motor_state`, `fr_wheel_motor_state`, `bl_wheel_motor_state`, `br_wheel_motor_state`, `cutter_motor_state`, `lift_motor_state` and `soc2mcu_heart`. These are raw state codes, **not independently verified hardware PASS/FAIL codes**.
- A `UI PERFORMANCE` marker at 15:20:47 reports a slow WPF flush of 1037 ms, primarily `robot_state=1027ms`. This was around initial firmware/profile discovery, **not proof of a repeated one-second stall for the entire capture**. v0.56.3 and v0.56.4 had already introduced identity-change guards; continue measuring real UI responsiveness on target Windows hardware.

## Corrections

1. **Correct LUBA 3 battery reporting.** `battery_soc` is now mapped to the canonical `level` and the explicit `bat_level` in a typed BMS snapshot. The battery card can display the actual available percentage. Unknown detailed values (V, A, cells) remain missing/NO DATA and are not fabricated.
2. **Avoid redundant background detailed-BMS calls.** A PDT_INFO 2 reply containing only SOC and battery state is a **partial result**, no longer classified as a full detailed-BMS success. Detailed background discovery is disabled for that BLE session after the partial fallback; regular read-only SOC and state polling remain active. The manual re-probe button still allows a new detailed attempt.
3. **LUBA 3 Connect Checking gracefully degrades.** The app first tries the existing factory `PDT_INFO 54` direct health list. If a Generation 3 robot fails to reply, it requests the separately observed read-only DriverBoard `PDT_INFO 4` instead of reporting a confirmed but nonexistent PDT54 response. Available raw wheel, cutter, lift and MCU states are displayed individually with their actual source and timestamps. Previously captured genuine battery values provide a limited BMS line. None is automatically labeled health PASS/FAIL without an OEM status legend.
4. In LUBA 3 fallback mode, only nodes with real reported hardware or live evidence appear in Connect Checking; unavailable data stays UNKNOWN, not an invented FAIL or a claim that hardware is absent. A delayed PDT_INFO 4 response can populate the view later.
5. Regression assertions were added for the captured LUBA 3 response fields, partial-vs-full BMS behavior and firmware-specific connectivity fallback.

## Not in scope / hardware acceptance

- Full detailed battery voltage/current/cells remain unavailable from `PDT_INFO 2` in the supplied capture; firmware-specific confirmed responses are needed before promising those measurements.
- A direct MamoSuite `PDT_INFO 54` PASS/FAIL health matrix is not available on this captured LUBA 3 firmware. Partial DriverBoard state is **not** a replacement OEM hardware validation verdict.
- This patch does not send power pulses to the wheels or exposed cutting disks. Unverified BLE timing is not a certified on-controller fail-safe.
- Actual scrolling, RX response ordering and LUBA 3 battery presentation must be verified on a real robot after Windows build. The log was recorded using **v0.56.3** and must not be misrepresented as validation of v0.56.5.
