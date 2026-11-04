# LUBA 1.30.31.19 — Stage 9: Status bit 10 is software-mode dependent

Checkpoint date: 2026-11-04. **This pass used the authentic two user-uploaded OTA binaries**, not synthetic data. It is offline and read-only: no CAN injection, firmware writes, or robot commands.

## Input hashes

- Motor 3.0.0.175, `ATOJ`, 88,084 B: `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`.
- H723 5.1.2.1612, `ATOE`, 418,168 B: `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`.

The automated audit verified 38 precise Thumb instruction sites against OTA bytes and performed a whole motor-image census of directly encoded loads/stores for offsets `#0x688` / `#0xCCC`.

## New high-confidence discovery

Two motor firmware functions reference **the same software state byte** in SRAM `0x2400000C`. Its address occurs as a 32-bit literal at **both** `0x0802B6AC` and `0x0802C990`.

Function around `0x0802B5F8` compares the state byte against `1`, `2`, and `3` at `0x0802B5FC`, `0x0802B61A`, `0x0802B648`. In its state-dependent path `0x0802B644..`:
- `0x0802B64C` reads motor-status A, parent `+0x688`.
- `0x0802B650` applies `BIC #0xEE00`, a mask including bit `0x0400`; instructions between the mask and status-A store are altered.
- `0x0802B658` stores motor-status A.
- `0x0802B65C` reads status B, parent `+0xCCC`.
- `0x0802B660` applies `BIC #0x400`; `0x0802B664` adds `0x400`; `0x0802B668` stores status B.

A separate function `0x0802C922..` also performs A-side clear-`0x0400` / B-side set-`0x0400` operations, with its own indirect software-state checks through literal `0x0802C990`. Its exact incoming branch conditions contain altered instructions.

**Conclusion:** motor status bit **`0x0400` is manipulated by software state/mode switching** and cannot by itself be treated as a proof of `ENCODER LOST` or `HALL FAULT`. Any other meaning needs further hardware-linked evidence.

## Full direct offset writer census

| Offset | Direct STRH instruction sites | Direct LDR/LDRH sites (count) |
|---|---|---:|
| Parent `+0x688` | `0x0802B658`, `0x0802C92E` | 13 |
| Parent `+0xCCC` | `0x0802B668`, `0x0802C93E`, `0x0802E8D4` | 12 |

The fifth writer `0x0802E8D4` has not had its value source reconstructed because adjacent instructions are transformed. This census excludes indirect, computed-address writes and code altered beyond reliable disassembly; it does not prove there are only five writers in the system.

## Distinct selector-3 versus selector-4 packets

The real motor packet builder `0x0802269C` is called with selector 4 at `0x08031558` and selector 3 at `0x08031594`.

- Selector 4: `0x0802278A` loads length **8** into `r7`, `0x0802278E` writes selector `4` to outgoing buffer, and two known source words are `0x240034FA` (aggregate) and `0x2400148C` (motor status). Third field is unverified.
- Selector 3: `0x080226B0` assigns **11** to candidate length `r7`. Subsequent instructions contain transformations and altered code; the actual transmitted length is not independently proven. **Do not** model selector 3 as symmetric `3 x uint16` status content.

Thus there is no validated six-physical-motor encoder-status layout; H723 software routing IDs are **not** verified physical CAN IDs.

## Unresolved and next work

The still-important bits 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 remain **unidentified**. The key next reverse-engineering task is to find **indirect** writes to shared subobject-relative offset `+0x62C`, then trace each producer into the physical motor sensing/commutation/protection code and corroborate with a passive, isolated capture. A missing encoder cannot be inferred from one generic status bit or lack of telemetry.

The reproducible full report, 38-instruction evidence JSON, original-OTA audit tool and standalone ELF wrapper are in the Stage 9 conversation ZIP: `LUBA_STAGE9_MOTOR_STATUS_RE_20261104.zip`. Tested locally against both real OTA images, with ZIP-integrity check passed. The Windows EXE is unchanged.
