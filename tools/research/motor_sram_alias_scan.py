#!/usr/bin/env python3
"""Conservative motor OTA SRAM alias/use scanner (Stage 16, read-only).

This static scanner follows PC-relative SRAM literal loads inside *one basic
block* and resolves memory references through known registers and ADD/SUB/MOV.
It intentionally STOPS at all control transfers, aliases or unknown register
writes rather than inventing dataflow across damaged firmware.

Usage:
 pip install "capstone>=5,<6"
 python motor_sram_alias_scan.py luba_motor_v3.0.0.175_*.ota --out aliases.json

Output is candidate source-code evidence; it is NOT a firmware-backed proof
that a Hall edge was received, nor a live sensor-health check.
"""
from __future__ import annotations

import argparse
import collections
import hashlib
import json
from pathlib import Path
import struct

from motor_can_tx_xrefs import FLASH_BASE, load_motor_image, to_thumb

RAM_LO = 0x20000000
RAM_HI = 0x40000000
STAGE_TARGETS = {
    0x240009AC: "TIM3 A update-event byte (candidate)",
    0x240009B0: "TIM3 A CCR1 data slot (not proven base)",
    0x24000FF0: "TIM1 B update-event byte (candidate)",
    0x24000FF4: "TIM1 B CCR1 data slot (vector questionable)",
    0x240009C8: "motor A computed float (+0x1AC)",
    0x2400100C: "motor B computed float (+0x1AC)",
    0x24000E48: "motor A status (+0x62C)",
    0x2400148C: "motor B status (+0x62C)",
    0x240034FA: "aggregate status",
    0x240036EC: "selector-3 buffer byte",
    0x240036ED: "selector-3 event byte",
    0x240036EE: "selector-3 counter",
    0x240036F4: "selector-3 computed 16-bit value",
}

# Disassembly is anchored at independently recognized LDR-to-PC literal instructions.
# It is not a full control-flow graph. Literal pools may contain coincidental opcodes.
def load_capstone():
    from capstone import Cs, CS_ARCH_ARM, CS_MODE_THUMB
    from capstone.arm import (
        ARM_OP_REG, ARM_OP_IMM, ARM_OP_MEM, ARM_REG_PC
    )
    md = Cs(CS_ARCH_ARM, CS_MODE_THUMB)
    md.detail = True
    return md, ARM_OP_REG, ARM_OP_IMM, ARM_OP_MEM, ARM_REG_PC


def _regname(md, ident):
    return md.reg_name(ident)


def _byte_width(mnemonic):
    m = mnemonic.split(".")[0].lower()
    if m.startswith(("ldrb", "strb")):
        return 1
    if m.startswith(("ldrh", "strh")):
        return 2
    if m.startswith(("vldr", "vstr")):
        return 4  # Could be double, unknown: 4 is only a nominal hint.
    return 4


def _is_control(mnemonic: str) -> bool:
    m = mnemonic.lower().split(".")[0]
    if m in {"bx", "bl", "blx", "cbz", "cbnz", "pop", "tbb", "tbh",
             "svc", "udf", "bkpt"}:
        return True
    if m == "b" or m.startswith("b.") or m.startswith("bne") or m.startswith("beq") \
            or m.startswith("bgt") or m.startswith("ble") or m.startswith("bhs") \
            or m.startswith("blo") or m.startswith("bcs") or m.startswith("bcc") \
            or m.startswith("bmi") or m.startswith("bpl") or m.startswith("bge") \
            or m.startswith("blt"):
        return True
    return False


def _ops(inst):
    return inst.operands


def _read_word_from_flash(img: bytes, at: int) -> int | None:
    off = at - FLASH_BASE
    if 0 <= off <= len(img) - 4:
        return struct.unpack_from("<I", img, off)[0]
    return None


def _literal_load(img, inst, mem_op, ARM_REG_PC):
    if mem_op.mem.base != ARM_REG_PC:
        return None
    addr = ((inst.address + 4) & ~3) + mem_op.mem.disp
    word = _read_word_from_flash(img, addr)
    return (addr, word) if word is not None else None


def _track_simple_instructions(md, img, start: int, max_insts: int = 48):
    """Trace only a local straight-line segment, tracking explicit SRAM pointers.

    A previously loaded pointer becomes unknown after calls or unknown write
    operations. Return discovered access records plus seed literal data.
    """
    ARM_OP_REG, ARM_OP_IMM, ARM_OP_MEM, ARM_REG_PC = _track_simple_instructions.types
    regs = {}
    records = []
    seeded = None
    address = start
    for index in range(max_insts):
        off = address - FLASH_BASE
        if off < 0 or off + 2 > len(img):
            break
        insn = next(md.disasm(img[off:off + 4], address, count=1), None)
        if insn is None or insn.address != address:
            break
        ops = _ops(insn)
        mnemonic = insn.mnemonic.lower().split(".")[0]
        oldregs = dict(regs)
        newregs = dict(regs)
        known_write = None

        if mnemonic.startswith(("ldr", "str", "vldr", "vstr")):
            memops = [(k, op) for k, op in enumerate(ops) if op.type == ARM_OP_MEM]
            if memops:
                mem_idx, mem_op = memops[-1]
                base = mem_op.mem.base
                disp = mem_op.mem.disp
                if mnemonic.startswith("ldr") and base == ARM_REG_PC:
                    seed = _literal_load(img, insn, mem_op, ARM_REG_PC)
                    if seed and len(ops) and ops[0].type == ARM_OP_REG:
                        literal_at, const = seed
                        if RAM_LO <= const < RAM_HI:
                            seeded = (literal_at, const)
                            known_write = (ops[0].reg, const)
                elif base in oldregs:
                    target = oldregs[base] + disp
                    if RAM_LO <= target < RAM_HI:
                        records.append({
                            "address":f"0x{insn.address:08X}",
                            "bytes":insn.bytes.hex().upper(),
                            "instruction":f"{insn.mnemonic} {insn.op_str}".strip(),
                            "operation":"READ" if mnemonic.startswith(("ldr", "vldr")) else "WRITE",
                            "ram_address":f"0x{target:08X}",
                            "nominal_width_bytes":_byte_width(mnemonic),
                            "meaning_if_known":STAGE_TARGETS.get(target),
                            "base_address":f"0x{oldregs[base]:08X}",
                            "base_register":_regname(md, base),
                            "offset":disp,
                        })

        if mnemonic in {"mov", "movs"} and len(ops) == 2 and ops[0].type == ARM_OP_REG:
            src = ops[1]
            if src.type == ARM_OP_REG and src.reg in oldregs:
                known_write = (ops[0].reg, oldregs[src.reg])
            elif src.type == ARM_OP_IMM:
                known_write = (ops[0].reg, src.imm)
        elif mnemonic in {"add", "adds", "sub", "subs"}:
            if len(ops) >= 2 and ops[0].type == ARM_OP_REG:
                dst = ops[0].reg
                if len(ops) == 3 and ops[1].type == ARM_OP_REG and ops[2].type == ARM_OP_IMM:
                    base, offset = ops[1].reg, ops[2].imm
                    if base in oldregs:
                        known_write = (dst, oldregs[base] +
                                       (offset if mnemonic.startswith("add") else -offset))
                elif len(ops) == 2 and ops[1].type == ARM_OP_IMM and dst in oldregs:
                    known_write = (dst, oldregs[dst] +
                                   (ops[1].imm if mnemonic.startswith("add") else -ops[1].imm))

        # Invalidate registers explicitly overwritten by operations that are
        # not covered by our small straight-line constant-propagation model.
        try:
            _reads, writes = insn.regs_access()
        except Exception:
            writes = []
        for r in writes:
            if r in newregs:
                del newregs[r]
        if known_write is not None:
            reg, value = known_write
            if RAM_LO <= value < RAM_HI:
                newregs[reg] = value
            else:
                newregs.pop(reg, None)

        regs = newregs
        if _is_control(insn.mnemonic):
            break
        address += insn.size
    return seeded, records


def candidate_literals(img: bytes):
    md, ARM_OP_REG, ARM_OP_IMM, ARM_OP_MEM, ARM_REG_PC = load_capstone()
    _track_simple_instructions.types = (ARM_OP_REG, ARM_OP_IMM, ARM_OP_MEM, ARM_REG_PC)
    for off in range(0, len(img) - 3, 2):
        instr = next(md.disasm(img[off:off+4], FLASH_BASE + off, count=1), None)
        if not instr or len(instr.operands) < 2:
            continue
        if instr.mnemonic.lower().split(".")[0] != "ldr":
            continue
        if instr.operands[0].type != ARM_OP_REG or instr.operands[1].type != ARM_OP_MEM:
            continue
        literal = _literal_load(img, instr, instr.operands[1], ARM_REG_PC)
        if literal and RAM_LO <= literal[1] < RAM_HI:
            yield instr.address, literal


def scan(ota: bytes):
    img = to_thumb(ota)
    md, ARM_OP_REG, ARM_OP_IMM, ARM_OP_MEM, ARM_REG_PC = load_capstone()
    _track_simple_instructions.types = (ARM_OP_REG, ARM_OP_IMM, ARM_OP_MEM, ARM_REG_PC)
    entries = []
    hits = []
    for seed, (literal_addr, value) in candidate_literals(img):
        anchor, records = _track_simple_instructions(md, img, seed)
        if anchor:
            entries.append({
                "anchor_instruction":f"0x{seed:08X}",
                "flash_literal_at":f"0x{literal_addr:08X}",
                "flash_literal_value":f"0x{value:08X}",
                "candidate_ram_access_count":len(records),
            })
            for item in records:
                item["anchor_instruction"] = f"0x{seed:08X}"
                hits.append(item)
    # Deduplicate multiple anchor paths and preserve original provenance.
    unique = {}
    for hit in hits:
        k = (hit["address"],hit["operation"],hit["ram_address"])
        if k not in unique:
            unique[k] = hit
    return {
        "motor_ota_sha256":hashlib.sha256(ota).hexdigest(),
        "flash_base":f"0x{FLASH_BASE:08X}",
        "method":"single-basic-block SRAM literal propagation, static only",
        "limitations":[
            "No interpretation of Hall/encoder flags without hardware validation.",
            "Literal-pool halfword coincidences can be false positives.",
            "Stops at branches/calls; absence of a hit does not prove no access.",
            "No calculated pointer accesses across interprocedural flow.",
            "Inferred source/target RAM addresses have static-candidate confidence."
        ],
        "anchors":entries,
        "hits":list(unique.values()),
        "watched_hits":[x for x in unique.values() if x["meaning_if_known"]],
    }


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("ota", type=Path, help="Motor .ota or LUBA firmware archive .zip")
    ap.add_argument("--out", type=Path, default=Path("motor_ram_alias_candidates.json"))
    args = ap.parse_args()
    raw, filename = load_motor_image(args.ota)
    result = scan(raw)
    result["motor_ota_filename"] = filename
    args.out.write_text(json.dumps(result,indent=2),encoding="utf-8")
    print(f"Anchors {len(result['anchors'])}, total RAM accesses {len(result['hits'])}, "
          f"watched matches {len(result['watched_hits'])}")
    print(f"Saved {args.out}")


if __name__ == "__main__":
    main()
