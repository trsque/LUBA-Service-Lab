#!/usr/bin/env python3
"""LUBA motor-controller firmware: OFFLINE Thumb BL cross-reference explorer.

Input: a manufacturer firmware ZIP containing luba_motor*.ota, or a motor .ota.
Reproduces and extends the investigation of the FDCAN TX call chain. No device
communication, modifications, or speculative encoder/Hall labels.

Requires capstone>=5.0 (pip install capstone).
"""
from __future__ import annotations

import argparse
import hashlib
import json
import pathlib
import re
import struct
import zipfile

FLASH_BASE = 0x08020000
OTA_HEADER_BYTES = 32
KNOWN_TX_CALL_TARGET = 0x0802567C
KNOWN_TX_CALL_SITE = 0x08022952
KNOWN_RAM_PACKER = 0x08022EE8
KNOWN_MESSAGE_RAM = 0x4000AC00


def load_motor_image(path: pathlib.Path) -> tuple[bytes, str]:
    """Return original motor OTA bytes; never load the entire outer firmware ZIP."""
    if path.suffix.lower() == ".ota":
        return path.read_bytes(), str(path)
    if not zipfile.is_zipfile(path):
        raise ValueError("Input must be manufacturer ZIP or motor .ota")
    with zipfile.ZipFile(path) as archive:
        names = [item for item in archive.infolist()
                 if not item.is_dir()
                 and re.search(r"(luba[_-]?motor).*\.ota$", item.filename, re.I)
                 and item.file_size <= 16_000_000]
        if len(names) != 1:
            raise ValueError(f"Expected one matching luba_motor*.ota, found {len(names)}; "
                             "extract the motor OTA and pass it directly if nested")
        info = names[0]
        return archive.read(info), info.filename


def to_thumb(ota: bytes) -> bytes:
    if len(ota) < OTA_HEADER_BYTES + 32:
        raise ValueError("OTA too small")
    if ota[:4] != b"ATOJ":
        raise ValueError(f"Unexpected motor OTA header {ota[:4]!r}; refuse speculative mapping")
    return ota[OTA_HEADER_BYTES:]


def make_disassembler():
    try:
        from capstone import Cs, CS_ARCH_ARM, CS_MODE_THUMB
    except ImportError as exc:
        raise RuntimeError("Install capstone>=5.0: pip install capstone") from exc
    return Cs(CS_ARCH_ARM, CS_MODE_THUMB)


def instruction_at(img: bytes, address: int, md=None):
    """Decode exactly at a known address; code/data boundaries still require review."""
    if address % 2 or not FLASH_BASE <= address < FLASH_BASE + len(img):
        return None
    md = md or make_disassembler()
    off = address - FLASH_BASE
    found = list(md.disasm(img[off:off + 4], address, count=1))
    if not found or found[0].address != address:
        return None
    inst = found[0]
    return {"address": f"0x{address:08X}", "bytes": inst.bytes.hex().upper(),
            "mnemonic": inst.mnemonic, "operands": inst.op_str}


def _direct_branch_target(inst) -> int | None:
    if inst.mnemonic != "bl":
        return None
    match = re.search(r"0x[0-9a-f]+", inst.op_str, re.I)
    return int(match.group(), 16) if match else None


def find_direct_callers(img: bytes, target: int, md=None) -> list[int]:
    """Find raw Thumb BL opcode candidates at every even address.

    Compared to a single full-image linear sweep, the explicit halfword scan
    does not lose synchronisation after embedded data. Each candidate is
    independently decoded and only an exact BL to the target is accepted.
    Callers are *static candidates*: execution and packet semantics unproven.
    """
    md = md or make_disassembler()
    callers = []
    for off in range(0, len(img) - 3, 2):
        first, second = struct.unpack_from("<HH", img, off)
        if (first & 0xF800) != 0xF000 or (second & 0xD000) != 0xD000:
            continue
        address = FLASH_BASE + off
        inst = next(md.disasm(img[off:off + 4], address, count=1), None)
        if inst and len(inst.bytes) == 4 and _direct_branch_target(inst) == target:
            callers.append(address)
    return callers


def code_window(img: bytes, address: int, before: int = 64, after: int = 28,
                md=None) -> dict:
    md = md or make_disassembler()
    start = max(FLASH_BASE, (address - before) & ~1)
    end = min(FLASH_BASE + len(img), (address + after + 1) & ~1)
    section = img[start - FLASH_BASE:end - FLASH_BASE]
    items = []
    for instruction in md.disasm(section, start):
        items.append({"address": f"0x{instruction.address:08X}",
                      "op": f"{instruction.mnemonic} {instruction.op_str}".strip()})
    return {"at": f"0x{address:08X}",
            "hex": section.hex().upper(), "window_start": f"0x{start:08X}",
            "disassembly_unverified_boundaries": items}


def analyse(ota: bytes, targets: list[int]) -> dict:
    img = to_thumb(ota)
    md = make_disassembler()
    sha = hashlib.sha256(ota).hexdigest()
    sites = {}
    for target in targets:
        calls = find_direct_callers(img, target, md)
        sites[f"0x{target:08X}"] = {
            "candidate_BL_callers": [f"0x{x:08X}" for x in calls],
            "windows": [code_window(img, site, md=md) for site in calls[:30]],
            "overflow_candidate_count": max(0, len(calls) - 30)
        }
    known = {
        f"0x{a:08X}": instruction_at(img, a, md)
        for a in (KNOWN_TX_CALL_SITE, 0x080256E2, 0x080256EC,
                  0x08022E34, 0x0802BAD2)
    }
    word = struct.pack("<I", KNOWN_MESSAGE_RAM)
    message_ram_literals = [f"0x{FLASH_BASE + i:08X}"
                            for i in range(0, len(img)-3)
                            if img[i:i+4] == word]
    return {
        "scope": "OFFLINE; Thumb code/data inference; no runtime CAN identity",
        "motor_ota_sha256": sha,
        "flash_base": f"0x{FLASH_BASE:08X}",
        "header": ota[:32].hex().upper(),
        "known_instructions": known,
        "message_ram_literal_addresses": message_ram_literals,
        "call_sites": sites,
        "research_gates": [
            "A BL call site alone does not identify a motor-status producer.",
            "Software H723 routing IDs have not been shown on physical CAN.",
            "No inference of Hall state, encoder edge counter, or PWM phase without dataflow proof.",
            "Validate with authentic passive bus captures and known-good/fault contrasts.",
        ]
    }


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("input", type=pathlib.Path, help="luba_motor*.ota or top-level Luba-VS firmware ZIP")
    p.add_argument("--target", action="append",
                   type=lambda s: int(s, 0), dest="targets",
                   help="Thumb function address. Repeatable; default known TX function.")
    p.add_argument("--out", type=pathlib.Path, default=pathlib.Path("motor_can_tx_xrefs.json"))
    a = p.parse_args()
    ota, name = load_motor_image(a.input)
    report = analyse(ota, a.targets or [KNOWN_TX_CALL_TARGET])
    report["source"] = name
    a.out.write_text(json.dumps(report, indent=2), encoding="utf-8")
    for target, entry in report["call_sites"].items():
        print(f"{target}: {len(entry['candidate_BL_callers'])} static BL candidates")
    print(f"Saved: {a.out}")


if __name__ == "__main__":
    main()
