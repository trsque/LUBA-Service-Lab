# LUBA 1.30.31.19 — Stage 13: real motor computed telemetry into selector 3 (2026-11-04)

Source: actual user-supplied OTA binaries, offline, read-only.
- Motor v3.0.0.175, ATOJ 88,084 B SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`.
- H723 v5.1.2.1612, ATOE 418,168 B SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`.
- The standalone Stage 13 audit validated **35 exact motor Thumb instructions and 5 memory literals**, against both original OTA hashes. Mutated OTA failed the audit. Intel/ARM interpretation uses LLVM Thumb Cortex-M7 with VFP4 enabled.

## New positive direct dataflow link

TIM5 IRQ motor firmware has a routine that computes a derived value:

1. `0x0802D820` loads motor parent literal `0x240007C0` (at `0x0802D894`).
2. `0x0802D826` adds `0x6A0` to select second same-layout motor subobject, absolute `0x24000E60`.
3. `0x0802D82A` loads `float32 s1` from subobject `+0x1AC` = `0x2400100C`.
4. `0x0802D82E` performs `VADD.F32 s0,s0,s1`, `0x0802D832` `VCVT.S32.F32`, `0x0802D836` moves result to `r0`, and `0x0802D83E` narrows signed 16-bit.
5. `0x0802D840` loads literal `0x240036EC` from `0x0802D898`; `0x0802D842 STRH r0,[r1,#8]` writes the computed word to **`0x240036F4`**.
6. Motor selector-3 packet constructor `0x080226B8` loads the **same** buffer base `0x240036EC` from independent literal `0x08022808`; `0x080226BA LDRH [r0,#8]` reads **`0x240036F4`**. `0x080226BC` extracts high byte and `0x080226C2` inserts it into outgoing buffer.
7. `0x08031594` invokes the builder with selector 3. After the transmitter return compares equal to 1 (`0x080315AC`), `0x080315B8` loads `0x240027C0` from literal `0x080316C0`, and `0x080315BA` stores zero to `[r0,#0xF2C]` = **`0x240036EC`**.

**Established:** computed motor feedback RAM producer → diagnostic selector-3 packet field. **Not established:** physical CAN arbitration ID, Hall A/B/C raw state, CCR1-source relationship, physical wheel identity, or live external GET.

## Two related motor feedback float slots (conditional pointer provenance)

- TIM5 writes 32-bit result to parent `+0x208` at `0x0802D7C0`; in another path, `0x0802D7FC` reads it via VFP.
- TIM5 writes 32-bit result to parent `+0x84C` at `0x0802D786`/`0x0802D7F2`.
- These are both `+0x1AC` within the paired motor subobjects (A parent+0x5C; B parent+0x6A0). Some prior pointer-setting instructions are transformed, so assert absolute addresses only where the base survives.
- Data is floating point / derived. It is **not a raw count of Hall edges**.

## Crucial caution: proposed dirty-flag SET is NOT proven

In the TIM5 path `0x0802D85A` loads 1, `0x0802D85C` adds `0x1960`, and `0x0802D860` stores a byte at offset `+0xF2C`. But the intervening `0x0802D848` base LDR references `0x0802DC14`, which holds **`0xCC48684D` (code bytes)** instead of a trustworthy SRAM literal. Thus the assertion that TIM5 writes **1 to `0x240036EC`** is **unverified**. The independent read and subsequent clear of the buffer are proven.

The visible `MOVS #20`, `SDIV`, `MLS`, `BNE` sequence near `0x0802D730` supports a **modulo-20 gate in code**, but the intervening source path and tick frequency are unproven. Don't claim 20 ms/Hz.

## Reproduction and next gate

The conversation artifact `LUBA_STAGE13_TIM5_MOTOR_TELEMETRY_RE_20261104.zip` has the long Russian report, `stage13_motor_telemetry_audit.py`, exact evidence JSON and a mutation regression test. No proprietary OTA bytes are included.

Next source-level RE: trace `s0` in TIM5, identify if B motor float field originates from TIM3_CCR1 (not yet proven), find send-side CAN arbitration ID and receiver H723 unpacker. If the motor MCU does not export raw Hall transitions, avoid inventing a remote poll status.

No Windows EXE changes, no firmware patching, no motor commands.
