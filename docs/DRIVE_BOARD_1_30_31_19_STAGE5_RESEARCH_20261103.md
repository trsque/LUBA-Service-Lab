# LUBA Firmware 1.30.31.19 — Drive Board Stage 5, research tooling and extraction gates

Checkpoint: 2026-11-03. Research target: authentic per-motor Hall/encoder/driver feedback, not motion-test PASS.

## Audited state of evidence

Historical **static** firmware evidence from Stage 4 remains:
- H723 software routing IDs `0x03042482` selector `0x04` and `0x030415C0` selector `0x03`, linked to internal SRAM `0x240035FC` and six 16-bit words. **No proven physical CAN IDs.**
- H723 motor-status consumer `0x0803B190` and communications watchdog candidate at `0x0803AD58`/`0x380008FC`. Neither constitutes Hall/encoder validation.
- Motor application FDCAN1 transmitter chain: Thumb `BL` site `0x08022952` → function `0x0802567C`, calling message packer `0x08022EE8` from `0x080256E2`, then TX request write near `0x080256EC`.
- The motor controller firmware version remains `3.0.0.175` in the user's 1.30.31.19 package. Version equality is not enough to prove binary identity across bundles.

## What was newly inspected in source

Existing C# archive readers (`AglxTelemetryDecoder.cs`, `AglxArchiveSeriesReader.cs`) decode only three frame families: `0x190`, `0x191`, `0x78`. They do **not** independently inventory the other schema entries published in AGLX metadata record `id=0`.

This matters: metadata records explicitly advertise record identifiers, names, field indices and types. A complete catalog may reveal previously unexamined motor sensor/status records in archival data. Such an entry would still be evidence of an **exported logger field**, not necessarily real-time Hall pins or a service GET.

## New reproducible offline research tools committed

1. `tools/research/aglx_schema_census.py`
   - Scans raw MCU archives and ZIP files in bounded chunks.
   - Validates AGLX CRC8/MAXIM **and** CRC16/MODBUS before accepting frames.
   - Parses `record_id=0` per-field metadata; catalogs **all** record types, counts, payload lengths, timestamps.
   - Highlights candidate motor, sensor, speed, Hall, encoder, rotor, driver, fault and phase-current labels without assigning unsupported meanings.
   - No motor commands; no BLE/Wi-Fi traffic.
2. `tools/research/motor_can_tx_xrefs.py`
   - Reads `luba_motor*.ota` only, either direct or within the original manufacturer ZIP, checking the `ATOJ` header, hash and `0x08020000` base.
   - Disassembles Thumb BL instructions on every two-byte alignment independently and finds call sites for the known TX routine `0x0802567C`, saving caller contexts and firmware SHA256.
   - Goal is to enumerate **candidate producer/caller paths**, not to assert a matching motor-status frame without payload/source xrefs.
3. Standalone regression tests:
   - `test_aglx_schema_census.py`: known CRC vectors, metadata, corrupt-frame resynchronization, ZIP ingestion and truncation on *synthetic* frames.
   - `test_motor_can_tx_xrefs.py`: Thumb BL target, candidate caller detection, ZIP input and strict OTA header, all *synthetic*.
   - Both passed their GitHub Actions workflows on 2026-11-03.

### Usage

```bash
python tools/research/aglx_schema_census.py Luba-robot-logs.zip --output aglx_census.json
python -m pip install "capstone>=5.0,<6"
python tools/research/motor_can_tx_xrefs.py Luba-VS_1_30_31_19.zip --target 0x0802567C --out motor_tx_xrefs.json
```

## Crucial validation limit

The newly committed scanners and their synthetic tests **have been validated**, but this Stage 5 session did not complete a new run of the original 282 MB firmware archive or real MCU log corpus: the sandbox execution runtime could not access files. Therefore **no new binary-derived physical encoder address, CAN arbitration ID, sensor-bit meaning, or remote getter is claimed**. The historical Stage 1–4 addresses remain evidence from the earlier checked reports.

For a true breakthrough, obtain on the same actual firmware: (a) motor TX call-site report, (b) the contents of the chosen packet construction function, (c) the matching H723 inbound handler, (d) correlated raw bus or other independent evidence that a Hall/encoder signal is changing. Until then, the six 16-bit fields are **UNKNOWN MOTOR STATUS WORDS** and a firmware-side communications watchdog is **not** a sensor proof.

No EXE changes or robot commands were made.
