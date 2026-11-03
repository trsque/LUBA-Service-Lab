# LUBA 1.30.31.19 — Motor Bus / Encoder RE Stage 2 (2026-11-03)

Source archive: `Luba-VS_1_30_31_19.zip`; ZIP SHA256 `dd505d085dc06a0e8ce2ce67baf354a3540bc36172dbc86d3ed115d73228ca1f`.

Firmware: H723 `5.1.2.1612` SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`; motor `3.0.0.175` SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`. Actual OTA headers are **ATOE** (H723) and **ATOJ** (motor), both 32 bytes.

## New confirmed static H723 routing evidence

Function `0x08051D60` compares firmware message routing IDs and dispatches by the *first payload byte*. These are not yet proven physical FDCAN arbitration IDs.

- Routing ID `0x03042482`, subtract-one selector with TBH at `0x08051E1C`:
  - selector 5 -> `0x08051FE4`: five left motor/board temperature bytes (LF, LR, MOS1/2/3), SRAM `0x20005AC8+0x18..0x1C`.
  - selector 6 -> `0x08052006`: three big-endian signed16 phase-current RAW values (LF, LR, left knife) at payload offsets +1,+3,+5, converted with internal /10 transport step to SRAM +0,+4,+8. **Not calibrated A**.
  - selector 4 -> `0x08051F5E` (other data fields; NOT identified as an encoder counter).
  - selectors 2 and 3: jump-table bytes appear altered; don't interpret.
- Routing ID `0x030415C0`, TBB at `0x08051F4A`:
  - selector 4 -> `0x080520AA`: five right motor/board temperatures (RF, RR, MOS1/2/3), SRAM offsets +0x1D..+0x21. Some code bytes damaged; match independently decoded AGLX 0x190 schema.
  - selector 5 -> `0x080520D0`: three big-endian signed16 phase-current RAW fields (RF, RR, right knife), SRAM +0x0C,+0x10,+0x14, /10 transport conversion with altered adjacent instructions.
  - selector 2 -> `0x08052058` (numeric double/speed-like operations; exact semantics unproven).
  - selector 3 -> `0x08051F88` (unmapped).
- An alternate ID `0x03044882` is compared in an additional branch; meaning not established.

Strong evidence for controller hardware CAN path: the motor firmware contains the STM32 FDCAN1 base `0x4000A000` at flash literals `0x08025CB8`, `0x08025D4C`, `0x0802BB48`; init code around `0x0802BAD0` configures a handle and calls `0x080259DC`. This does **not** prove that H723 routing IDs are physical arbitration IDs.

Motor IRQ handlers confirmed from vector table: TIM1 Update `0x0802D5F4`, TIM3 `0x0802D684`, TIM5 `0x0802D6FC`. EXTI0..4, EXTI9_5 and EXTI15_10 vectors point to the common default handler `0x080203BF`. This limits a dedicated EXTI-edge hypothesis but does NOT exclude timer capture, polling or other sensor methods.

### Research/implementation gates

- Confirm internal feedback producer and CAN send serializer before declaring any Hall/encoder data read.
- Reconstruct unknown selector cases and trace FDCAN TX headers.
- Do not guess undocumented actuator requests, input pinouts, CAN IDs, Hall wiring or current-to-amp coefficients.
- Live robot validation is required. A software routing field or default controller state is not proof of a physical sensor.
- This pass was completely **offline/read-only**; no new EXE or robot command was produced.

A detailed Markdown report plus two offline tools (`motor_channel_map.py`, `motor_packet_decoder.py`) were generated as a conversation artifact on 2026-11-03. The decoder accepts an H723 routing ID plus payload hex; its tests are synthetic.