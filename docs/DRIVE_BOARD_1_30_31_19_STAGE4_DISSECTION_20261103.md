# LUBA 1.30.31.19 — Drive Board Stage 4: communication versus motor status

2026-11-03. OFFLINE research against the user's genuine `Luba-VS_1_30_31_19.zip`.

**Provenance**
- Archive SHA256 `dd505d085dc06a0e8ce2ce67baf354a3540bc36172dbc86d3ed115d73228ca1f`
- H723 `5.1.2.1612` OTA SHA256 `485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4`
- Motor controller `3.0.0.175` OTA SHA256 `c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813`
- Flash mapping `0x08020000`, 32-byte ATOE/ATOJ OTA headers.

## Confirmed / high-confidence H723 instructions

1. `0x0803AD58`: counter at SRAM **`0x380008FC`**, increment and comparison with decimal **10** (`0x0803AD66`); associated code references the printable string `motor disconnect:%d` near `0x0803AE2C`. Strong evidence of **communications-loss detection**, not encoder failure.
2. `0x0803AEE0`: reads candidate motor status SRAM `0x240035FC` including halfwords at +2/+4 and processes `0x40`. **No bit semantics assigned**.
3. `0x0803B190`: independent consumer of the 6-word candidate status structure. At `0x0803B21E` comparison with `0x10` acts as loop bound; nearby `0x0803B22C..0x0803B242` also compares status-related registers with `0x10`. This refines Stage 3: **not every use of 0x10 is a fault status**.
4. Candidate words are split between left selector `0x04` at handler `0x08051F5E` and right selector `0x03` at `0x08051F88`. Physical mapping and word meaning remain unverified.

## Additional motor firmware bus evidence

- Motor firmware references FDCAN1 base `0x4000A000`: literal locations `0x08025CB8`, `0x08025D4C`, `0x0802BB48`.
- CAN Message RAM base `0x4000AC00` occurs at `0x08022EE0`; **`0x08022E34` loads that exact literal** and derives message-memory regions. FDCAN1 init code starts near `0x0802BAD2`. Register identities are consistent with STM32H7 reference manual RM0433.
- Still **no established physical arbitration IDs**: byte-search of `0x03042482`/`0x030415C0` in the motor image finds none; these are H723 software routing identities, not validated on-wire CAN IDs.
- The timer selection routine at **`0x0802D8B0`** compares several timer base addresses (TIM1/3/4/5/8) in a **generic helper**. Presence of several timer literals/IRQ handlers does **not** prove they read motor encoders. Motor strings include model identifiers `WM-F2XG-B2QS`, `WM-4QS`, and `KM-DXC` but physical channel assignments are unknown.

## Outcome / hard gate

We have confirmed a **motor-board internal CAN infrastructure**, separate **communication watchdog** and **per-channel status consumers**, but **NOT** raw Hall/encoder signals, per-physical-motor status meaning, a live read-only external status getter, or a validated speed/current scale.

Next: trace the motor-controller *TX message producer* for selector 0x03/0x04 backwards to sensor acquisition, with a verified passive isolated bus capture where safe. Do not treat model strings, TIM peripheral usage or status 0x10/0x40 as proof of Hall support.

The conversation artifact `LUBA_DRIVE_BOARD_RE_STAGE4_20261103.zip` contains a hash-checked offline firmware evidence scanner and a **synthetic-tested** raw status comparison utility; no binary patch, EXE or actuator test was created.

## Verified FDCAN TX call chain (additional Stage 4 pass)

Further inspection of the actual motor MCU executable recovered one working path for putting a CAN message into the controller transmit FIFO:

- At `0x08022952`: Thumb `BL 0x0802567C`.
- At `0x080256E2`: Thumb `BL 0x08022EE8`, the CAN Message RAM packing routine.
- At `0x080256EC`: `STR r0,[r1,#0xD0]`, an FDCAN TX request register offset after the memory copy.
- The Message RAM base `0x4000AC00` is loaded at `0x08022E34` from literal `0x08022EE0`.

This is direct code evidence of the transmit pipeline, NOT evidence that any particular encoder/Hall status is sent. The producer constructing the three-word motor-status payload must still be found.
