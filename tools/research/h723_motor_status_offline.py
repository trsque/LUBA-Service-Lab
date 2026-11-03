#!/usr/bin/env python3
"""Research-only OFFLINE H723 motor-status packet decoder.
The routing values are not confirmed physical CAN arbitration IDs.
Hall/encoder semantics and physical motor assignment are unverified.
"""
import argparse
import json
import struct

SLOTS = {
    (0x03042482, 4): ("left", [2, 6, 10], "0x08051F5E"),
    (0x030415C0, 3): ("right", [4, 8, 12], "0x08051F88"),
}

def decode(route_id: int, payload: bytes) -> dict:
    if not payload:
        raise ValueError("Empty packet")
    result = {"route_id":f"0x{route_id:08X}", "selector":payload[0],
              "raw_hex":payload.hex().upper(), "confirmed_physical_can_id":False,
              "confirmed_hall_encoder_feedback":False}
    match=SLOTS.get((route_id,payload[0]))
    if match is None:
        return {**result,"classification":"UNMAPPED"}
    if len(payload)<8:
        return {**result,"classification":"TRUNCATED", "minimum_length":8}
    side,offsets,handler=match
    # BE word interpretation based on surviving REV/LSR, not all intact.
    words=struct.unpack(">HHH",payload[2:8])
    return {**result,"classification":"RESEARCH_ONLY","side":side,
            "h723_handler":handler,"status_byte_raw":payload[1],
            "internal_ram_word_offsets":offsets,
            "word_u16_be_candidates":list(words),
            "word_hex":[f"0x{x:04X}" for x in words],
            "semantics":"UNKNOWN: not verified encoder/Hall or physical motor states",
            "extra_payload_hex":payload[8:].hex().upper()}

if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("route_id",type=lambda s:int(s,0))
    p.add_argument("hex_payload")
    a=p.parse_args()
    print(json.dumps(decode(a.route_id,bytes.fromhex(a.hex_payload)),
                     indent=2,ensure_ascii=False))
