# LUBA 1.30.31.19 — Stage 10 Hall/encoder-interface breakthrough (2026-11-04)

Research source: authentic user-provided `luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota` (SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`) and H723 `5.1.2.1612` (SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`). **35 Hall-path instructions were independently checked byte-for-byte against motor OTA**. This is not speculative user-level command discovery, and no robot control was executed.

## Hardware-configured TIM3 Hall-sensor interface found

| Real motor firmware address | Exact observed operation |
|---|---|
| `0x0802BECC` | LDR literal `0x40000400` from `0x0802BF40` = STM32 TIM3 hardware base |
| `0x0802BECE` | LDR literal `0x24000554` from `0x0802BF44` = TIM3 handle RAM |
| `0x0802BED0` | STR TIM3 hardware instance into timer handle |
| `0x0802BF1A` | BL `0x08028DFC` with TIM3 handle |
| `0x0802BED2..0x0802BED6` | Initialize TIM3 prescaler value 4799 (actual timer clock still unverified) |
| `0x0802BEDE..0x0802BEE2` | Initialize TIM3 auto-reload value 50000 |
| `0x08028E54` | `ORR #0x80` to TIMx_CR2 followed by store at `0x08028E5A`: `TI1S=1` (XOR TIM3_CH1/CH2/CH3 into TI1) |
| `0x08028E6C` | `ORR #0x40` to TIMx_SMCR followed by store `0x08028E72`: TI1F_ED edge-trigger selection |
| `0x08028E84` | `ORR #0x04`, compatible with slave reset mode (following store region partially altered, not independently proven) |
| `0x08028EAE..0x08028EC0` | CR2 master-output selection `MMS=0x50` (OC2REF), matching STM32 Hall interface configuration |

The configuration matches ST HAL `HAL_TIMEx_HallSensor_Init` (STM32H7 `stm32h7xx_hal_tim_ex.c`), including the three-input XOR, TI1F_ED and OC2REF arrangement. **This proves a real Hall-sensor hardware interface path exists in the motor firmware**. It does *not* yet prove which physical motor is wired to it, whether the pins have a valid signal, or whether all other motors have identical interfaces.

## Interrupt -> captured motor timing value

- TIM3 IRQ29 vector index 45 stores Thumb pointer `0x0802D685` → handler `0x0802D684`.
- TIM3 IRQ code `0x0802D6C2..0x0802D6C8` reads `TIM3_SR` (offset +0x10) and extracts bit 1 = `CC1IF`.
- Upon Capture/Compare 1 event, at `0x0802D6CE` code selects channel 0 then `BL 0x0802987A` at `0x0802D6D2`.
- Capture getter `0x0802988E..` reads `[timer_instance + 0x34]` = `TIM3_CCR1`.
- TIM4 IRQ30 vector points to generic default handler `0x080203BF` in this same image; do not infer a separate TIM4 Hall interrupt.
- **Remaining uncertainty:** result storage and its CAN/H723 export not traced due transformed instructions around the capture ISR.

## Separate Stage 10 status mapping

Motor `0x0802E8F2` reads status field A `[parent+0x688]` and B `[parent+0xCCC]`. The five *paired bit positions* proven by independent opcode reads/extractors are bits **0,3,4,8,9**. This is **not five motor encoders**. Some A-side bits 2,5,6,7 also appear but their B-side dataflow is not fully intact.

Two distinct summary sources should not be conflated:

- Motor packet selector 4 uses halfword `0x240034FA` from literal `0x240034A8+0x52`.
- Fault aggregator reads at `[parent+0x2F28]`; it would be `0x240036E8` if pointer remained `0x240007C0`, but altered code prevents confirming this *absolute* address.

**No raw Hall A/B/C pin states, physical motor identities, external read-only getter or physical CAN arbitration IDs confirmed.** Do not ship `HALL OK`/ `ENCODER FAULT` labels based on status bits alone.

## Research artifacts and next milestone

Conversation ZIP `LUBA_STAGE10_HALL_INTERFACE_VERIFIED_20261104.zip` contains two Russian reports, two offline binary audit scripts, byte-checked JSON evidence, and NO proprietary firmware bytes. The Hall-path audit validated 35 real OTA opcode locations; an altered OTA was rejected. Next: trace the TIM3 CCR1 captured period/result through control state to motor FDCAN TX packet and the H723 RX unpacker; require a real, time-correlated passive capture before claiming sensor health remotely.

No EXE changes and no robot control commands were made.
