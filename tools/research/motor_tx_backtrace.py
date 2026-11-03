#!/usr/bin/env python3
"""Trace Motorola-side H723 FDCAN TX producer candidates (research only).

Actual package may be read as the manufacturer Luba-VS ZIP or an original .ota.
This tool performs *static* ARM Thumb analysis only, never talks to a robot.

Output is a sequence of precise BL references, NOT a reliable function call
graph (function boundaries may be ambiguous in a stripped or transformed OTA).
Nothing in the output is by itself proof of a Hall/encoder data producer.
"""
from __future__ import annotations

import argparse
import collections
import hashlib
import json
import pathlib
import re
import struct
from typing import Any

from motor_can_tx_xrefs import (
    FLASH_BASE, KNOWN_TX_CALL_TARGET, load_motor_image, make_disassembler,
    to_thumb, instruction_at, code_window
)

DEFAULT_MAX_DEPTH = 4
DEFAULT_MAX_NODES = 160
MAX_WINDOWS = 28


def direct_call_index(image: bytes) -> dict[int, list[int]]:
    """Scan all even addresses for Thumb-2 BL and resolve relative target.

    Avoid full linear disassembly across stripped firmware's code/data islands.
    2-byte candidate scan can still find false instructions in literal pools:
    callers are never asserted to be executable without external xref checks.
    """
    md = make_disassembler()
    calls: dict[int, list[int]] = collections.defaultdict(list)
    for off in range(0, len(image)-3, 2):
        h1, h2 = struct.unpack_from("<HH", image, off)
        if (h1 & 0xF800) != 0xF000 or (h2 & 0xD000) != 0xD000:
            continue
        at = FLASH_BASE + off
        instr = next(md.disasm(image[off:off+4], at, count=1), None)
        if instr is None or instr.mnemonic != "bl" or len(instr.bytes) != 4:
            continue
        result = re.fullmatch(r"#?(0x[0-9a-f]+|\d+)", instr.op_str.strip(), re.I)
        if result is None:
            continue
        target = int(result.group(1), 0)
        if FLASH_BASE <= target < FLASH_BASE + len(image):
            calls[target].append(at)
    return calls


def reverse_call_paths(
    index: dict[int, list[int]], target: int, depth: int, cap: int
) -> dict[str, Any]:
    """Follow BL caller sites as candidate nodes.

    A BL call site is an instruction address, not a *function entry*.
    Therefore BL->caller recursion beyond one hop is only meaningful when
    a candidate function-entry is inferred, which is not done here. Output
    separately records the immediate BL callers and the nearby call targets;
    it avoids pretending raw call-site addresses are function boundaries.
    """
    first = sorted(set(index.get(target, [])))[:cap]
    return {
        "target": f"0x{target:08X}",
        "candidate_direct_caller_sites": [f"0x{x:08X}" for x in first],
        "all_direct_callers": len(index.get(target, [])),
        "truncated": len(index.get(target, [])) > cap,
        "strict_provenance": "Thumb BL sites; actual function boundaries NOT established",
        "no_recursive_claim": True,
        "requested_depth": depth,
        "requires_next_step": (
            "Validate each call site in a real function CFG; identify "
            "the call site's argument setup and frame serializer before "
            "tracing the producer backwards."
        )
    }


def _disassemble_region(img: bytes, start: int, end: int) -> list[dict]:
    md = make_disassembler()
    at = max(FLASH_BASE, start & ~1)
    stop = min(FLASH_BASE + len(img), end)
    records = []
    for item in md.disasm(img[at - FLASH_BASE:stop - FLASH_BASE], at):
        records.append({
            "address": f"0x{item.address:08X}",
            "text": f"{item.mnemonic} {item.op_str}".strip()
        })
    return records


def summarize_site(img: bytes, site: int, window: int = 96) -> dict:
    md = make_disassembler()
    result = code_window(img, site, before=window, after=64, md=md)
    # Scan all immediate literal (LDR) and branch instructions; disassembly
    # near the guessed boundary is informational, not validated CFG.
    relevant = [
        item for item in result["disassembly_unverified_boundaries"]
        if re.search(r"\b(bl|blx|ldr|str|mov|movw|movt|cmp|cbz|cbnz|bne|beq)\b",
                     item["op"], re.I)
    ]
    return {
        "call_site": f"0x{site:08X}",
        "raw_hex": result["hex"],
        "candidate_instructions": relevant,
        "machine_code_window_start": result["window_start"],
        "status": "STATIC_CANDIDATE_UNVERIFIED_PRODUCER"
    }


def analyse(ota: bytes, tx_target: int = KNOWN_TX_CALL_TARGET) -> dict:
    img = to_thumb(ota)
    index = direct_call_index(img)
    xrefs = reverse_call_paths(index, tx_target, DEFAULT_MAX_DEPTH, DEFAULT_MAX_NODES)
    sites = index.get(tx_target, [])
    focus = {f"0x{x:08X}": instruction_at(img, x) for x in
             [0x08022952, 0x080256E2, 0x080256EC]}
    return {
        "analysis": "LUBA motor MCU FDCAN TX immediate caller site census",
        "otor_ota_sha256": hashlib.sha256(ota).hexdigest(),
        "motor_ota_sha256": hashlib.sha256(ota).hexdigest(),
        "image_header": ota[:32].hex().upper(),
        "image_length": len(img),
        "flash_base": f"0x{FLASH_BASE:08X}",
        "original_known_tx_evidence": focus,
        "tx": xrefs,
        "caller_site_contexts": [summarize_site(img, site) for site in sites[:MAX_WINDOWS]],
        "candidate_calls_in_total": sum(map(len, index.values())),
        "distinct_called_targets_in_image": len(index),
        "negative_proofs": [
            "A BL site is not necessarily a function entry.",
            "Cannot infer an actual FDCAN arbitration ID from H723 software route IDs.",
            "No assumption about encoder/Hall data or six 16-bit status meanings.",
            "No live robot data included; static binary has transformed or damaged segments."
        ]
    }


def main() -> int:
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("input", type=pathlib.Path, help="Luba-VS manufacturer ZIP or luba_motor*.ota")
    p.add_argument("--tx", type=lambda x:int(x, 0), default=KNOWN_TX_CALL_TARGET)
    p.add_argument("--out", type=pathlib.Path, default=pathlib.Path("motor_tx_backtrace.json"))
    args = p.parse_args()
    ota, filename = load_motor_image(args.input)
    result = analyse(ota, args.tx)
    result["original_motor_ota_filename"] = filename
    args.out.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(f"TX function 0x{args.tx:08X}: "
          f"{result['tx']['all_direct_callers']} candidate BL caller sites")
    print(f"Saved: {args.out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
