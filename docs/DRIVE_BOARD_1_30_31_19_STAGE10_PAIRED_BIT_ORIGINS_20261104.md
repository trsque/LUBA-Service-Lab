# LUBA 1.30.31.19 — Stage 10: verified paired status-bit reads (2026-11-04)

**Actual OTA binary audit, read-only.** Motor SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`, H723 SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`. Binary base `0x08020000`, 32-byte ATOJ/ATOE headers. Selected disassembly instructions were matched byte-for-byte to the original uploaded motor image. Full script, JSON opcode evidence and detailed Russian report are in the separately generated conversation artifact `LUBA_STAGE10_STATUS_PROVENANCE_20261104.zip`.

## New confirmed paired fault/status reads from motor function `0x0802E8F2`

Two status fields under the same parent are read in parallel:

- A: `[parent+0x688]` (earlier candidate RAM `0x24000E48`)
- B: `[parent+0xCCC]` (earlier candidate RAM `0x2400148C`)

| Raw bit | A load | B load | Extractor |
|---|---|---|---|
| 0 | `0x0802E97E` | `0x0802E988` | `AND #1` |
| 3 | `0x0802E932` | `0x0802E93C` | `UBFX bit 3` |
| 4 | `0x0802E958` | `0x0802E962` | `UBFX bit 4` |
| 8 | `0x0802EA3E` | `0x0802EA48` | `UBFX bit 8` |
| 9 | `0x0802EA18` | `0x0802EA22` | `UBFX bit 9` |

Additional A-side bit tests 2,5,6,7 are visible, but not all B branches can be reconstructed safely. These are **five bit positions**, NOT five motors or five encoders. None has proven physical Hall/encoder semantics.

## Important newly differentiated summary regions

- Selector-4 packet builder at motor `0x0802277C` loads `0x240034A8 + 0x52 = 0x240034FA`.
- Bit-consumer region at `0x0802E946` loads `#0x2F28` and `0x0802E94A` loads `LDRH [r1,r0]`, i.e. candidate `[parent+0x2F28]`. **If** parent pointer stays `0x240007C0`, its address would be `0x240036E8`, distinct from `0x240034FA` by `0x1EE`. The pointer value is NOT fully preserved in some malformed instructions, so the absolute address remains conditional.
- Motor selector-3 branch also uses distinct literal `0x240036EC` at `0x08022808`, adjacent to the hypothetical `0x240036E8`. Adjacency is not proof of functional relation or frame format.

## Integrity/limitations

A targeted check of `0x0802E8F2..0x0802EB80` finds at least **7 suspect instructions**, including out-of-image `BL` / `B.W` jumps (`0x0802E920`, `0x0802E94C`, `0x0802E976`, `0x0802EA0C`, `0x0802EA36`, `0x0802EB0C`) and `<unknown>` at `0x0802E9A4`. Linear disassembly cannot safely reconstruct these paths; do not infer their branch outcomes or hardware signals. This is not evidence that the *running robot* firmware is corrupt.

Reconfirmed exact direct `STRH` writers from Stage 9: A `0x0802B658`, `0x0802C92E`; B `0x0802B668`, `0x0802C93E`, `0x0802E8D4`. Indirect pointer writes still unresolved. Software-mode-dependent `0x0400` cannot be used as an encoder-fault flag.

**No raw Hall/encoder pin states, physical motor labels, real-time external GET or physical CAN arbitration IDs have yet been proven.** The verified offline scanner rejects mismatched binaries by SHA256, records opcode bytes, and was tested with both originals and deliberate single-byte alteration. No EXE was built, no device commands were sent.

Next genuine blocker: identify producer logic for each sensor status in the two subobjects and establish source-to-controller-to-H723 path with a real, time-stamped read-only capture.
