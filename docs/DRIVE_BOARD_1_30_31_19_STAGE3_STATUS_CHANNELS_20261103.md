# LUBA 1.30.31.19 — Drive Board status channels, Stage 3 (2026-11-03)

**Firmware-only research. NOT a live Hall/encoder diagnosis.**

Firmware package SHA256: `dd505d085dc06a0e8ce2ce67baf354a3540bc36172dbc86d3ed115d73228ca1f`.
H723 OTA: `luba2_chassis_v5.1.2.1612(889e1753b)_20260910122819.ota`, SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`.

## Internal six-word motor status structure

H723 software routing frame processor `0x08051D60` accepts different left/right selectors. Surviving Thumb instructions support this reconstructed interleaved structure:

| Internal routing ID | Selector | Handler | Likely 16-bit slots in H723 RAM |
|---|---|---|---|
| `0x03042482` | `0x04` | `0x08051F5E` | `0x240035FC + {2,6,10}` |
| `0x030415C0` | `0x03` | `0x08051F88` | `0x240035FC + {4,8,12}` |

Two extra byte fields at offsets +0,+1 correspond to the side frames. A 16-bit big-endian interpretation is supported by surviving `REV` / `LSR #16` instruction pairs, though some neighboring instructions are corrupted/altered. **Do not present the six values as confirmed Hall sensor states, encoder counters or physically mapped motor identities.**

Function **`0x0803B190`** subsequently reads all six halfwords; its logic combines them and contains equality comparisons against **`0x10`**. It is a concrete internal health/status consumer. The meaning of `0x10` and assignment of the six slots are **unresolved**.

## Trace from internal velocity to wheelShow

The H723 speed getters `0x08048E40` / `0x08049560` read two float64 slots at `0x300044C0` and `+8`. Their code references a mirrored literal `0.5340707511102649` (numerically exactly pi × 0.17), and a divisor `5.5`. A nearby candidate literal for `60` is **damaged** (literal bytes actually decode to 60.054159288760275); do not assert a verified complete conversion formula.

The `wheelShow` builder around `0x0805DA20` calls `0x08048E40` directly. This establishes a code path from internal velocity data to OEM diagnostic output, **not raw encoder-edge monitoring**.

## Motor application / bus limits

Motor firmware remains `3.0.0.175`; FDCAN1 initialization and TIM1/TIM3/TIM5 IRQ vectors exist. No complete `sensor signal -> physical motor channel -> TX frame -> H723 status word` producer path was recovered. Static direct word search for `0x03042482` and `0x030415C0` in the motor image returned zero matches. These H723 routing values are **NOT confirmed physical arbitration IDs**.

## Next reverse-engineering milestone

Trace the motor-side producer of the six status halfwords, resolve whether the `0x10` value is an enum/status/bit condition, and identify independent encoder/Hall feedback if it exists. Validate with a passive and electrically safe bus capture; do not inject unknown commands or treat generic state=1 as connected.

The complete Stage 3 Markdown research report and an **offline-only** status-frame research decoder are available separately as a conversation ZIP artifact. Synthetic decoder samples are not real captures. No application EXE was changed.
