#!/usr/bin/env python3
"""Read-only AGLX schema census for LUBA MCU .raw / ZIP archives.

Research purpose: discover *exported* motor/drive/sensor fields not currently
decoded by Service Lab. This never sends commands to robots and does not label
any field as Hall/encoder feedback without independent validation.

Frame: 5A | record_id u16le | MCU timestamp u64le | length u16le |
       CRC8 Dallas/Maxim | payload | CRC16 Modbus.
The special record_id 0 advertises schema names and field descriptors.
"""
from __future__ import annotations

import argparse
import collections
import contextlib
import io
import json
import pathlib
import re
import struct
import sys
import zipfile

SENSOR_WORDS = re.compile(
    r"encod|hall|resolver|sensor|tach|feedback|wheel|motor|knife|"
    r"cutter|mos|phase|rotor|pulse|velocity|speed|rpm|fault|"
    r"error|stall|driver|commutat|current|temperat|position",
    re.I,
)
TYPE_WIDTHS = {0: 1, 1: 1, 2: 2, 3: 2, 8: 4, 9: 8}
CHUNK_SIZE = 1024 * 1024
MAX_PAYLOAD = 65535


def crc8_maxim(data: bytes | memoryview) -> int:
    crc = 0
    for b in data:
        crc ^= b
        for _ in range(8):
            crc = (crc >> 1) ^ (0x8C if crc & 1 else 0)
    return crc


def crc16_modbus(data: bytes | memoryview) -> int:
    crc = 0xFFFF
    for b in data:
        crc ^= b
        for _ in range(8):
            crc = (crc >> 1) ^ (0xA001 if crc & 1 else 0)
    return crc


def frames(stream, stats: dict):
    """Yield (id, MCU timestamp in us, bytes) after CRC8 + CRC16 validation.

    Handles split frames across chunks, junk bytes, and partial final records.
    The entire file is never loaded into memory.
    """
    buffer = bytearray()
    eof = False
    while True:
        if not eof and len(buffer) < CHUNK_SIZE + MAX_PAYLOAD + 16:
            part = stream.read(CHUNK_SIZE)
            if part:
                buffer.extend(part)
            else:
                eof = True
        cursor = 0
        while cursor + 16 <= len(buffer):
            start = buffer.find(0x5A, cursor)
            if start < 0:
                cursor = len(buffer)
                break
            if len(buffer) - start < 14:
                cursor = start
                break
            header = buffer[start:start + 14]
            length = struct.unpack_from("<H", header, 11)[0]
            frame_len = length + 16
            if length > MAX_PAYLOAD:
                stats["invalid_length"] += 1
                cursor = start + 1
                continue
            if len(buffer) - start < frame_len:
                if not eof:
                    cursor = start
                    break
                stats["truncated"] += 1
                cursor = start + 1
                continue
            if crc8_maxim(header[:13]) != header[13]:
                stats["bad_crc8"] += 1
                cursor = start + 1
                continue
            wire_crc = struct.unpack_from("<H", buffer, start + 14 + length)[0]
            if crc16_modbus(memoryview(buffer)[start:start + 14 + length]) != wire_crc:
                stats["bad_crc16"] += 1
                cursor = start + 1
                continue
            record_id, timestamp_us = struct.unpack_from("<HQ", header, 1)
            payload = bytes(buffer[start + 14:start + 14 + length])
            stats["good"] += 1
            yield record_id, timestamp_us, payload
            cursor = start + frame_len
        if cursor:
            del buffer[:cursor]
        if eof:
            break


def _text(data: bytes) -> str:
    return data.decode("utf-8", errors="replace").strip("\x00 ")


def parse_schema(payload: bytes):
    """Parse AGLX metadata record 0 (NOT a motor report by itself)."""
    if len(payload) < 4:
        return None
    rec_id, count, name_len = struct.unpack_from("<HBB", payload, 0)
    if not 0 < name_len <= 96 or count > 100 or 4 + name_len > len(payload):
        return None
    at = 4
    name = _text(payload[at:at + name_len])
    at += name_len
    fields = []
    for _ in range(count):
        if at + 3 > len(payload):
            return None
        typ, idx, nlen = struct.unpack_from("<BBB", payload, at)
        at += 3
        if nlen > 128 or at + nlen > len(payload):
            return None
        label = _text(payload[at:at + nlen])
        at += nlen
        fields.append({"index": idx, "name": label, "type": typ,
                       "type_width": TYPE_WIDTHS.get(typ)})
    if not name or not all(f["name"] for f in fields):
        return None
    return {"record_id": rec_id, "name": name,
            "fields": fields, "advertised_payload_width": sum(
                f["type_width"] for f in fields
                if f["type_width"] is not None
            ) if all(f["type_width"] is not None for f in fields) else None}


def make_census(sources: list[pathlib.Path], sample_limit: int = 3):
    counts = collections.Counter()
    file_counts = collections.Counter()
    schema_by_id = {}
    record_lengths = collections.defaultdict(collections.Counter)
    time_ranges = {}
    samples = collections.defaultdict(list)
    stats = collections.Counter()
    source_summaries = []

    def ingest_stream(file_label, stream):
        local_stats = collections.Counter()
        local_counts = collections.Counter()
        for record_id, stamp, payload in frames(stream, local_stats):
            counts[record_id] += 1
            local_counts[record_id] += 1
            record_lengths[record_id][len(payload)] += 1
            t = time_ranges.setdefault(record_id, [stamp, stamp])
            t[0], t[1] = min(t[0], stamp), max(t[1], stamp)
            if record_id == 0:
                schema = parse_schema(payload)
                if schema is not None:
                    key = (schema["record_id"], schema["name"])
                    schema_by_id[key] = schema
            if len(samples[record_id]) < sample_limit:
                samples[record_id].append({
                    "timestamp_us": stamp,
                    "first_64_bytes": payload[:64].hex().upper(),
                    "payload_bytes": len(payload),
                    "source": file_label,
                })
        stats.update(local_stats)
        file_counts.update(local_counts)
        source_summaries.append({"source": file_label,
                                 "valid_frames": local_stats["good"]})

    for source in sources:
        if source.is_dir():
            paths = sorted(p for p in source.rglob("*") if p.is_file())
        else:
            paths = [source]
        for path in paths:
            if path.suffix.lower() == ".zip":
                with zipfile.ZipFile(path) as archive:
                    for info in archive.infolist():
                        if info.is_dir() or not info.filename.lower().endswith(
                                (".raw", ".aglx", ".dat")):
                            continue
                        with archive.open(info) as stream:
                            ingest_stream(f"{path.name}:{info.filename}", stream)
            elif path.suffix.lower() in (".raw", ".aglx", ".dat"):
                with path.open("rb") as stream:
                    ingest_stream(str(path), stream)

    all_schemas = sorted(schema_by_id.values(), key=lambda x: (x["record_id"], x["name"]))
    candidates = []
    for schema in all_schemas:
        names = [schema["name"]] + [f["name"] for f in schema["fields"]]
        matched = [name for name in names if SENSOR_WORDS.search(name)]
        if matched:
            candidates.append({
                **schema, "matched_names": matched,
                "observed_frames": counts[schema["record_id"]],
                "observed_payload_lengths": dict(record_lengths[schema["record_id"]]),
                "first_samples": samples[schema["record_id"]],
                "evidence": "ROBOT-ADVERTISED SCHEMA; semantic sensor mapping unverified",
            })
    return {
        "method": "CRC-validated AGLX metadata census, offline/read-only",
        "limitations": [
            "A schema name alone is not evidence of a physical encoder pin/edge.",
            "Records may be stored asynchronously and need not be live.",
            "Absence from exported AGLX does not prove absence in motor MCU.",
            "Never assign individual motor/Hall state without independent validation.",
        ],
        "sources": source_summaries,
        "integrity": dict(stats),
        "record_counts": {f"0x{key:04X}": value for key, value in sorted(counts.items())},
        "time_ranges_us": {f"0x{key:04X}": value for key, value in sorted(time_ranges.items())},
        "all_schemas": all_schemas,
        "motor_sensor_candidates": candidates,
    }


def main() -> int:
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("sources", nargs="+", type=pathlib.Path, help="MCU .raw, directory, or ZIP")
    p.add_argument("--output", type=pathlib.Path, default=pathlib.Path("aglx_schema_census.json"))
    p.add_argument("--samples-per-record", type=int, default=3)
    a = p.parse_args()
    for source in a.sources:
        if not source.exists():
            p.error(f"not found: {source}")
    result = make_census(a.sources, max(0, min(10, a.samples_per_record)))
    a.output.write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"CRC-valid frames: {result['integrity'].get('good', 0):,}")
    print(f"Record schemas: {len(result['all_schemas'])}")
    print(f"Motor/sensor candidate schemas: {len(result['motor_sensor_candidates'])}")
    print(f"Results: {a.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
