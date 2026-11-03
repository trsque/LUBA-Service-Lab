#!/usr/bin/env python3
"""LUBA Drive Board: OFFLINE dual-image firmware evidence dossier.

Accepts original separate motor and H723 .ota images. Uses byte-accurate file
hashes, the known flash address mapping, Capstone Thumb decoding and direct BL
cross-references. The purpose is to *check* prior conclusions in both images and
provide inspectable caller windows for the next producer/encoder investigation.

This script does not connect to, command, update or patch any mower.
No guessed physical CAN IDs, Hall values or encoder states are generated.
"""
from __future__ import annotations

import argparse
import collections
import hashlib
import json
import pathlib
import re
import struct

from motor_can_tx_xrefs import FLASH_BASE, make_disassembler, to_thumb
from motor_tx_backtrace import direct_call_index

EXPECTED_VERSION_HASHES = {
    "motor": "c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813",
    "h723": "485ddd96da0a7b389f18e9d2a5dcf32b583cc2d6c1cfc3cb8041a1d8dc473da4",
}
KEY_TARGETS = {
    "motor": {
        "generic_tx_dispatch": 0x0802567C,
        "fdcan_ram_packer": 0x08022EE8,
        "observed_tx_bl": 0x08022952,
        "fdcan_header_setup": 0x0802BAD2,
        "tim_irq3": 0x0802D684,
        "tim_irq5": 0x0802D6FC,
    },
    "h723": {
        "motor_receive_dispatcher": 0x08051D60,
        "left_status_handler": 0x08051F5E,
        "right_status_handler": 0x08051F88,
        "motor_status_consumer": 0x0803B190,
        "motor_status_logic": 0x0803AEE0,
        "motor_disconnect_counter": 0x0803AD58,
        "left_wheel_speed_getter": 0x08048E40,
        "right_wheel_speed_getter": 0x08049560,
    },
}
H723_SOFTWARE_ROUTE_IDS = (0x03042482, 0x030415C0)
LITERALS = {
    "motor": {
        "FDCAN1 peripheral base": 0x4000A000,
        "CAN message RAM": 0x4000AC00,
    },
    "h723": {
        "motor candidate statuses SRAM": 0x240035FC,
        "motor receive currents/temperatures SRAM": 0x20005AC8,
        "speed values SRAM": 0x300044C0,
        "motor communications counter SRAM": 0x380008FC,
    }
}


def decode_ota(data: bytes, kind: str) -> bytes:
    if len(data) < 64:
        raise ValueError(f"{kind}: too small")
    expected = b"ATOJ" if kind == "motor" else b"ATOE"
    if data[:4] != expected:
        raise ValueError(
            f"{kind}: header is {data[:4]!r}, expected {expected!r}; "
            "refusing to apply wrong flash mapping"
        )
    return data[32:]


def sha256(data: bytes):
    return hashlib.sha256(data).hexdigest()


def hex_literals(image: bytes, key: dict[str, int]):
    found = {}
    for label, value in key.items():
        needle = struct.pack("<I", value)
        matches = []
        idx = -1
        while True:
            idx = image.find(needle, idx + 1)
            if idx < 0:
                break
            matches.append(f"0x{FLASH_BASE + idx:08X}")
        found[label] = {
            "value": f"0x{value:08X}",
            "exact_literal_occurrences": matches,
            "note": "May miss MOVW/MOVT-composed addresses; literal presence does not prove use"
        }
    return found


def disassemble_window(image: bytes, address: int,
                       before: int = 48, after: int = 80):
    start = max(FLASH_BASE, (address - before) & ~1)
    end = min(FLASH_BASE + len(image), (address + after + 1) & ~1)
    if end <= start:
        return None
    start_offset, end_offset = start - FLASH_BASE, end - FLASH_BASE
    md = make_disassembler()
    instructions = list(md.disasm(image[start_offset:end_offset], start))
    return {
        "at": f"0x{address:08X}",
        "window_start": f"0x{start:08X}",
        "raw_hex": image[start_offset:end_offset].hex().upper(),
        "linear_disassembly_unverified_boundaries": [
            {"address": f"0x{ins.address:08X}",
             "bytes": ins.bytes.hex().upper(),
             "instruction": f"{ins.mnemonic} {ins.op_str}".strip()}
            for ins in instructions
        ],
    }


def prologue_candidates(image: bytes, site: int, max_back: int = 192):
    """Weak/provisional Thumb PUSH-with-LR candidates preceding a known call site.

    PUSH uses 16-bit encoding 1011010Mxxxxxxxx, with M=1 pushing LR.
    This does not disambiguate literal pools, interleaved functions or
    multi-entry routines; never treat it as a resolved function boundary.
    """
    if not FLASH_BASE <= site < FLASH_BASE + len(image):
        return []
    at = max(FLASH_BASE, site - max_back)
    out = []
    for address in range((at + 1) & ~1, site, 2):
        offset = address - FLASH_BASE
        halfword = struct.unpack_from("<H", image, offset)[0]
        if halfword & 0xFF00 == 0xB500:
            out.append(f"0x{address:08X}")
    return out[-10:]


def analyze_one(kind: str, file: pathlib.Path):
    ota = file.read_bytes()
    image = decode_ota(ota, kind)
    index = direct_call_index(image)
    targets = KEY_TARGETS[kind]
    results = {}
    for name, target in targets.items():
        if not FLASH_BASE <= target < FLASH_BASE + len(image):
            results[name] = {"address": f"0x{target:08X}", "in_range": False}
            continue
        callers = index.get(target, [])
        results[name] = {
            "address": f"0x{target:08X}",
            "in_range": True,
            "exact_static_bl_callers": [f"0x{c:08X}" for c in callers],
            "caller_candidates": [
                {
                    "site": f"0x{c:08X}",
                    "preceding_push_lr_candidates": prologue_candidates(image, c),
                    "disassembly": disassemble_window(image, c, before=48, after=40)
                }
                for c in callers[:32]
            ],
            "target_disassembly": disassemble_window(image, target, before=24, after=128),
            "overflow_callers": max(0, len(callers) - 32),
        }
    ids = {}
    for router in H723_SOFTWARE_ROUTE_IDS:
        raw_le = struct.pack("<I", router)
        count = 0
        start = -1
        matches = []
        while True:
            start = image.find(raw_le, start + 1)
            if start < 0:
                break
            count += 1
            if len(matches) < 50:
                matches.append(f"0x{FLASH_BASE + start:08X}")
        ids[f"0x{router:08X}"] = {
            "exact_uint32le_occurrence_count": count,
            "addresses": matches,
            "meaning": "H723 software route, physical arbitration ID NOT confirmed",
        }
    return {
        "file": file.name,
        "kind": kind,
        "sha256": sha256(ota),
        "matches_historical_sha256": sha256(ota) == EXPECTED_VERSION_HASHES[kind],
        "bytes": len(ota),
        "header_hex": ota[:32].hex().upper(),
        "flash_base": f"0x{FLASH_BASE:08X}",
        "image_bytes": len(image),
        "direct_thumb_bl_candidate_count": sum(map(len, index.values())),
        "literal_occurrences": hex_literals(image, LITERALS[kind]),
        "route_id_occurrences": ids,
        "key_targets": results,
    }


def analyze(motor: pathlib.Path, h723: pathlib.Path):
    return {
        "study": "LUBA firmware motor/H723 direct evidence dossier",
        "read_only": True,
        "files": {
            "motor": analyze_one("motor", motor),
            "h723": analyze_one("h723", h723),
        },
        "critical_unresolved_questions": [
            "Where do 3 motor status halfwords per side originate inside motor MCU?",
            "Are they sensor feedback, driver health, commutation or communication statuses?",
            "Which FDCAN producer serializes these specific motor values?",
            "Can a read-only external interface expose fresh sensor-level observations?",
        ],
        "important_caveats": [
            "Thumb BL scanning identifies static *candidate* caller sites, not executable CFG.",
            "PUSH/LR candidates do NOT prove real function boundaries.",
            "Software router values are NOT physical CAN arbitration IDs.",
            "Neither firmware strings nor timer usage prove physical Hall/encoder presence.",
            "Firmware is analyzed statically; there are no real sensor state observations."
        ],
    }


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("motor", type=pathlib.Path, help="luba_motor*.ota")
    p.add_argument("h723", type=pathlib.Path, help="luba2_chassis*.ota")
    p.add_argument("--json", type=pathlib.Path,
                   default=pathlib.Path("motor_h723_evidence.json"))
    args = p.parse_args()
    report = analyze(args.motor, args.h723)
    args.json.write_text(json.dumps(report, indent=2, ensure_ascii=False),
                         encoding="utf-8")
    for kind, item in report["files"].items():
        print(f"{kind.upper()}: {item['bytes']:,} bytes, "
              f"SHA256={item['sha256']}, matches previous hash: "
              f"{item['matches_historical_sha256']}")
        for key, target in item["key_targets"].items():
            print(f"  {key}: {len(target.get('exact_static_bl_callers', []))} BL references")
    print(f"Saved: {args.json}")


if __name__ == "__main__":
    main()
