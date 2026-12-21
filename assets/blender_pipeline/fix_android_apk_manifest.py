#!/usr/bin/env python3
"""Fixes the Godot 4.3 non-Gradle AndroidManifest.xml duplicate provider authority bug:
replaces the second `com.f1sim.historical1950to2026.fileprovider` (used by
androidx.startup.InitializationProvider) with `com.f1sim.historical1950to2026.androidx-startup`,
repacks preserving ZIP_STORED for .so/resources.arsc, runs zipalign and apksigner."""

from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile


def patch_axml_duplicate_authority(
    data: bytes,
    pkg_name: str = "com.f1sim.historical1950to2026",
) -> bytes:
    if len(data) < 28:
        raise ValueError("AndroidManifest.xml too short")
    root_type, root_hdr, root_size = struct.unpack_from("<HHI", data, 0)
    if root_type != 0x0003:
        raise ValueError(f"Unexpected root chunk type 0x{root_type:x}")

    sp_off = root_hdr
    sp_type, sp_hdr, sp_size = struct.unpack_from("<HHI", data, sp_off)
    if sp_type != 0x0001:
        raise ValueError(f"Unexpected string pool type 0x{sp_type:x}")

    str_count, style_count, flags, str_start, style_start = struct.unpack_from("<IIIII", data, sp_off + 8)
    if style_count != 0 or style_start != 0:
        raise ValueError("Styled string pools are not expected in Godot AndroidManifest.xml")
    if flags & (1 << 8):
        raise ValueError("Expected UTF-16LE string pool")

    offsets = [struct.unpack_from("<I", data, sp_off + sp_hdr + i * 4)[0] for i in range(str_count)]
    str_base = sp_off + str_start
    strings: list[str] = []
    for off in offsets:
        p = str_base + off
        u16_len = struct.unpack_from("<H", data, p)[0]
        p += 2
        if u16_len & 0x8000:
            u16_len = ((u16_len & 0x7FFF) << 16) | struct.unpack_from("<H", data, p)[0]
            p += 2
        strings.append(data[p : p + u16_len * 2].decode("utf-16le"))

    dup_str = f"{pkg_name}.fileprovider"
    target_str = f"{pkg_name}.androidx-startup"
    dup_indices = [i for i, s in enumerate(strings) if s == dup_str]
    if len(dup_indices) == 2:
        print(f"Found duplicate authority '{dup_str}' at indices {dup_indices}; patching [{dup_indices[0]}] -> '{target_str}'")
        strings[dup_indices[0]] = target_str
    elif len(dup_indices) == 1 and target_str in strings:
        print("AndroidManifest.xml already has distinct fileprovider and androidx-startup authorities.")
        return data
    else:
        raise RuntimeError(f"Unexpected authority occurrences for '{dup_str}': {dup_indices}")

    # Rebuild UTF-16LE string pool
    new_offsets = []
    str_blob = bytearray()
    for s in strings:
        new_offsets.append(len(str_blob))
        raw = s.encode("utf-16le")
        u16_len = len(raw) // 2
        if u16_len >= 0x8000:
            str_blob += struct.pack("<HH", 0x8000 | (u16_len >> 16), u16_len & 0xFFFF)
        else:
            str_blob += struct.pack("<H", u16_len)
        str_blob += raw
        str_blob += b"\x00\x00"

    while len(str_blob) % 4 != 0:
        str_blob += b"\x00"

    new_str_start = sp_hdr + str_count * 4
    new_sp_size = new_str_start + len(str_blob)
    new_sp = bytearray()
    new_sp += struct.pack("<HHI", sp_type, sp_hdr, new_sp_size)
    new_sp += struct.pack("<IIIII", str_count, 0, flags, new_str_start, 0)
    for off in new_offsets:
        new_sp += struct.pack("<I", off)
    new_sp += str_blob

    rest = data[sp_off + sp_size :]
    new_total_size = root_hdr + len(new_sp) + len(rest)
    out = bytearray()
    out += struct.pack("<HHI", root_type, root_hdr, new_total_size)
    out += new_sp
    out += rest
    return bytes(out)


def find_sdk_tool(sdk_root: Path, filename: str) -> Path:
    bt = sdk_root / "build-tools"
    matches = sorted(bt.rglob(filename), reverse=True)
    if not matches:
        raise FileNotFoundError(f"{filename} not found under {bt}")
    return matches[0]


def main() -> int:
    if len(sys.argv) < 4:
        print("Usage: fix_android_apk_manifest.py <in.apk> <out.apk> <keystore_path> [sdk_root]")
        return 2

    in_apk = Path(sys.argv[1]).resolve()
    out_apk = Path(sys.argv[2]).resolve()
    keystore = Path(sys.argv[3]).resolve()
    sdk_root = Path(sys.argv[4]).resolve() if len(sys.argv) > 4 else Path.home() / "AppData/Local/Android/Sdk"

    zipalign = find_sdk_tool(sdk_root, "zipalign.exe")
    apksigner = find_sdk_tool(sdk_root, "apksigner.bat")
    aapt2 = find_sdk_tool(sdk_root, "aapt2.exe")

    with tempfile.TemporaryDirectory() as td:
        td_path = Path(td)
        repacked = td_path / "repacked_unsigned.apk"
        aligned = td_path / "aligned_unsigned.apk"

        with zipfile.ZipFile(in_apk, "r") as zin, zipfile.ZipFile(repacked, "w") as zout:
            for info in zin.infolist():
                name = info.filename
                if name.startswith("META-INF/") and (
                    name.endswith(".SF") or name.endswith(".RSA") or name.endswith(".DSA")
                    or name.endswith(".EC") or name == "META-INF/MANIFEST.MF"
                ):
                    continue
                payload = zin.read(name)
                if name == "AndroidManifest.xml":
                    payload = patch_axml_duplicate_authority(payload)
                zi = zipfile.ZipInfo(name, date_time=info.date_time)
                zi.compress_type = info.compress_type
                zi.external_attr = info.external_attr
                if name == "resources.arsc" or name.endswith(".so"):
                    zi.compress_type = zipfile.ZIP_STORED
                zout.writestr(zi, payload)

        subprocess.run([str(zipalign), "-p", "-f", "4", str(repacked), str(aligned)], check=True)
        out_apk.parent.mkdir(parents=True, exist_ok=True)
        subprocess.run(
            [
                str(apksigner), "sign",
                "--ks", str(keystore),
                "--ks-key-alias", "androiddebugkey",
                "--ks-pass", "pass:android",
                "--key-pass", "pass:android",
                "--out", str(out_apk),
                str(aligned),
            ],
            check=True,
        )

    # Verify manifest and signature
    verify_sig = subprocess.run([str(apksigner), "verify", "--verbose", str(out_apk)], capture_output=True, text=True, check=True)
    print(verify_sig.stdout.strip())
    xml_out = subprocess.run([str(aapt2), "dump", "xmltree", str(out_apk), "--file", "AndroidManifest.xml"], capture_output=True, text=True, check=True).stdout
    for line in xml_out.splitlines():
        if any(k in line for k in ("authorities", "glEsVersion", "vulkan", "FileProvider", "InitializationProvider")):
            print("  MANIFEST:", line.strip())
    if "com.f1sim.historical1950to2026.androidx-startup" not in xml_out:
        raise RuntimeError("Patched androidx-startup authority not found in verified manifest!")
    if xml_out.count("com.f1sim.historical1950to2026.fileprovider") != 2:
        # aapt2 prints each attribute value twice on the same line: ="..." (Raw: "...")
        raise RuntimeError(f"Expected exactly 1 fileprovider attribute (2 occurrences in aapt2 line), got {xml_out.count('com.f1sim.historical1950to2026.fileprovider')}")
    print(f"SUCCESS: {out_apk} ({out_apk.stat().st_size:,} bytes)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
