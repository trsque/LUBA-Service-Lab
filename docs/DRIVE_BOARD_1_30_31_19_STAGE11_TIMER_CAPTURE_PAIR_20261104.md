# LUBA 1.30.31.19 — Stage 11: paired timer update/capture slots and IRQ caveats (2026-11-04)

This analysis was repeated against the **actual user-supplied Motor OTA v3.0.0.175**, SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813` (88,084 bytes, ATOJ). The H723 OTA v5.1.2.1612 is separately available: SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`.

**49 Thumb instructions and 8 32-bit literals checked byte-for-byte**. The offline verifier rejects changed firmware. Full proof JSON, script and detailed Russian report were generated as `LUBA_STAGE11_HALL_CAPTURE_RE_20261104.zip`.

## New result: exactly mirrored memory offsets between motor objects

Motor parent base is `0x240007C0`, with two previously recovered same-layout subobjects:

- A starts at parent `+0x5C` = `0x2400081C`.
- B starts at parent `+0x6A0` = `0x24000E60`.
- Stride = **`0x644`**.

Both timer handlers contain stored fields separated by that exact stride:

| Code path | Update-event byte | CCR1/capture value candidate | Offsets within motor subobject |
|---|---|---|---|
| TIM3, A | `0x0802D6BE` stores 1 at parent `+0x1EC` = `0x240009AC` | `0x0802D6DA` stores to `[r0,#0x1F0]` — **full destination pointer corrupted**; candidate `0x240009B0` is not proven | `+0x190`, candidate `+0x194` |
| TIM1-like capture code, B | `0x0802D64A` stores 1 at parent `+0x830` = `0x24000FF0` | `0x0802D65E` calls `0x0802987A`, `0x0802D662` moves its result to r1, `0x0802D666` stores at parent `+0x834` = **`0x24000FF4`** | `+0x190`, `+0x194` |

`0x830-0x1EC = 0x834-0x1F0 = 0x644` is the crucial structural match. Both paths use the CCR1 getter `0x0802987A` (`TIMx_CCR1`, timer register offset `+0x34`).

### Confidence differences are critical

- TIM3: known initializer at `0x0802BECC` uses `TIM3=0x40000400`, timer handle `0x24000554`, PSC `4799`, ARR `50000`, `0x08028E54` sets `CR2.TI1S=1` (CH1/CH2/CH3 XOR), plus TI1F_ED/CC1IF; **IRQ29 vector is valid**, `0x0802D685`. The interface is compatible with the STM32 Hall hardware mode.
- TIM1: initializer uses `TIM1=0x40010000`, handle `0x240004BC`, ARR parameter **4800**. **No separately verified TIM1 Hall XOR setup.** Critically, IRQ27 (TIM1_CC) vector as actually stored is **`0xB70A03BF`**, an invalid in-flash Thumb pointer. The TIM1-like code is present but **its live IRQ reachability is unproven**. Do not label B as a confirmed Hall sensor.
- TIM3 capture storage: `0x0802D6D6` is `LDR r0,[PC,#0x80]`, whose literal at `0x0802D758` is **`0x60D4F500`** (code bytes, not valid SRAM pointer); `0x0802D6D8` is an implausible `LDM`. This code path is transformed/damaged, so only the store **offset** `+0x1F0` is verified.
- TIM1_UP IRQ25 is `0x0802D5F5`; TIM4 IRQ30 defaults to `0x080203BF`; TIM5 IRQ50 `0x0802D6FD`. A damaged vector in a static OTA is **not evidence that the running robot itself is broken**.
- The TIM3 update event **must not be interpreted automatically as 'no Hall signal'**. With Hall-triggered slave reset, update can be generated in response to a valid input transition as well as timer rollover.

## Sensor semantics / next step

The builder of selector-4 motor status frames at `0x0802269C` reads internal *status words* (confirmed `0x240034FA` and `0x2400148C`), not a proven raw capture value. Hence **no end-to-end CCR1 -> CAN -> H723 -> BLE polling path is proved**.

Next focus: locate readers or indirect consumers of motor-object offset **`+0x194`** and map resulting speed/freshness/status calculations back to the CAN serializer. A meaningful encoder fault needs recent Hall edges, commanded rotation, motor context, and validated physical state; absence of pulses with no command is normal. Do not label a bit as Hall Fault from internal status alone.

**No changes to EXE, no active robot tests, no CAN injection.**
