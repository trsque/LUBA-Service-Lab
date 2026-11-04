# LUBA 1.30.31.19 — Stage 7: real OTA Motor Status Producer xrefs

Date: **2026-11-04**. Unlike Stage 5/6 synthetic runs, this analysis directly read and disassembled both **actual user-supplied OTA binary files** with LLVM Thumb tooling. No robot interaction.

## Verified provenance

- Motor `luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota`: **88,084 bytes**, SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`, header `ATOJ`.
- H723 `luba2_chassis_v5.1.2.1612(889e1753b)_20260910122819.ota`: **418,168 bytes**, SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`, header `ATOE`.
- Images disassembled without altering payload bytes, flash base `0x08020000`, 32-byte OTA headers.

## Discovery: actual motor-side status packet construction

Function `0x0802269C` branches on its selector parameter.

- `0x08031552` sets `r1=4`, `0x08031558` performs direct Thumb **BL `0x0802269C`**.
- `0x0803158E` sets `r1=3`, `0x08031594` performs direct **BL `0x0802269C`**.
- In the selector-4 branch, `0x0802278A` sets the **data length to 8**; `0x0802278C` sets `r0=4`; `0x0802278E` stores **selector `0x04`** to outgoing buffer `[r4,#0x40]`.
- Following instructions populate a status byte and parts of three 16-bit fields at successive buffer positions. Nearby instructions at `0x080227AC`, `0x080227CC` are altered and cannot independently verify all bytes.
- Selector-3 branch sets `r7=11` at `0x080226B0`, not eight. **Do not assume symmetric encodings**, or that both branches directly match the two H723 route groups.

This is a **high-confidence candidate producer of H723's selector-4 motor status record**, not yet a validated physical CAN arbitration identifier or live remote read command.

### Two candidate status source halfword addresses

- Motor `0x0802277A` loads literal at `0x08022818 = 0x240034A8`; `0x0802277C` reads `LDRH [r0,#0x52]` -> **`0x240034FA`**.
- Motor `0x080227AE` loads literal at `0x08022810 = 0x240007C0`; `0x080227B0` reads `LDRH [r0,#0xCCC]` -> **`0x2400148C`**.
- The third field's candidate `+0x688` appears in malformed instructions. **No confirmed absolute SRAM address** for this field.

Do not assign these words to a physical wheel or knife without a verified controller/channel configuration.

## Discovery: real status-bit aggregation in motor firmware

Region `0x0802E8F2..` examines individual bits from motor structures at offsets `+0x688` and `+0xCCC`:
- `0x0802E8FA`, `0x0802E932`, `0x0802EA18`: reads at `+0x688`.
- `0x0802E93C`, `0x0802EA22`, `0x0802EA48`: reads at `+0xCCC`.
- `0x0802E972`: bitwise clear of **`0x10`**.
- `0x0802EA32`: bitwise clear of **`0x40`**.
- Other code modifies these same structures: `0x0802B64C..` and `0x0802C922..`.

This strongly supports the interpretation of at least some internal motor diagnostics as **fault/status bitmasks**, not simple encoder counts.

## H723 cross-check

At `0x08051F5E`, H723 reconstructs RAM base `0x240035FC` and processes three halfword destinations `+2,+6,+10`. Right-side branch `0x08051F88` has altered address setup instructions, so its mapping remains weaker. The full end-to-end physical frame has **not** been captured.

## Not established

- Whether any specific flag means Hall signal missing, encoder disconnected, motor stalled, or MOS power-stage fault.
- Which individual physical motor maps to each status word.
- Raw encoder pulse count or Hall A/B/C sample.
- Actual physical FDCAN arbitration IDs.
- A safe external BLE/PDT GET to read raw motor status.

**Next**: trace the origin of bits at `+0x688`, `+0xCCC` and `0x240034FA` to timer inputs, rotor position sensor validity or motor-driver fault, then cross-validate with a passive and electrically isolated live capture. Do not guess actuator commands.

A read-only byte-validated reproducibility script, machine-readable evidence JSON, and a detailed report were generated from the real OTA files as a conversation ZIP named `LUBA_1.30.31.19_STAGE7_VERIFIED_RE.zip`. No EXE changes.
