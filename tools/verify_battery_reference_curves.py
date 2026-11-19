#!/usr/bin/env python3
"""Verify extracted MamoSuite sample points and their relationship to full files."""

import argparse
import hashlib
import json
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "src/LubaLinkInspector/Assets/MamoSuiteBatteryCurves.json"


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--apk", type=Path, help="Optional original MamoSuite 2.13.1.0 APK")
    args = parser.parse_args()
    source = json.loads(DATA.read_text(encoding="utf-8"))
    curves = source["curves"]
    assert len(curves) == 13 and len({c["name"] for c in curves}) == 13
    for curve in curves:
        points = curve["points"]
        assert len(points) == 100 and points[0][0] == 0
        assert all(0 <= y <= 100 for _, y in points)
        assert all(b[0] > a[0] and b[1] <= a[1]
                   for a, b in zip(points, points[1:]))
    if args.apk:
        assert hashlib.sha256(args.apk.read_bytes()).hexdigest() == source["sourceApkSha256"]
        with zipfile.ZipFile(args.apk) as archive:
            for curve in curves:
                original = archive.read(curve["source"])
                assert hashlib.sha256(original).hexdigest() == curve["sha256"]
                assert json.loads(original) == curve["points"]
                full_path = curve["source"].replace("/sample/", "/")
                if full_path in archive.namelist():
                    full = {tuple(point) for point in json.loads(archive.read(full_path))}
                    assert all(tuple(point) in full for point in curve["points"])
    print(f"PASS: {len(curves)} battery curves, 100 points each; source verified={bool(args.apk)}")


if __name__ == "__main__":
    main()
