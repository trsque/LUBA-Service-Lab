#!/usr/bin/env python3
"""Offline HM442 2.3.35.12 AGLX battery research; never live telemetry.

Reuses the existing CRC-validated AGLX reader. The layout is the previously
reported 0x007E / 42-byte record, not a generic Mammotion BMS decoder.
Only a matching per-stream schema permits decoding. No robot commands.
"""
from __future__ import annotations

import argparse
from collections import Counter
import json
import math
from pathlib import Path
import struct
import sys
import zipfile

from aglx_schema_census import frames, parse_schema

PROFILE = "HM442-2.3.35.12"
RECORD_ID = 0x007E
RECORD_NAME = "record_bms_info_data"
LAYOUT = struct.Struct("<BBBffhBHH6f")
EXTENSIONS = {".raw", ".aglx", ".dat"}


def decode_payload(payload):
    if len(payload) != LAYOUT.size:
        raise ValueError("unexpected battery record length")
    disconnected, show, raw, voltage, current, temp, bq, status, protect, *cells = LAYOUT.unpack(payload)
    flags = []
    if not any(payload):
        flags.append("initialization_zero")
    if show > 100 or raw > 100:
        flags.append("soc_outside_0_100")
    if not all(math.isfinite(v) for v in [voltage, current, *cells]):
        flags.append("nonfinite_float")
    if any(not 0 < v <= 5 for v in cells):
        flags.append("cell_voltage_outside_broad_sanity_range")
    if not 0 < voltage <= 30:
        flags.append("pack_voltage_outside_broad_sanity_range")
    if not -50 <= temp <= 100:
        flags.append("temperature_outside_broad_sanity_range")
    if disconnected != 0:
        flags.append("disconnect_flag_nonzero")
    def finite(v):
        return v if math.isfinite(v) else None
    data = {
        "is_disconnect_raw": disconnected,
        "show_soc_percent": show, "raw_soc_percent": raw,
        "pack_voltage_v": finite(voltage), "current_a": finite(current),
        "battery_temperature_c": temp, "bq_level_raw": bq,
        "status_raw": status, "protect_info_raw": protect,
        "cell_voltages_v": [finite(v) for v in cells],
    }
    # Keep suspect records, but do not derive a cell-health verdict or invent
    # values. These broad sanity ranges are not OEM fault limits.
    derived = None
    if not flags:
        derived = {
            "cell_min_v": min(cells), "cell_max_v": max(cells),
            "cell_delta_mv": (max(cells) - min(cells)) * 1000,
            "cell_sum_v": sum(cells),
            "pack_minus_cell_sum_v": voltage - sum(cells),
            "pack_power_w": voltage * current,
        }
    return {"quality": "plausible" if not flags else "review",
            "quality_flags": flags, "raw_fields": data,
            "derived": derived}


def scan_stream(stream, source, output, stats):
    # Schema metadata can be absent, or record IDs can change across builds.
    # Do not carry schema authorization across independent archive members.
    schema_ok = False
    for rid, stamp, payload in frames(stream, stats):
        if rid == 0:
            schema = parse_schema(payload)
            if schema and schema["record_id"] == RECORD_ID:
                schema_ok = (
                    schema["name"] == RECORD_NAME
                    and schema["advertised_payload_width"] in (None, LAYOUT.size)
                )
                stats["matching_schema" if schema_ok else "conflicting_schema"] += 1
            continue
        if rid != RECORD_ID:
            continue
        stats["battery_candidates"] += 1
        if not schema_ok:
            stats["skipped_missing_or_conflicting_schema"] += 1
            continue
        if len(payload) != LAYOUT.size:
            stats["skipped_wrong_length"] += 1
            continue
        sample = decode_payload(payload)
        stats["decoded_battery_records"] += 1
        stats["plausible_battery_records" if sample["quality"] == "plausible"
              else "review_battery_records"] += 1
        row = {
            "source": source, "profile_asserted_by_operator": PROFILE,
            "record_id": "0x007E", "mcu_timestamp_us": stamp,
            "data_kind": "ARCHIVE", "layout_evidence": "previously_reported",
            "payload_hex": payload.hex(), **sample,
        }
        output.write(json.dumps(row, allow_nan=False, ensure_ascii=False) + "\n")


def scan_path(path, output, stats):
    paths = sorted(p for p in path.rglob("*") if p.is_file()) if path.is_dir() else [path]
    for item in paths:
        if item.suffix.lower() == ".zip":
            with zipfile.ZipFile(item) as archive:
                for info in archive.infolist():
                    if info.is_dir() or Path(info.filename).suffix.lower() not in EXTENSIONS:
                        continue
                    with archive.open(info) as stream:
                        scan_stream(stream, f"{item.name}:{info.filename}", output, stats)
        elif item.suffix.lower() in EXTENSIONS:
            with item.open("rb") as stream:
                scan_stream(stream, str(item), output, stats)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sources", nargs="+", type=Path)
    parser.add_argument("--profile", required=True, choices=[PROFILE],
                        help="Operator must verify archive firmware/profile")
    parser.add_argument("--output", type=Path, required=True,
                        help="New JSONL output (will not overwrite existing files)")
    args = parser.parse_args()
    for path in args.sources:
        if not path.exists():
            parser.error(f"not found: {path}")
    stats = Counter()
    # Exclusive creation prevents accidental destruction of source archives.
    with args.output.open("x", encoding="utf-8") as output:
        for path in args.sources:
            scan_path(path, output, stats)
    print(json.dumps(dict(stats), indent=2), file=sys.stderr)
    return 0 if stats["decoded_battery_records"] else 2


if __name__ == "__main__":
    raise SystemExit(main())
