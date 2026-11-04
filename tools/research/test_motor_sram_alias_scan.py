#!/usr/bin/env python3
"""Synthetic proof-of-parser tests; never treat fixture frames as live Hall data."""
import struct
import unittest

from motor_sram_alias_scan import scan, STAGE_TARGETS


def ota_with(code, ram_literal):
    # ATOJ + 28-byte OTA header + machine code and one 32-bit literal.
    return b"ATOJ" + bytes(28) + code + struct.pack("<I", ram_literal)


class TestMotorSramAlias(unittest.TestCase):
    def test_literal_read_and_write(self):
        # 0x08020000: ldr r0, [pc, #4] (literal at 0x08020008)
        # 0x08020002: ldr r1, [r0, #8]
        # 0x08020004: str r1, [r0, #12]
        # 0x08020006: bx lr
        binary = ota_with(bytes.fromhex("01488168c1607047"), 0x240036EC)
        data = scan(binary)
        hits = data["hits"]
        self.assertTrue(any(x["ram_address"]=="0x240036F4" and
                            x["operation"]=="READ" for x in hits))
        self.assertTrue(any(x["ram_address"]=="0x240036F8" and
                            x["operation"]=="WRITE" for x in hits))
        self.assertTrue(any(x["ram_address"]=="0x240036F4" for x in
                            data["watched_hits"]))

    def test_add_immediate_alias(self):
        # ldr r0,[pc,#4]; adds r0,#4; ldrh r1,[r0,#4]; bx lr
        binary=ota_with(bytes.fromhex("0148043081887047"),0x240036EC)
        data=scan(binary)
        self.assertTrue(any(x["ram_address"]=="0x240036F4" and
                            x["operation"]=="READ" for x in data["hits"]))

    def test_reject_wrong_container(self):
        with self.assertRaises(ValueError):
            scan(b"NOPE" + bytes(80))

    def test_original_watchlist_labels_are_provisional(self):
        self.assertIn(0x240009B0, STAGE_TARGETS)
        self.assertIn("not proven",STAGE_TARGETS[0x240009B0])


if __name__ == "__main__":
    unittest.main()
