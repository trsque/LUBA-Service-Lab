"""Join single-frame GIF files into a looping preview without external packages."""

from pathlib import Path
import struct
import sys


def image_and_palette(path: Path):
    data = path.read_bytes()
    if data[:6] not in (b"GIF87a", b"GIF89a"):
        raise ValueError(f"Not a GIF: {path}")
    logical = data[6:13]
    packed = logical[4]
    if not packed & 0x80:
        raise ValueError(f"Global palette required: {path}")
    palette_size = 3 * (1 << ((packed & 7) + 1))
    palette = data[13:13+palette_size]
    offset = 13 + palette_size
    while offset < len(data):
        marker = data[offset]
        if marker == 0x21:
            offset += 2  # extension marker and label
            while True:
                block_size = data[offset]
                offset += 1 + block_size
                if block_size == 0:
                    break
        elif marker == 0x2C:
            start = offset
            descriptor = bytearray(data[offset:offset+10])
            offset += 10
            if descriptor[9] & 0x80:
                own_size = 3 * (1 << ((descriptor[9] & 7) + 1))
                palette = data[offset:offset+own_size]
                offset += own_size
            else:
                descriptor[9] = (descriptor[9] & 0x78) | 0x80 | (packed & 7)
            payload_start = offset
            offset += 1  # LZW minimum code size
            while True:
                block_size = data[offset]
                offset += 1 + block_size
                if block_size == 0:
                    break
            return logical, bytes(descriptor) + palette + data[payload_start:offset]
        elif marker == 0x3B:
            break
        else:
            raise ValueError(f"Unexpected GIF marker {marker:#x} in {path}")
    raise ValueError(f"No image in {path}")


def assemble(destination: Path, frames: list[Path], delay_cs: int = 45):
    if not frames or delay_cs < 1:
        raise ValueError("Frames and a positive delay are required")
    first_logical, _ = image_and_palette(frames[0])
    size = first_logical[:4]
    result = bytearray(b"GIF89a" + size + b"\x70\x00\x00")
    result += b"\x21\xff\x0bNETSCAPE2.0\x03\x01\x00\x00\x00"
    for frame in frames:
        logical, image = image_and_palette(frame)
        if logical[:4] != size:
            raise ValueError(f"Frame size differs: {frame}")
        result += b"\x21\xf9\x04\x08" + struct.pack("<H", delay_cs) + b"\x00\x00"
        result += image
    result += b"\x3b"
    destination.write_bytes(result)
    print(f"{destination}: {len(frames)} frames, {len(result)} bytes")


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Usage: assemble_gif.py OUTPUT.gif FRAME1.gif ...")
    assemble(Path(sys.argv[1]), [Path(name) for name in sys.argv[2:]])
