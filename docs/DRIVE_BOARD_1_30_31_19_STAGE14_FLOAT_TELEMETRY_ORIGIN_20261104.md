# LUBA 1.30.31.19 — Stage 14: TIM5 float scaling, telemetry lifecycle, Hall origin unresolved (2026-11-04)

Analyzed original user-provided motor and H723 OTA binaries **locally and read-only**. Motor 3.0.0.175 SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`; H723 5.1.2.1612 SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`. The standalone Python checker independently matched **44 exact Thumb instructions and five literals** to real OTA bytes, and passed original, deliberately modified, and truncated OTA regression tests.

## New proven calculation in motor TIM5

- Motor parent literal `0x0802D894` = `0x240007C0`.
- `0x0802D748 VLDR s0,[r0,#520]` loads parent `+0x208` = `0x240009C8` = **motor A subobject `+0x1AC`**.
- `0x0802D74C` loads literal `0x0802D8A0` = `0x49426000` = **float32 796160.0**.
- `0x0802D750 VDIV.F32 s2,s0,s1`, `0x0802D754 VSTR s2,[r0,#520]` write scaled value **back to A**.
- `0x0802D758` adds `+0x6A0`, then `0x0802D75C` reads B's matched `+0x1AC` at `0x2400100C`.
- A second TIM5 section `0x0802D7FA–0x0802D81C` also performs VDIV with the same constant and includes a candidate B-field store. But `0x0802D80C` is a nonsensical branch outside the OTA, so **full B-producer register provenance is not proven**. Do not assign RPM or Hall pulse count units to the 796160 divisor.

## Previously confirmed selector-3 producer-to-consumer with fresh instruction verification

`0x0802D820` loads parent; `0x0802D826` adds B stride; `0x0802D82A` loads float B at `0x2400100C`; `0x0802D82E` performs VADD.F32 with an unverified `s0` input; `0x0802D832` converts to signed integer; `0x0802D842` writes signed16 to `0x240036F4`. The selector-3 packet builder at `0x080226B8–0x080226BA` reads **that same RAM address**. Exact physical CAN arbitration ID is not known, and this is a **derived** metric, not demonstrated raw Hall capture.

## Newly identified separate internal counter and event byte

- `0x0802D864–0x0802D866` reads unsigned16 at `0x240036EC+2` = **`0x240036EE`**.
- `0x0802D868` loads decimal **100**; `0x0802D86A` is not reliably decoded, followed by `MLS` and conditional branch.
- On the conditional path, `0x0802D874–0x0802D878` resets `0x240036EE` to 0, and `0x0802D87A–0x0802D87C` sets byte **`0x240036ED`** to 1.
- This suggests a rate/cadence-related telemetry state machine, but **modulo 100 and timing units are not proven**.
- The distinct byte **`0x240036EC`** is cleared after a successful selector-3 send in the older Stage 13 producer. **Do not conflate `+0` and `+1` flags.**

## Preventing false Hall/encoder address matches

A separate function `0x08023DE6–0x08023E02` also uses VSTR at `[r4,#520]`, but it references **float32 32767.0** at literal `0x08023E30` and its base register `r4` cannot be proven to equal the TIM5 motor parent. A neighboring invocation `0x0802AC0C–0x0802AC10` passes `r4+0x124` into related configuration code. Numerically identical offsets in different object contexts are **not evidence of the same Hall capture field**.

## Diagnostic gate

**Confirmed**: TIM3 has Hall-compatible CH1/2/3 XOR + CC1/CCR1 hardware path (Stage 10); TIM5 scales a two-object derived float telemetry representation and feeds selector 3; separate event/counter fields exist. **Not confirmed**: `TIM3_CCR1 → +0x1AC` dataflow, physical Hall A/B/C channel identity, independent Hall health bit, on-wire CAN ID, remote read-only GET, or calculated-RPM units. No output should be labeled `HALL OK` / `ENCODER LOST` yet.

Full Russian report, byte-checked audit script, JSON with 44 verified opcode addresses / five literal addresses, and three real-OTA regression tests were generated in the conversation artifact `LUBA_STAGE14_HALL_FEEDBACK_DATAFLOW_20261104.zip`. No proprietary OTA bytes or EXE are included in the ZIP. No firmware patch, motor commands, CAN injection or EXE changes occurred.
