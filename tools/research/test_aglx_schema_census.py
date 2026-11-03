#!/usr/bin/env python3
"""Synthetic contract tests; never claims real encoder data."""
import io
import pathlib
import struct
import tempfile
import unittest
import zipfile

from aglx_schema_census import crc8_maxim, crc16_modbus, frames, parse_schema, make_census


def frame(record_id, stamp, payload):
    prefix = b"\x5A" + struct.pack("<HQH", record_id, stamp, len(payload))
    header = prefix + bytes([crc8_maxim(prefix)])
    return header + payload + struct.pack("<H", crc16_modbus(header + payload))


def schema(rec_id, name, fields):
    n = name.encode()
    output = struct.pack("<HBB", rec_id, len(fields), len(n)) + n
    for code, idx, label in fields:
        text = label.encode()
        output += struct.pack("<BBB", code, idx, len(text)) + text
    return output


class TestCensus(unittest.TestCase):
    def test_known_crc_vectors(self):
        # Established test vectors for CRC-8/MAXIM and CRC-16/MODBUS.
        self.assertEqual(crc8_maxim(b"123456789"), 0xA1)
        self.assertEqual(crc16_modbus(b"123456789"), 0x4B37)

    def test_schema_payload(self):
        obj = parse_schema(schema(0x01B0, "record_motor_debug",
                                  [(1, 0, "hall_raw"), (8, 1, "rpm")]))
        self.assertEqual(obj["record_id"], 0x01B0)
        self.assertEqual(obj["fields"][0]["name"], "hall_raw")
        self.assertEqual(obj["advertised_payload_width"], 5)

    def test_checksum_resynchronisation(self):
        good = frame(0, 100, schema(0x01B0, "motor_feedback",
                                    [(1, 0, "encoder_state")]))
        bad = bytearray(frame(0x01B0, 120, b"\x11"))
        bad[-1] ^= 0x01
        stream = io.BytesIO(b"noise" + good + bad + frame(0x01B0, 130, b"\x01"))
        stats = {}
        # frames expects a mutable counter.
        from collections import Counter
        c = Counter()
        result = list(frames(stream, c))
        self.assertEqual([r[0] for r in result], [0, 0x01B0])
        self.assertEqual(c["bad_crc16"], 1)
        self.assertEqual(c["good"], 2)

    def test_archive_schema_census(self):
        payload = schema(0x01B0, "record_motor_debug",
                         [(1, 0, "hall_raw"), (8, 1, "wheel_speed")])
        raw = frame(0, 100, payload) + frame(0x01B0, 101, b"\x01" + struct.pack("<f", 1.25))
        with tempfile.TemporaryDirectory() as folder:
            path = pathlib.Path(folder) / "mcu_nav_test.zip"
            with zipfile.ZipFile(path, "w") as z:
                z.writestr("mcu_nav_001.raw", raw)
                z.writestr("unrelated.txt", "skip")
            output = make_census([path])
        self.assertEqual(output["record_counts"]["0x01B0"], 1)
        self.assertEqual(len(output["motor_sensor_candidates"]), 1)
        self.assertIn("hall_raw", output["motor_sensor_candidates"][0]["matched_names"])
        self.assertEqual(output["motor_sensor_candidates"][0]["observed_payload_lengths"], {5: 1})

    def test_incomplete_frame_does_not_validate(self):
        from collections import Counter
        whole = frame(0x190, 102, b"012345")
        summary = Counter()
        self.assertEqual(list(frames(io.BytesIO(whole[:-2]), summary)), [])
        self.assertEqual(summary["good"], 0)


if __name__ == "__main__":
    unittest.main()
