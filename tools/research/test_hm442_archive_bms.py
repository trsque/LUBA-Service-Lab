#!/usr/bin/env python3
"""Synthetic regression tests; not validation against a real HM442 archive."""
from collections import Counter
import io
import json
import math
from pathlib import Path
import tempfile
import unittest
import zipfile

from hm442_archive_bms import (
    LAYOUT, RECORD_ID, RECORD_NAME, decode_payload, scan_stream, scan_path,
)
from test_aglx_schema_census import frame, schema


def sample():
    return LAYOUT.pack(0, 55, 60, 23.1, -0.64, 11, 60, 0, 0,
                       3.855, 3.856, 3.857, 3.855, 3.856, 3.857)


def metadata(name=RECORD_NAME):
    # Synthetic schema with the reported field widths, not OEM metadata.
    types = [1, 1, 1, 8, 8, 3, 1, 2, 2] + [8] * 6
    return frame(0, 1, schema(RECORD_ID, name,
                [(t, i, f"field_{i}") for i, t in enumerate(types)]))


class TestHM442ArchiveBms(unittest.TestCase):
    def scan(self, data):
        out, stats = io.StringIO(), Counter()
        scan_stream(io.BytesIO(data), "synthetic.raw", out, stats)
        return [json.loads(line) for line in out.getvalue().splitlines()], stats

    def test_layout_and_values(self):
        self.assertEqual(LAYOUT.size, 42)
        row = decode_payload(sample())
        self.assertEqual(row["quality"], "plausible")
        self.assertEqual(row["raw_fields"]["show_soc_percent"], 55)
        self.assertEqual(row["raw_fields"]["raw_soc_percent"], 60)
        self.assertEqual(row["raw_fields"]["battery_temperature_c"], 11)
        self.assertAlmostEqual(row["raw_fields"]["current_a"], -0.64, places=5)
        self.assertAlmostEqual(row["derived"]["cell_delta_mv"], 2, places=3)

    def test_zero_and_nonfinite(self):
        row = decode_payload(bytes(42))
        self.assertIn("initialization_zero", row["quality_flags"])
        self.assertIsNone(row["derived"])
        data = bytearray(sample())
        import struct
        struct.pack_into("<f", data, 3, math.nan)
        row = decode_payload(data)
        self.assertIn("nonfinite_float", row["quality_flags"])
        self.assertIsNone(row["raw_fields"]["pack_voltage_v"])
        self.assertIsNone(row["derived"])
        json.dumps(row, allow_nan=False)

    def test_wrong_length(self):
        with self.assertRaises(ValueError):
            decode_payload(sample()[:-1])
        rows, stats = self.scan(metadata() + frame(RECORD_ID, 2, sample()[:-1]))
        self.assertEqual(rows, [])
        self.assertEqual(stats["skipped_wrong_length"], 1)

    def test_schema_is_required_and_scoped(self):
        packet = frame(RECORD_ID, 2, sample())
        for data in [packet, metadata("other_record") + packet]:
            rows, stats = self.scan(data)
            self.assertEqual(rows, [])
            self.assertEqual(stats["skipped_missing_or_conflicting_schema"], 1)
        rows, stats = self.scan(metadata() + packet + metadata("other_record") + packet)
        self.assertEqual(len(rows), 1)
        self.assertEqual(rows[0]["data_kind"], "ARCHIVE")
        self.assertEqual(rows[0]["mcu_timestamp_us"], 2)
        self.assertEqual(stats["conflicting_schema"], 1)

    def test_crc_failure_is_not_decoded(self):
        bad = bytearray(frame(RECORD_ID, 2, sample()))
        bad[-1] ^= 1
        rows, stats = self.scan(metadata() + bad + frame(RECORD_ID, 3, sample()))
        self.assertEqual(len(rows), 1)
        self.assertEqual(rows[0]["mcu_timestamp_us"], 3)
        self.assertEqual(stats["bad_crc16"], 1)

    def test_zip_schema_does_not_leak_between_members(self):
        packet = frame(RECORD_ID, 2, sample())
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "synthetic.zip"
            with zipfile.ZipFile(path, "w") as archive:
                archive.writestr("a.raw", metadata() + packet)
                archive.writestr("b.raw", packet)
            out, stats = io.StringIO(), Counter()
            scan_path(path, out, stats)
        self.assertEqual(len(out.getvalue().splitlines()), 1)
        self.assertEqual(stats["skipped_missing_or_conflicting_schema"], 1)


if __name__ == "__main__":
    unittest.main()
