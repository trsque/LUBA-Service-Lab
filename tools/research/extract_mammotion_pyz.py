"""Extract selected bytecode modules from a local PyInstaller Mammotion Kit EXE.

Read-only input; output is Python marshal data for static inspection. Never
imports or executes the extracted application modules.
"""
import argparse
import marshal
from pathlib import Path
import struct
import zlib


COOKIE_MAGIC = b"MEI\x0c\x0b\x0a\x0b\x0e"


def pyz_location(source):
    source.seek(0, 2)
    size = source.tell()
    source.seek(max(0, size - 4096))
    tail = source.read()
    at = tail.rfind(COOKIE_MAGIC)
    if at < 0:
        raise ValueError("PyInstaller cookie missing")
    cookie = size - len(tail) + at
    package_size, toc_offset, toc_length, _ = struct.unpack(">4I", tail[at + 8:at + 24])
    package_start = cookie + 88 - package_size
    source.seek(package_start + toc_offset)
    toc = source.read(toc_length)
    cursor = 0
    while cursor < len(toc):
        length, offset, _, _ = struct.unpack(">4I", toc[cursor:cursor + 16])
        # CArchive entry has a one-byte compression flag and one-byte typecode
        # after the four integers; the name starts at byte 18.
        name = toc[cursor + 18:cursor + length].split(b"\0", 1)[0]
        if name == b"PYZ.pyz":
            return package_start + offset
        cursor += length
    raise ValueError("PYZ.pyz not found in CArchive")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("exe", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("modules", nargs="+")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    with args.exe.open("rb") as source:
        pyz = pyz_location(source)
        source.seek(pyz)
        if source.read(4) != b"PYZ\0":
            raise ValueError("invalid PYZ header")
        source.seek(pyz + 8)
        toc_offset = struct.unpack(">I", source.read(4))[0]
        source.seek(pyz + toc_offset)
        entries = dict(marshal.load(source))
        for name in args.modules:
            _, offset, compressed_size = entries[name]
            source.seek(pyz + offset)
            bytecode = zlib.decompress(source.read(compressed_size))
            target = args.output / (name.replace(".", "_") + ".marshal")
            target.write_bytes(bytecode)
            print(name, len(bytecode), target)


if __name__ == "__main__":
    main()
