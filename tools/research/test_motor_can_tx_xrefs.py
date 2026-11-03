#!/usr/bin/env python3
"""Synthetic-only checks of the motor Thumb TX callsite inspector."""
import io
import pathlib
import tempfile
import unittest
import zipfile

from motor_can_tx_xrefs import (
    FLASH_BASE, find_direct_callers, load_motor_image, analyse, to_thumb
)


def synthetic_motor_ota():
    # Thumb little-endian: F000 F800 -> BL to PC+4.
    img = b"\x00\xF0\x00\xF8" + b"\x00\xBF" * 24
    return b"ATOJ" + bytes(28) + img


class TestTxXrefs(unittest.TestCase):
    def test_bl_target_decode(self):
        image = to_thumb(synthetic_motor_ota())
        self.assertEqual(find_direct_callers(image, FLASH_BASE + 4),
                         [FLASH_BASE])

    def test_analyse_reports_reproducible_callsite(self):
        result = analyse(synthetic_motor_ota(), [FLASH_BASE + 4])
        self.assertEqual(result["call_sites"][f"0x{FLASH_BASE + 4:08X}"]
                         ["candidate_BL_callers"], [f"0x{FLASH_BASE:08X}"])
        self.assertIn("motor_ota_sha256", result)
        self.assertIn("research_gates", result)

    def test_zip_motor_selection(self):
        with tempfile.TemporaryDirectory() as folder:
            path = pathlib.Path(folder) / "fw.zip"
            with zipfile.ZipFile(path, "w") as z:
                z.writestr("firmwares/luba_motor_v3.0.0.175.ota", synthetic_motor_ota())
                z.writestr("firmwares/other.ota", b"test")
            payload, name = load_motor_image(path)
            self.assertEqual(payload, synthetic_motor_ota())
            self.assertTrue(name.endswith("luba_motor_v3.0.0.175.ota"))

    def test_reject_wrong_header(self):
        with self.assertRaises(ValueError):
            to_thumb(b"BAD!" + bytes(128))


if __name__ == "__main__":
    unittest.main()
