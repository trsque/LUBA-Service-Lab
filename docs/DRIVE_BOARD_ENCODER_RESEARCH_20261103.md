# LUBA — Drive Board / Encoder Channel Reverse Engineering

Research checkpoint: 2026-11-03. Target: **raw sensor/channel evidence from physical motor controllers**, not a movement test or UI PASS state. This note **does not claim** that a per-wheel Hall/encoder counter is remotely readable yet.

## Scope and evidence levels

- Motor firmware: `luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota`, from `Luba-VS_1_30_29_26.zip`.
- H723 chassis MCU: `luba2_chassis_v5.1.2.1600(856231f35)_20260805123724.ota`.
- Later H723 firmware analysed separately: `luba2_chassis_v5.1.2.1607(b82065321)_20260827100548.ota`.
- Prior validation corpus: `Luba-VSANNCF3_20260921_115151.zip` (29 `mcu_nav_*.raw`), `Luba-VSANNCF3_20260921_161211.jsonl`.
- Proven H723 motor-board RX structure starts at SRAM `0x20005AC8`. This is **MCU-internal**, not an exposed BLE memory read.
- `0x190` AGLX record: six float32 phase-current RAW fields, four wheel temperatures, six board MOS temperatures, 36-byte payload with two trailing padding bytes. Parser accesses current left/right groups; `0x08051B8C..0x08051BC6` and `0x08051C48..0x08051C90` are promising H723 parse regions for received signed16 BE current / 10 transport conversion. The units are NOT validated amperes.
- `0x191` AGLX record: **two side-level wheel speeds**, two cutter speeds, wheel/knife command and control fields. It does **not** prove four independent encoder counts or Hall phase-bit states in the current exported schema.
- `mcu_proxy` logger path is `/dev/ttyS2` ('mcu-log', 1152000 baud), `/dev/ttyS1` ('mcu-data', 1152000 baud) -> `mcu_nav_*.raw`. No external authorized live-tail transport has been validated.
- Existing factory `wheelShow` / `knifeShow` expose measured speed/current/temp summaries, **not raw encoder edges**. `PDT_INFO 4` driver state and a named field do not prove motor or sensor presence. `PDT_INFO 50` previously returned all-zero motor values while ordinary telemetry was nonzero.
- H723 `wheelShowbybms\0` exact NUL-terminated candidate exists near `0x0805D65C`, but no live response was captured. `wheelShowby` is followed by non-string bytes, **never send guessed variants**.
- MessageBus `134/4` has never produced a verified extended motor response on the tested generation; do not assert its fields.
- Public `mctrl_driver.proto` (PyMammotion) exposes high-level motion, knife and session commands, **no raw Hall/encoder counter field**. This does not rule out a separate lower-level transport.
- Community LUBA 1 Hall-sensor service notes prove a Hall-based physical mechanism for that generation only; **do not extrapolate physical sensor type or pinout to LUBA 2/3**.

## Investigation sequence — firmware to independently evidenced channel

1. Obtain **unaltered source binaries**, not summaries: firmware archive containing BOTH motor controller and H723; preferably a readable `mcu_proxy` executable. Record SHA256 of all inputs, OTA header, vector table and firmware version.
2. Analyse motor-controller firmware at code base `0x08020000`: vector table, interrupt entries, GPIO/EXTI/timer input capture (possible Hall/encoder), PWM/commutation state, fault bits, sensor freshness timeout, and per-physical-channel feedback. Identify actual signals first, rather than presupposing a specific encoder.
3. Follow **producers** of sensor state and speed in motor firmware to its motor-board TX serialization. Establish which side and which physical motor correspond to each frame ID and field offset; identify sign, scaling, sequence and heartbeat fields.
4. Follow those exact received frames in H723 (not unrelated PDT output) into `0x20005AC8`, other RAM structures, internal health/self-check, and recorder. Determine whether raw feedback is retained or only speed is exported. Validate with multiple distinct captures.
5. Search validated **read-only** outbound routes: known PDT/info, existing reports, MCU recorder with authorized local access. Never infer a new live GET solely from an internal function/record name. If raw sensor signals never leave the controller, use a **passive high-impedance isolated bus capture on verified PCB test points** rather than unsafe protocol brute-force or firmware modification.
6. For each physical motor (LF/RF/LB/RB, left/right cutter, lift independently), distinguish evidence: controller online, sensor edge/state observed, sensor validity/freshness, calculated RPM/speed, phase current RAW, temperature, fault code, communication timeout. Firmware generations may have different channel counts.
7. Verify **channel disconnect/corruption** in a controlled service setup, preferably against a known-good device. A nominal `PDT_INFO state=1`, zero speed when idle, or field presence is never a sensor PASS.

## Required proof for a new live channel

For each proposed field provide: exact firmware + SHA256; function/address and field producer; bus frame ID; byte offset/length/endianness; source motor/board; read-only extraction path; real RX hex with timestamp and freshness; two contrasting sensor conditions; model/firmware compatibility. Distinguish `CONFIRMED LIVE`, `CONFIRMED INTERNAL`, `REVERSE-ENGINEERED ONLY`, and `UNVERIFIED`.

## Current blocker

The actual `Luba-VS_1_30_29_26.zip` / `luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota` bytes and clean `mcu_proxy` executable are **not present** in the current GitHub source tree or accessible working container. Previous reports confirm historical analysis, but cannot substitute for per-function reverse-engineering of the encoder receive/feedback implementation. Do not claim channel support before seeing those bytes and confirming on real robot.
