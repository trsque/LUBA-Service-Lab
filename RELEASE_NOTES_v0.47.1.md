# LUBA Service Lab v0.47.1

## Live Connect Checking validation · Luba-VS57GPQ8 · 2026-10-07

The first real v0.47 capture confirmed the exact MamoSuite connection test.

- `PDT_MOD_CONNECTIVITY = PDT_INFO 54` — live confirmed.
- The test takes about **5.63 s** on VS57GPQ8, so the timeout is now 8 s.
- The response is one PDT data container containing 13 repeated `PDT_*` rows:
  - PDT_4G
  - PDT_4G_HUB
  - PDT_WIFI
  - PDT_CAMERA
  - PDT_MCU
  - PDT_IMU
  - PDT_IR
  - PDT_BMS
  - PDT_DEVICE_RTK
  - PDT_LEFT_MOTOR
  - PDT_RIGHT_MOTOR
  - PDT_LORA
  - PDT_ENCODER
- The speculative 54–59 sweep has been removed.
- Connect Checking now displays the exact MamoSuite PASS / FAIL / NONE result set.

## Decoder fix

v0.47.0 preserved only the first repeated dataMsg in a PDT_INFO data container after the new per-item state work. v0.47.1 preserves **all repeated field-1 dataMsg rows**, which also restores full PDT_INFO 4/7/9/60 decoding.

## Additional live-capture correction

MessageBus sub 6 is context-sensitive. A response starting with `mcu-data:` is now classified as **MCU Data**, not as Charging Station IR Alignment. This prevents guided MCU diagnostics from being shown as station-IR telemetry.

## VS57GPQ8 result captured

- 4G: FAIL
- 4G Hub: FAIL
- Wi-Fi: PASS
- Camera: PASS
- MCU: PASS
- IMU: PASS
- IR: NONE
- BMS: PASS
- RTK: PASS
- Left Motor: PASS
- Right Motor: PASS
- LoRa: PASS
- Encoder: PASS
