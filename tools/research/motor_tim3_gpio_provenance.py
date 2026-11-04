#!/usr/bin/env python3
"""Stage 17: LUBA Motor OTA GPIO provenance scanner (offline / read-only).

Goal: find the actual motor MCU GPIO configuration and possible IDR reads
associated with the firmware's TIM3 Hall-compatible mode.

Firmware-derived facts used as anchors:
 TIM3 init 0x0802BECC (base 0x40000400), Hall TI1S config 0x08028E54.
 Both are independent of *which GPIO pins* are wired on the motor board.

This scanner:
 - verifies the original ATOJ OTA and the expected vendor hash by default;
 - scans Thumb PC-relative LDR literals resolving to GPIOA..K bases;
 - follows one straight-line block of conservative register propagation;
 - reports GPIO MODER / AFRL / AFRH / IDR / PUPDR accesses with exact callsite
   bytes and any locally proven constant values;
 - reports unresolved candidates, never labels Hall A/B/C or an encoder fault.

The scan is not a whole-program CFG or a validated pinout. A HAL_GPIO_Init
function may use a generic GPIO pointer passed interprocedurally, which this
scan cannot establish. Unsupported operations poison register state.
No robot I/O, flash writes, CAN frames, or running firmware included.
"""
from __future__ import annotations
import argparse
import hashlib
import json
from pathlib import Path
import struct

from motor_can_tx_xrefs import FLASH_BASE, load_motor_image, to_thumb

EXPECTED_SHA256 = "c0e6762ad3c614610cb15c642901d4028a89c21528924d034d947c8ca2828813"
PORT_BASES = {0x58020000 + 0x400 * n: f"GPIO{chr(65+n)}" for n in range(11)}
GPIO_OFFSETS = {
    0x00: "MODER", 0x04: "OTYPER", 0x08: "OSPEEDR", 0x0C: "PUPDR",
    0x10: "IDR", 0x14: "ODR", 0x18: "BSRR", 0x1C: "LCKR",
    0x20: "AFRL", 0x24: "AFRH", 0x28: "BRR",
}
CONTROL = {"bl", "blx", "bx", "b", "cbz", "cbnz", "tbb", "tbh", "pop",
           "udf", "svc", "bkpt"}


def reader():
    from capstone import Cs, CS_ARCH_ARM, CS_MODE_THUMB
    from capstone.arm import ARM_OP_IMM, ARM_OP_MEM, ARM_OP_REG, ARM_REG_PC
    md = Cs(CS_ARCH_ARM, CS_MODE_THUMB)
    md.detail = True
    return md, ARM_OP_IMM, ARM_OP_MEM, ARM_OP_REG, ARM_REG_PC


def _read32(img: bytes, address: int):
    off = address - FLASH_BASE
    return struct.unpack_from("<I", img, off)[0] if 0 <= off <= len(img)-4 else None


def _literal(img, insn, op, pc):
    if op.mem.base != pc:
        return None
    at = ((insn.address + 4) & ~3) + op.mem.disp
    val = _read32(img, at)
    return (at, val) if val is not None else None


def _insn(img, addr, md):
    off = addr - FLASH_BASE
    if off < 0 or off + 2 > len(img):
        return None
    return next(md.disasm(img[off:off+4], addr, count=1), None)


def _control(name):
    core = name.lower().split(".")[0]
    return core in CONTROL or core.startswith(
        ("bne", "beq", "bge", "bgt", "ble", "blt", "bhs",
         "blo", "bcc", "bcs", "bmi", "bpl", "bvs", "bvc"))


def _track(img, addr, md, types, max_steps=40):
    IMM, MEM, REG, PC = types
    known = {}
    result = []
    port_arg_calls = []
    for _ in range(max_steps):
        i = _insn(img, addr, md)
        if not i or i.address != addr:
            break
        ops = i.operands
        op = i.mnemonic.lower().split(".")[0]
        nextval = None
        writes = []
        if op.startswith(("ldr", "str")) and len(ops) >= 2:
            mem = next((p for p in ops if p.type == MEM), None)
            if mem is not None:
                if op.startswith("ldr") and mem.mem.base == PC:
                    const = _literal(img, i, mem, PC)
                    if const and ops[0].type == REG:
                        nextval = (ops[0].reg, const[1])
                elif mem.mem.base in known:
                    accessed = known[mem.mem.base] + mem.mem.disp
                    base = accessed & ~0x3FF
                    if base in PORT_BASES and accessed - base in GPIO_OFFSETS:
                        value = None
                        if op.startswith("str") and ops[0].type == REG:
                            value = known.get(ops[0].reg)
                        result.append({
                            "site": f"0x{addr:08X}",
                            "machine_bytes": i.bytes.hex().upper(),
                            "op": f"{i.mnemonic} {i.op_str}",
                            "port": PORT_BASES[base],
                            "register": GPIO_OFFSETS[accessed - base],
                            "register_address": f"0x{accessed:08X}",
                            "access": "READ" if op.startswith("ldr") else "WRITE",
                            "constant_written_if_proven": f"0x{value:08X}" if value is not None else None,
                        })
        if op in ("mov", "movs", "movw", "movt") and len(ops) == 2 \
                and ops[0].type == REG:
            if ops[1].type == IMM:
                val = ops[1].imm
                if op == "movt":
                    if ops[0].reg in known:
                        val = (known[ops[0].reg] & 0xFFFF) | (val << 16)
                    else:
                        val = None
                if val is not None:
                    nextval = (ops[0].reg, val)
            elif ops[1].type == REG and ops[1].reg in known and op in ("mov","movs"):
                nextval = (ops[0].reg, known[ops[1].reg])
        elif op in ("add", "adds", "sub", "subs") and len(ops) in (2,3) \
                and ops[0].type == REG:
            if len(ops) == 3 and ops[1].type == REG and ops[2].type == IMM \
                    and ops[1].reg in known:
                delta = ops[2].imm * (1 if op.startswith("add") else -1)
                nextval = (ops[0].reg, known[ops[1].reg] + delta)
            if len(ops) == 2 and ops[1].type == IMM and ops[0].reg in known:
                delta = ops[1].imm * (1 if op.startswith("add") else -1)
                nextval = (ops[0].reg, known[ops[0].reg] + delta)
        if op in ("bl", "blx"):
            for reg, addrvalue in known.items():
                if md.reg_name(reg) == "r0" and addrvalue in PORT_BASES:
                    port_arg_calls.append({
                        "call_site": f"0x{i.address:08X}",
                        "call": f"{i.mnemonic} {i.op_str}",
                        "machine_bytes": i.bytes.hex().upper(),
                        "port_argument_r0": PORT_BASES[addrvalue],
                        "candidate_only": "Called function not proven to be HAL_GPIO_Init",
                    })
        try:
            _, writes = i.regs_access()
        except Exception:
            pass
        for r in writes:
            known.pop(r, None)
        if nextval is not None:
            known[nextval[0]] = nextval[1] & 0xFFFFFFFF
        if _control(i.mnemonic):
            break
        addr += i.size
    return result, port_arg_calls


def analyse(ota: bytes, allow_other_hash=False):
    img = to_thumb(ota)
    digest = hashlib.sha256(ota).hexdigest()
    if digest != EXPECTED_SHA256 and not allow_other_hash:
        raise ValueError(f"Original motor SHA-256 mismatch: {digest}; "
                         "use --allow-other-hash only for explicit test firmware")
    md, IMM, MEM, REG, PC = reader()
    literal_refs, hits, abi_calls = [], {}, {}
    for off in range(0, len(img)-3, 2):
        at = FLASH_BASE + off
        ins = _insn(img, at, md)
        if not ins or ins.mnemonic.lower().split(".")[0] != "ldr" \
                or len(ins.operands) < 2:
            continue
        if ins.operands[0].type != REG or ins.operands[1].type != MEM:
            continue
        ref = _literal(img, ins, ins.operands[1], PC)
        if not ref or ref[1] not in PORT_BASES:
            continue
        literal_refs.append({
            "load_at": f"0x{at:08X}",
            "literal_at": f"0x{ref[0]:08X}",
            "literal_value": f"0x{ref[1]:08X}",
            "port": PORT_BASES[ref[1]],
            "insn_bytes": ins.bytes.hex().upper()
        })
        accesses, calls = _track(img, at, md, (IMM, MEM, REG, PC))
        for h in accesses:
            hits[(h["site"], h["register_address"], h["access"])] = h
        for call in calls:
            abi_calls[(call["call_site"], call["port_argument_r0"])] = call
    by_register = {}
    for item in hits.values():
        key = f"{item['port']}.{item['register']}"
        by_register.setdefault(key, []).append(item)
    candidates = {
        "TIM3_AF2_pin_candidates": (
            "Must verify the exact motor MCU package and official AF table. "
            "No physical pin can be assigned from XOR/TIM3 initialization alone."
        ),
        "GPIO_IDR_is_input_snapshot_not_hall_edge_counter": True
    }
    return {
        "motor_ota_sha256": digest,
        "matches_original_uploaded_ota": digest == EXPECTED_SHA256,
        "analysis": "PC-relative GPIO-base literal tracking; single basic block",
        "tim3_hall_anchor": "0x0802BECC/0x08028E54",
        "gpio_base_literal_ldr_refs": literal_refs,
        "gpio_peripheral_accesses": list(hits.values()),
        "gpio_port_argument_calls": list(abi_calls.values()),
        "by_register": by_register,
        "pin_candidates": candidates,
        "unproved": [
            "physical Hall A/B/C pins",
            "runtime GPIO AF setting under HAL_GPIO_Init indirect calls",
            "GPIO IDR bit values during rotation",
            "separate Hall pins transmitted to H723 or BLE",
            "Hall/encoder health bits and the physical motor channel",
        ],
    }


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("ota", type=Path, help="Original luba_motor*.ota or firmware archive ZIP")
    p.add_argument("--out", type=Path, default=Path("motor_tim3_gpio_candidates.json"))
    p.add_argument("--allow-other-hash", action="store_true",
                   help="Only for deliberate comparisons; otherwise requires exact Motor 3.0.0.175 SHA256")
    a = p.parse_args()
    ota, filename = load_motor_image(a.ota)
    report = analyse(ota, a.allow_other_hash)
    report["source"] = filename
    a.out.write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"GPIO base references: {len(report['gpio_base_literal_ldr_refs'])}; "
          f"candidate register reads/writes: {len(report['gpio_peripheral_accesses'])}; "
          f"GPIO argument calls: {len(report['gpio_port_argument_calls'])}")
    print(f"Report: {a.out}")


if __name__ == "__main__":
    main()
