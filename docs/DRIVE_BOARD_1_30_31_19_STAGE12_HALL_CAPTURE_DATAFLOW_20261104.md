# LUBA 1.30.31.19 — Stage 12: TIM3 Hall Capture dataflow vs diagnostic buffers (2026-11-04)

**Real original OTA audit**, no synthetic firmware substitution: Motor `3.0.0.175`, 88,084 B, SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`; H723 `5.1.2.1612`, 418,168 B, SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`. The independent local scanner validated **19 exact Thumb instructions and 6 address literals**; byte-altered OTA fails integrity check. Full original audit source, report and evidence JSON: conversation artifact `LUBA_STAGE12_HALL_CAPTURE_DATAFLOW_20261104.zip` (does not contain vendor firmware).

## 1. TIM3 CCR1 return has no traced export

Function `0x0802987A` reads timer `CCR1` on channel argument 0 via `LDR r0,[r3,#0x34]` at **`0x08029890`**. Only two direct BL calls were found in full motor-image LLVM Thumb disassembly:
- `0x0802D65E` — TIM1-like context; `MOV r1,r0` at `0x0802D662`, `STR.W r1,[r0,#0x834]` at `0x0802D666`. As Stage 11 recorded, TIM1_CC vector is invalid in this OTA; live reachability unproven.
- `0x0802D6D2` — TIM3 Hall-compatible CC1 context, but after returning at `0x0802D6D6` the code loads literal **`0x60D4F500`** (from `0x0802D758`) and executes implausible `LDM` at `0x0802D6D8`; subsequent `STR.W r1,[r0,#0x1F0]` at `0x0802D6DA` has a **lost/untrusted destination base**. Do not claim address `0x240009B0` as proven.

A static census of immediate Thumb load/store operands across the entire ~88 KB motor image showed:
- Direct writes only: `+0x1EC` at `0x0802D6BE`, `+0x1F0` at `0x0802D6DA`, `+0x830` at `0x0802D64A`, `+0x834` at `0x0802D666`.
- **No direct reads of these exact offsets** appeared in linear decoded instructions.
- This absence is **not proof of no consumer**: it excludes neither computed pointers, aliasing, DMA, virtual calls, nor source code altered beyond reliable static disassembly. Linear disassembly also interprets data regions as instructions.

## 2. The tempting `+0x194` occurrences are a different diagnostic buffer

`0x0803153C` and `0x080315B4` each execute `STRB.W r1,[r0,#0x194]`, but their `r0` comes from **literal `0x080316BC = 0x24003500`**, so their absolute destination is **`0x24003694`**. This is **not** either motor object's candidate timer capture slot. Avoid interpreting identical offsets in unrelated base objects as evidence of Hall reads.

## 3. New selector-3 snapshot/clear path

- Motor packet builder `0x0802269C`, selector 3 branch: `0x080226B8` uses literal `0x08022808 = 0x240036EC`, then `0x080226BA` executes `LDRH r0,[r0,#8]` at **`0x240036F4`**. It extracts the high byte at `0x080226BC`; another byte at the same +8 position at `0x080226C6`.
- After the caller checks a transmission return value `==1`, `0x080315B8` loads literal `0x080316C0 = 0x240027C0`, and `0x080315BA` writes zero with `STRB.W [r0,#0xF2C]` to **`0x240036EC`**.
- This is a static association between a selector-3 diagnostic structure and a byte cleared after the send path. **Do not assign a concrete 'ACK','freshness' or Hall meaning until the producer and runtime behavior are confirmed.**

The selector-3 status area **does not prove transmission of raw TIM3 CCR1**, and selector-3 and selector-4 are not symmetric per-motor Hall packets.

## 4. Scope and next gate

**Verified:** motor firmware contains TIM3 Hall-compatible XOR/CC1 capture infrastructure; exactly two direct callsites to the shared CCR1 getter; selector-3 packet field reads and a related buffer clear; the `+0x194` other-buffer alias trap.

**Unverified:** which motor physical leads connect to TIM3, whether separate Hall A/B/C bits are exported, computed consumers of CCR1, real on-wire CAN IDs, hardware sensor fault mask meanings, external read-only getter to H723/BLE.

Next: trace *indirect* consumers of the captured data, recover damaged post-TIM3-CCR1 store/pointer from another clean build, and obtain passive trace under commanded rotation to correlate sensor transitions vs status bits. No new device commands, firmware patches or Windows EXE.
