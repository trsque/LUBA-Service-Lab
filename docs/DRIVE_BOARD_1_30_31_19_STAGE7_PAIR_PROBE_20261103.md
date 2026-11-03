# LUBA 1.30.31.19 — Stage 7 paired motor/H723 OTA checkpoint

Date: 2026-11-03.

## Directly supplied input files

- luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota: 88,084 bytes
- luba2_chassis_v5.1.2.1612(889e1753b)_20260910122819.ota: 418,168 bytes

Both user uploads were confirmed by successful raw-byte materialization. Do not treat the historical SHA256 values from Stage 4 as freshly recomputed hashes.

## Execution limitation

The container/Python runtime failed even on trivial commands; therefore the actual new files were NOT decoded, SHA256-checked or disassembled in this turn. The GitHub connector can edit UTF-8 repository source files but has no access to the uploaded binary bytes. No proprietary firmware was pushed to GitHub. Claims about new Hall/encoder fields would be unjustified.

## Newly added paired analysis implementation

Research-only tools/research/driveboard_pair_probe.py reads BOTH OTA files and:

1. Validates ATOJ motor and ATOE H723 OTA headers and computes exact SHA256.
2. Recovers direct static Thumb BL call sites to motor FDCAN TX function 0x0802567C, message packer 0x08022EE8 and selected H723 handlers.
3. Captures byte windows and provisional disassembly; recognizes only tentative PUSH/LR prologues, not definitive function boundaries.
4. Looks for literal references to 0x240035FC (candidate 6 motor status words), 0x20005AC8 (per-motor current/temperature receiver), 0x300044C0 (speed), 0x380008FC (communications-watchdog candidate), and FDCAN bases.
5. Searches the OTA for the exact H723 software routing integers 0x03042482 and 0x030415C0 WITHOUT assuming physical CAN arbitration IDs.
6. Emits JSON evidence with known-gaps and proof limitations.

Synthetic test code tools/research/test_driveboard_pair_probe.py and GitHub workflow .github/workflows/driveboard-pair-re-tests.yml passed on 2026-11-03. This validates the scanner algorithm only, NOT findings from the user's actual binaries.

## Execution

From repository root, with the two original OTA files in the same directory:

    python -m pip install "capstone>=5.0,<6"
    python tools/research/driveboard_pair_probe.py "luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota" "luba2_chassis_v5.1.2.1612(889e1753b)_20260910122819.ota" --json motor_h723_evidence.json

## Hard gate before calling anything ENCODER / HALL

Find a verified chain: sensor hardware acquisition -> motor MCU algorithm and status construction -> actual frame serializer -> H723 parser -> externally accessible live read; also compare independently observed good/fault conditions. The six 16-bit H723 words are still UNKNOWN MOTOR STATUS WORDS. Neither a motor speed value nor a driver-board online state proves physical sensor feedback.

No Windows EXE changed, robot commands sent, CAN transmissions injected, or firmware files committed.