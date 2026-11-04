#!/usr/bin/env python3
"""Synthetic-only, no actual Hall/pinout assertions."""
import struct
import unittest

from motor_tim3_gpio_provenance import analyse, EXPECTED_SHA256


def make_synthetic():
    image = bytearray(b"\x00\xBF" * 48)
    # 0: ldr r0,[pc,#4] -> literal at +8
    # 2: movs r1,#2
    # 4: str r1,[r0,#32] -> GPIOA_AFRL
    # 6: bx lr
    image[0:8] = b"\x01\x48\x02\x21\x01\x62\x70\x47"
    struct.pack_into("<I", image, 8, 0x58020000)
    # 16: ldr r0,[pc,#4] -> literal at +24
    # 18: ldr r2,[r0,#16] -> GPIOC_IDR
    # 20: bx lr; 22: nop
    image[16:24] = b"\x01\x48\x02\x69\x70\x47\x00\xBF"
    struct.pack_into("<I", image, 24, 0x58020800)
    return b"ATOJ" + bytes(28) + bytes(image)


class TestGPIOProvenance(unittest.TestCase):
    def test_gpio_af_write_and_input_read_are_distinct(self):
        result = analyse(make_synthetic(), allow_other_hash=True)
        self.assertFalse(result["matches_original_uploaded_ota"])
        hits = result["gpio_peripheral_accesses"]
        self.assertTrue(any(
            h["port"] == "GPIOA" and h["register"] == "AFRL" and
            h["access"] == "WRITE" and h["constant_written_if_proven"] == "0x00000002"
            for h in hits
        ), hits)
        self.assertTrue(any(
            h["port"] == "GPIOC" and h["register"] == "IDR" and h["access"] == "READ"
            for h in hits
        ), hits)

    def test_original_hash_required_by_default(self):
        with self.assertRaisesRegex(ValueError, "SHA-256 mismatch"):
            analyse(make_synthetic())

    def test_reject_bad_ota_header(self):
        with self.assertRaises(ValueError):
            analyse(b"NOTJ" + bytes(200), allow_other_hash=True)

    def test_report_rejects_physical_hall_claims(self):
        result = analyse(make_synthetic(), allow_other_hash=True)
        self.assertIn("physical Hall A/B/C pins", result["unproved"])
        self.assertTrue(result["pin_candidates"]["GPIO_IDR_is_input_snapshot_not_hall_edge_counter"])


if __name__ == "__main__":
    unittest.main()
