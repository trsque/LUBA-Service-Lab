# Capture analysis — Luba-VSDSFJAA — 2026-08-07

## Inputs

- `Luba-VSDSFJAA_20260807_124407.jsonl`
- `device_full_log.zip`
- `mini(1).zip`
- `Luba-VSDSFJAA_20260807_145503.jsonl`

## Confirmed

- BLE capture: 12:44:07–12:51:57 (+01:00), 865 decoded records.
- Robot continuously reported system status code 11 and battery 98→97%.
- The application sent battery/BMS, wheel, cutting and lift read-only requests three times.
- Direct full-log download completed successfully.
- No distinct decoded MessageBus reply followed these four commands in capture v1.

## Time correlation limitation

The current mini record covers 10:52:44–10:55:05, while full text logs reach about 11:31. Neither overlaps the BLE capture beginning at 12:44. Therefore numeric values found in those archives must not be assigned to the button presses.

## Protocol decision

Capture v1 stored only the BLE frame that happened to complete an assembled message. Intermediate FF02 notifications were omitted, and the `hex` field of an assembled RX record contained the final raw fragment rather than the full payload. This prevents reliable reconstruction of unrecognised replies.

Version 0.1.3 records:

- every FF02 notification as `RX-RAW`;
- every complete reconstructed message as `RX`, with the full assembled payload;
- descriptive names for every TX request.

## Capture v2 — 14:55:03

The second capture contains 1,647 JSONL records: 1,313 raw FF02 frames, 294 assembled RX packets, 39 TX packets and one META record.

The protobuf MessageBus wrapper is confirmed by real replies:

- wheel request at 14:55:12.943 returned four wheel speeds and currents at zero and all four motor temperatures at 24 °C;
- cutting request at 14:55:13.692 returned both cutter speeds and currents at zero;
- lift request at 14:55:14.253 returned position/height 70 and current 0 A.

The robot was stationary, so these zero speed/current values are internally consistent. No extended type-252 BMS response followed the battery requests. Correlation with the installed Mammotion Kit logs showed that the official utility enters PDT/factory mode before requesting `PDT_MOD_BATTERY`; capture v2 did not do that.

The capture also exposed a reassembly defect: every fragmented FF02 frame carries its own two-byte remaining-length prefix. For a 330-byte wheel response these prefixes were 330, 230 and 130. Version 0.1.4 removed only the first prefix and inserted `E600` and `8200` into the reconstructed payload. Version 0.1.5 removes and validates the prefix on every fragmented frame.

## Next controlled test

Build version 0.1.5, connect to an awake stationary robot, press **Battery / BMS** once and **Wheel motors** once. The expected result is a populated extended BMS card followed by an automatically recorded `Выход из диагностического режима PDT`; the wheel reply should appear as one clean decoded line without injected bytes.

## Capture v0.1.5 validation — 15:11 and 15:15

Both PDT mode commands returned `OK`, and extended type-252 BMS responses were decoded correctly. The charging capture showed `+0.82…+0.86 A`, `24.40 V`, capacity increasing from `7871` to `7875 mAh`, and stable cell values at `4.07 V`. This confirms charging even though `charge_plug_flag=0`; status inference must use current, capacity trend and BMS flags together.

Eight rapid manual BMS clicks produced eight successful PDT enable/close acknowledgements but only six BMS payloads because several cycles overlapped. Version 0.1.6 serializes all operations and replaces manual repetition with one automatic full cycle every 10 seconds.

## Capture v0.1.6 validation — 15:36

`Luba-VSDSFJAA_20260807_153648.jsonl` confirms that serialization works: 12 PDT opens, 12 detailed BMS replies and 12 PDT closes were recorded without a lost BMS cycle. Motor replies arrived within roughly 4–25 ms after each request.

The lift command was confirmed on the real robot. `liftMotorSet 20` returned `ok`; the reported position then moved through 70 → 65 → 30 → 25. `liftMotorSet 70` returned `ok`; the position moved back through 25 → 30 → 65 → 70. The mechanism needs tens of seconds for a full-range move, so version 0.1.7 polls lift position about once per second instead of relying on a single 700 ms readback.

The same capture confirms stable charging telemetry: 24.50 V, +0.77…+0.84 A, capacity increasing from 8162 to 8191 mAh, cells balanced within 10 mV, BMS 23 °C, BQ 27 °C and MOS 26 °C. This is another confirmed case where positive current and rising capacity identify charging even though `charge_plug_flag=0` and `charge_voltage=0.00`.

For real-time graphs version 0.1.7 separates the schedules: wheel/cutting/lift reads run about once per second, while BMS runs every 5 seconds to avoid keeping the robot continuously in PDT mode.

### 16:11–16:17 — режущие моторы и жизненный цикл PDT

Захваты `Luba-VSDSFJAA_20260807_161126.jsonl`, `...161431.jsonl` и `...161607.jsonl` показывают, что робот подтверждает вход `83/1` ответом `OK`, но версия 0.1.10 сразу закрывает PDT через `83/3` после каждого BMS-опроса. Команды `knifeSet 1 3000` в 16:16:44 и 16:17:03 отправлены уже вне PDT; контроллер отвечает `ok`, однако `lKMSpe`, `rKMSpe`, `lKMCur` и `rKMCur` остаются нулевыми.

В установленной Mammotion Kit 4.5.1.4 шаг подключения `pdt_set` сначала читает состояние командой `83/2`, затем включает режим через `83/1` и удерживает его до отключения. Успешный тест 17:37:57 в официальном приложении проходил в этой непрерывной PDT-сессии: через несколько секунд появились пусковые токи, затем обороты около 3000 rpm. Поэтому версия 0.1.11 использует тот же жизненный цикл, повторно проверяет PDT перед запуском и не объявляет тест успешным до появления фактического тока или оборотов.
