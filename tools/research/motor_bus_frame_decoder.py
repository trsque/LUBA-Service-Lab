#!/usr/bin/env python3
"""Read-only/offline decoder for internal LUBA H723 motor-board frame payloads.

This does not connect to a robot. IDs are H723 software routing values, NOT yet
confirmed physical FDCAN arbitration IDs. Firmware: H723 5.1.2.1612.
Four format mappings are extracted from firmware switch statements, with some
neighboring damaged instructions. Do not infer encoder/Hall presence from them.
"""
from __future__ import annotations
import argparse
import json
import struct

CHANNELS = {
    (0x03042482, 5): ("left", "temp_raw", (
        "left_front_wheel_temp", "left_rear_wheel_temp",
        "left_mos_1_temp", "left_mos_2_temp", "left_mos_3_temp")),
    (0x03042482, 6): ("left", "phase_current_raw", (
        "left_front_wheel_current", "left_rear_wheel_current", "left_knife_current")),
    (0x030415C0, 4): ("right", "temp_raw", (
        "right_front_wheel_temp", "right_rear_wheel_temp",
        "right_mos_1_temp", "right_mos_2_temp", "right_mos_3_temp")),
    (0x030415C0, 5): ("right", "phase_current_raw", (
        "right_front_wheel_current", "right_rear_wheel_current", "right_knife_current"))
}

def decode(source_id: int, payload: bytes) -> dict:
    if not payload:
        raise ValueError("empty payload")
    selector = payload[0]
    result = {
        "source_id": f"0x{source_id:08X}", "selector": selector,
        "hex": payload.hex().upper(), "physical_can_id_confirmed": False,
        "encoder_hall_validity_confirmed": False
    }
    match = CHANNELS.get((source_id, selector))
    if match is None:
        return dict(result, status="unmapped")
    side, kind, fields = match
    size = 6 if kind == "temp_raw" else 7
    if len(payload) < size:
        return dict(result, status="truncated", required_bytes=size)
    raw = payload[1:size]
    if kind == "temp_raw":
        values = dict(zip(fields, raw))
        units = "byte values from firmware temperature fields; sensor calibration unverified"
    else:
        values = dict(zip(fields, (x / 10 for x in struct.unpack(">hhh", raw))))
        units = "PhaseCurrent RAW transport units; NOT verified physical amperes"
    return dict(result, status="decoded_static_format", side=side,
                category=kind, values=values, unit_note=units,
                extra_hex=payload[size:].hex().upper())

if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("source_id", type=lambda v: int(v, 0))
    ap.add_argument("payload_hex", help="Payload hex including its first selector byte")
    args = ap.parse_args()
    print(json.dumps(decode(args.source_id, bytes.fromhex(args.payload_hex)), indent=2))
