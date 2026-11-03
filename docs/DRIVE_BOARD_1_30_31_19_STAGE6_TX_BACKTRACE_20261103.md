# LUBA 1.30.31.19 — Stage 6: motor CAN TX caller tracing

Date: 2026-11-03. Scope: **find the actual source of six H723 motor status words, and determine if they originate from encoder/Hall signals or controller/driver fault masks.**

## Confirmed evidence from earlier research (not newly remeasured here)

- Motor firmware OTA: `luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota`. H723: `luba2_chassis_v5.1.2.1612(889e1753b)_20260910122819.ota`.
- Motor FDCAN1 TX path: `BL 0x0802567C` at `0x08022952`, then message packer `0x08022EE8`, TXBAR register access near `0x080256EC`.
- H723 route selectors `0x03042482:0x04` and `0x030415C0:0x03` populate six halfword candidates in RAM `0x240035FC`. **These IDs are software routes, not validated physical CAN IDs.**
- H723 status consumers include `0x0803B190`; communications-loss counter candidate `0x380008FC` occurs in a separate path. Neither proves encoder/Hall semantics.
- MOS and phase-current records `AGLX 0x190` are already understood; wheel speed `0x191` is a processed measure and does not establish individual Hall input edges.

## New research implementation

`tools/research/motor_tx_backtrace.py` scans all 2-byte-aligned possible Thumb-2 `BL` callsites from the motor OTA, resolves actual branch targets with Capstone and inventories immediate static callers of known FDCAN TX function `0x0802567C`. It outputs original byte windows, disassembly and SHA256 provenance.

**Important methodological constraint**: BL callsites are not function entry points. The tool intentionally does **not** pretend to derive a transitive function call graph from caller addresses without establishing boundaries and argument flow first. Potential embedded data can also resemble instructions, so static candidates need CFG/real-image validation.

`tools/research/test_motor_tx_backtrace.py` validates synthetic Thumb branches, reporting and invalid-container rejection in GitHub Actions. The Stage 6 workflow passed 2026-11-03.

`tools/research/extract_driveboard_otas.ps1` selectively extracts only these two necessary OTA images from the 282 MB manufacturer ZIP on Windows, without modifying it. The tool computes SHA256 of each extracted OTA.

### How to run on the actual motor firmware

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\research\extract_driveboard_otas.ps1 -ArchivePath "Luba-VS_1_30_31_19.zip"
```

```bash
python -m pip install "capstone>=5.0,<6"
python tools/research/motor_tx_backtrace.py "LUBA_driveboard_RE_OTA/luba_motor_v3.0.0.175_73d7a1a_20240423073706.ota" --out motor_tx_backtrace.json
```

After running, inspect each candidate callsite's argument setup and identify the **actual motor-frame producer function**, then correlate with H723 handlers. Confirm physical mapping only from independent data, not by matching six words to six motors by count.

## Access blocker in this session (transparently recorded)

- Original ZIP: `Luba-VS_1_30_31_19.zip`, 282,036,327 bytes. The Files copy route has a strict 104,857,600-byte materialization limit.
- The container-backed execution runtime returned errors in this turn. The original archive's contents could **not** be re-extracted or disassembled in Stage 6.
- The newly added code was tested in connected GitHub Actions using **synthetic OTA bytes**; no real motor TX callers beyond historical Stage 4 are claimed.
- Uploading ONLY the two extracted `.ota` files is enough to make the decisive binary dataflow analysis accessible while avoiding large-archive transfer limits. The motor OTA is approximately 88 KB in older packages; the exact H723 new OTA size should be reported from the archive, not guessed.

## Research validation gates for a real Hall/encoder field

To label a field `encoder_signal_present`, `hall_fault`, or `driver_fault`, require:
1. Firmware disassembly identifying a sensor-state producer and the specific motor channel.
2. Proof of packing into motor-board frame, including payload offset, byte order, and message identity.
3. H723 RX unpacker matching that field and the external read path, if any.
4. A fresh real capture contrasting known-good and diagnosed sensor fault, timestamped and linked to specific hardware.
5. Distinct `NO DATA`, `controller offline`, and `sensor fault` states; never classify stale data as a physical failure.

**No actuator commands, bus injection or unvalidated BLE probes were added. No new Windows EXE was built.**
