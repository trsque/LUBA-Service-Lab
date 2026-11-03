#!/usr/bin/env python3
"""Synthetic-only tests for paired motor/H723 firmware static analysis."""
import pathlib
import struct
import tempfile
import unittest

from motor_can_tx_xrefs import FLASH_BASE
from driveboard_pair_probe import (
    analyze_one, decode_ota, hex_literals, prologue_candidates,
    disassemble_window, LITERALS
)


def demo_ota(kind="motor", length=512):
    prefix = b"ATOJ" if kind == "motor" else b"ATOE"
    data = bytearray(b"\x00\xBF" * (length // 2))
    # Thumb BL from first instruction -> following next instruction
    data[0:4] = b"\x00\xF0\x00\xF8"
    # Thumb PUSH {r4,lr} at offset 8
    data[8:10] = b"\x10\xB5"
    data[100:104] = struct.pack("<I", 0x4000A000)
    return prefix + bytes(28) + bytes(data)


class TestPairedProbe(unittest.TestCase):
    def test_firmware_headers_separately_validated(self):
        self.assertEqual(len(decode_ota(demo_ota("motor"), "motor")), 512)
        self.assertEqual(len(decode_ota(demo_ota("h723"), "h723")), 512)
        with self.assertRaises(ValueError):
            decode_ota(demo_ota("h723"), "motor")
        with self.assertRaises(ValueError):
            decode_ota(demo_ota("motor"), "h723")

    def test_exact_little_endian_literal_matches(self):
        code = decode_ota(demo_ota("motor"), "motor")
        refs = hex_literals(code, {"FDCAN1": 0x4000A000})
        self.assertIn(f"0x{FLASH_BASE+100:08X}", refs["FDCAN1"]["exact_literal_occurrences"])

    def test_thumb_push_lr_candidates(self):
        code = decode_ota(demo_ota("motor"), "motor")
        guesses = prologue_candidates(code, FLASH_BASE+20)
        self.assertIn(f"0x{FLASH_BASE+8:08X}", guesses)

    def test_disassembler_window(self):
        code = decode_ota(demo_ota("motor"), "motor")
        report = disassemble_window(code, FLASH_BASE+8, before=8, after=12)
        self.assertEqual(report["at"], f"0x{FLASH_BASE+8:08X}")
        self.assertTrue(report["linear_disassembly_unverified_boundaries"])

    def test_binary_is_not_assumed_real_hall_feedback(self):
        with tempfile.TemporaryDirectory() as td:
            f = pathlib.Path(td) / "motor.ota"
            f.write_bytes(demo_ota("motor"))
            report = analyze_one("motor", f)
            self.assertFalse(report["matches_historical_sha256"])
            self.assertEqual(report["bytes"], 544)
            self.assertIn("route_id_occurrences", report)


if __name__ == "__main__":
    unittest.main()
