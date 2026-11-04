# LUBA 1.30.31.19 — Stage 15: TIM5 float producers vs true Hall Capture (2026-11-04)

**Scope:** actual Motor OTA v3.0.0.175 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813` and H723 v5.1.2.1612 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`. Offline, read-only. **48 machine-code sites + 5 literals checked**, original hashes confirmed, mutated-byte rejection passed. Detailed Russian report, evidence JSON and standard-library audit are delivered as `LUBA_STAGE15_HALL_FLOAT_PROVENANCE_20261104.zip`.

## New original-OTA results

1. TIM5 performs two math-related operations in the same motor object layout. A `+0x1AC` is `0x240009C8`; B `+0x1AC` is `0x2400100C` (two subobjects spaced `0x644`). Explicit A calculation at `0x0802D748–0x0802D754` divides `float32` by exact literal `796160.0` stored at `0x0802D8A0`, then writes the field back.
2. Newly isolated **double-precision literal `-6807.30624`** at `0x0802D8A4`. The code around `0x0802D7A8–0x0802D7C0` loads it, passes it to floating-point helper calls and ultimately stores a converted result in A. Other nearby code `0x0802D75C–0x0802D786` reads B and eventually writes a software-calculated value back to B, but portions of the intermediary argument setup are transformed. **Do not assign RPM, Hall-pulse units or any physical coefficient semantics.**
3. `0x0802D730–0x0802D73C` contains `MOVS #20; SDIV; MLS; CMP #0; BNE`. The conditional gate checks remainder `r0 % 20`; its input-provenance and real-time frequency are **not established**, so it is not known to be 20 ms.
4. **Computed aggregate exported in selector 3, not individual raw encoder pulses**:
   - `0x0802D82A` reads B `float32` from `0x2400100C`.
   - `0x0802D82E` performs `VADD.F32 s0,s0,s1` (the other operand `s0` is not reliably traced across an altered section).
   - `0x0802D832–0x0802D83E` converts to signed integer/16-bit.
   - `0x0802D842` writes `0x240036F4`.
   - `0x080226BA` in selector-3 packet builder reads the same word `0x240036F4`.
5. A separate apparent store to `+0x208` at `0x08023E02` is within a different pointer context; do not treat equal numeric offsets as identical SRAM locations.
6. **No verified** TIM3 Hall `CCR1` → motor float `+0x1AC` link. On the TIM3 getter return path around `0x0802D6D6` the literal is invalid `0x60D4F500`; neither its destination pointer nor sensor-to-derived-value transformation is recovered. This is not proof the running firmware or hardware is corrupt.

## Reproduction

```bash
python audit_stage15_real_ota.py luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota 'luba2_chassis_v5.1.2.1612(889e1753b)_20260910122819.ota'
```

The checker uses SHA-256 and known original instruction/literal bytes; it verifies static binary consistency, **not** runtime reachability or live sensor status. The investigation remains off-device. No Windows EXE, firmware patch or motor command.

Next high-value gate: trace the inputs to A/B float generation across an intact motor firmware version or verify raw bus telemetry under controlled, **passive** measurement. Do not claim per-motor Hall OK / Encoder Lost from the selector-3 sum.
