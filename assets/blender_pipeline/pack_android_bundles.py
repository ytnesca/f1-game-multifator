#!/usr/bin/env python3
"""Packs mobile .glb vehicles and catalog JSONs into indexed F1PK packs under
src/F1Sim.GodotClient/bundles/ so Android keeps F1Sim.GodotClient.dll < 1 MB."""

from pathlib import Path
import struct
import sys

REPO = Path(__file__).resolve().parents[2]
OUT_DIR = REPO / "src" / "F1Sim.GodotClient" / "bundles"


def write_f1pak(out_path: Path, entries: list[tuple[str, bytes]]) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    header_size = 8
    encoded = []
    for name, data in entries:
        nb = name.replace("\\", "/").encode("utf-8")
        encoded.append((nb, data))
        header_size += 2 + len(nb) + 12

    cursor = header_size
    toc = bytearray()
    toc += b"F1PK"
    toc += struct.pack("<I", len(encoded))
    for nb, data in encoded:
        toc += struct.pack("<H", len(nb))
        toc += nb
        toc += struct.pack("<QI", cursor, len(data))
        cursor += len(data)

    with open(out_path, "wb") as f:
        f.write(toc)
        for _, data in encoded:
            f.write(data)
    print(f"WROTE {out_path.relative_to(REPO)}: {len(encoded)} entries, {out_path.stat().st_size:,} bytes")


def main() -> int:
    models_root = REPO / "assets" / "models_3d"
    mobile_glbs = sorted(models_root.rglob("*_mobile.glb"))
    if len(mobile_glbs) < 30:
        raise RuntimeError(f"Expected >= 30 *_mobile.glb files, found {len(mobile_glbs)}")
    veh_entries = [
        (p.relative_to(REPO).as_posix(), p.read_bytes())
        for p in mobile_glbs
    ]
    write_f1pak(OUT_DIR / "vehicles_mobile.f1pak", veh_entries)

    data_root = REPO / "data"
    json_files = sorted(data_root.rglob("*.json"))
    if len(json_files) < 200:
        raise RuntimeError(f"Expected >= 200 catalog json files, found {len(json_files)}")
    cat_entries = [
        (p.relative_to(data_root).as_posix(), p.read_bytes())
        for p in json_files
    ]
    write_f1pak(OUT_DIR / "catalog.f1pak", cat_entries)
    return 0


if __name__ == "__main__":
    sys.exit(main())
