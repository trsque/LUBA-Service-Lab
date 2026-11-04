# LUBA 1.30.31.19 — Stage 8: Real Motor MCU Fault-State Origin (2026-11-04)

**New analysis is performed against the actual user-uploaded motor and H723 OTA binaries, not synthetic frames.** Full report, verified instruction listing and Python verifier: `LUBA_STAGE8_MOTOR_STATUS_REAL_FIRMWARE_20261104.zip` delivered as a conversation artifact.

## Verified inputs

| OTA | Bytes | SHA256 |
|---|---:|---|
| Motor v3.0.0.175 / ATOJ | 88084 | `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813` |
| H723 v5.1.2.1612 / ATOE | 418168 | `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4` |

Flash base `0x08020000`, 32-byte OTA headers.

## New verified linkage — timer interrupt to motor status-bit consumer

- Motor vector slot **66** = `0x0802D6FD`, Thumb entry `0x0802D6FC`: external IRQ **50**, TIM5 per STM32H7 IRQ map.
- ISR code `0x0802D71C` loads literal **`0x240007C0`** from `0x0802D894` into `r0`.
- `0x0802D71E`: verified `BL 0x0802A2EC`.
- In called function `0x0802A32A`: verified `BL 0x0802E8F2` with parent motor context in `r0`.
- `0x0802E8F2` reads status bytes/halfwords from `[r0,#0x688]` and `[r0,#0xCCC]`, extracting individual bits. Frequency and runtime reachability of every branch are NOT proven. TIM5 is **not** itself evidence of Hall/encoder hardware.

## The two same-layout internal motor subobjects

With `r5 = motor_context = 0x240007C0`, function `0x0802A2EC` passes two distinct subobject addresses:

| Site | Expression | Absolute |
|---|---|---|
| `0x0802A2FC` | `r5+0x5C` | `0x2400081C` |
| `0x0802A310` | `r5+0x6A0` | `0x24000E60` |

The two status sources read at `+0x688` and `+0xCCC` are **both at +0x62C relative to these respective subobjects**:

- `0x2400081C+0x62C=0x24000E48` = parent `+0x688`.
- `0x24000E60+0x62C=0x2400148C` = parent `+0xCCC`.

This strongly suggests **two separate internal motor channels with a matching status-field layout**, NOT proof of their physical wheel labels.

## Important correction of earlier six-status-word interpretation

The selector-`0x04`, 8-byte packet builder `0x0802269C` reads:
- First 16-bit value: `0x0802277C` loads `0x240034A8+0x52` = **`0x240034FA`**.
- Second 16-bit value: `0x080227B0` loads parent `0x240007C0+0xCCC` = **`0x2400148C`**.
- A third value appears to reference `+0x688`, but its instruction/register provenance at `0x080227CC` is visibly altered: **do not claim confirmed**.

At `0x0802E8D8–0x0802E8E0`, the motor firmware forms `parent+0xCE8+0x2000+0x52` = **exactly `0x240034FA`** and stores a halfword there. The same nearby control logic checks both motor source bitfields. This is strong evidence that the first word is a **separately maintained, derived/aggregated status** rather than an independent third motor's encoder count. The full update algorithm is not reconstructed due transformed bytes.

Thus, **"three words per side = three physical motors" is unproven and likely misleading**. Do not use it to claim six encoder channels or all healthy.

## Specific paired source bit tests verified by instruction bytes

| Source bit | A read location | B read location |
|---:|---|---|
| 0 | `0x0802E97E` | `0x0802E988` |
| 3 | `0x0802E932` | `0x0802E93C` |
| 4 | `0x0802E958` | `0x0802E962` |
| 8 | `0x0802EA3E` | `0x0802EA48` |
| 9 | `0x0802EA18` | `0x0802EA22` |

Related output mask operations include `BIC #0x10` at `0x0802E972` and `BIC #0x40` at `0x0802EA32`. These do NOT prove the sense/meaning of any bit. Other positions are partially present in altered machine code.

The code near `0x0802B64C–0x0802B668` and `0x0802C922–0x0802C93E` also explicitly modifies source bit **0x0400** in mode/state paths; never assume `0x0400` means disconnected encoder.

## Next high-value target

Trace writers of individual bits at each subobject `+0x62C` back to PWM, rotor-angle acquisition, timers, fault-protection logic and control algorithms. Correlate with passive, isolated bus captures if needed. **No physical Hall/encoder status, remote GET, CAN arbitration ID, or motor-to-wheel mapping has been verified yet.**

Research was read-only, offline, and did not alter the Windows EXE or robot firmware.
