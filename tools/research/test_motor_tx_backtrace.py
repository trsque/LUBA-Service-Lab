#!/usr/bin/env python3
"""Synthetic-only regression tests for Stage 6 motor TX static callsite census."""
import struct
import unittest

from motor_can_tx_xrefs import FLASH_BASE
from motor_tx_backtrace import direct_call_index, reverse_call_paths, analyse


def make_motor_ota():
    image = bytearray(b"\x00\xBF" * 80)  # Thumb NOPs
    # BL relative immediate zero: branch to PC+4.
    image[0:4] = b"\x00\xF0\x00\xF8"    # 0x08020000 -> 0x08020004
    image[4:8] = b"\x00\xF0\x00\xF8"    # 0x08020004 -> 0x08020008
    image[8:10] = b"\x70\x47"           # bx lr
    return b"ATOJ" + bytes(28) + bytes(image)


class TestMotorBacktrace(unittest.TestCase):
    def test_callers_from_two_sites(self):
        from motor_can_tx_xrefs import to_thumb
        image = to_thumb(make_motor_ota())
        idx = direct_call_index(image)
        self.assertIn(FLASH_BASE, idx[FLASH_BASE + 4])
        self.assertIn(FLASH_BASE + 4, idx[FLASH_BASE + 8])
        assert_report = reverse_call_paths(idx, FLASH_BASE + 8, 3, 16)
        self.assertEqual(assert_report["candidate_direct_caller_sites"],
                         [f"0x{FLASH_BASE + 4:08X}"])
        self.assertTrue(assert_report["no_recursive_claim"])

    def test_full_report_keeps_evidence_limits(self):
        report = analyse(make_motor_ota(), FLASH_BASE + 4)
        self.assertEqual(report["tx"]["all_direct_callers"], 1)
        self.assertEqual(report["tx"]["candidate_direct_caller_sites"],
                         [f"0x{FLASH_BASE:08X}"])
        self.assertTrue(any("encoder" in q.lower() for q in report["negative_proofs"]))
        self.assertEqual(report["image_length"], 160)

    def test_stop_at_invalid_ota_header(self):
        with self.assertRaises(ValueError):
            analyse(b"BADD" + bytes(160), FLASH_BASE + 4)


if __name__ == "__main__":
    unittest.main()
