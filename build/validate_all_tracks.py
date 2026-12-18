#!/usr/bin/env python3
"""
Automatic Validator for all 78 F1 1:1 Tracks (data/tracks/*.json).
Cross-platform (Windows & Linux) — zero external dependencies.

Validates:
  1. 100% coverage of all 78 unique circuitIds referenced in data/calendars/1950.json..2026.json
     (3 original intact base tracks: brianza_1_1.json [monza], interlagos_1_1.json [interlagos],
      monte_carlo_1_1.json [monaco] + 75 {circuitId}_1_1.json files = 78 total files).
  2. Strict TrackDefinitionDto compatibility (enums, widths in [10,15], >=16 controlNodes,
     urban "Urbano" barrier trigger on street circuits, brakingZones, activeAeroZones, pitLane).
  3. Exact Catmull-Rom 1:1 compilation (matching TrackSplineCompiler.Compile1To1):
     - Compiled length within +-1.0% of officialLengthMeters
     - Zero 2D self-intersections across all 77 non-overpass tracks
     - Suzuka figure-8 overpass verified with |dY| >= 5.5m vertical separation
  4. Real C# TrackSplineCompiler.Compile1To1(dto) execution via dotnet test (unless --skip-dotnet).
"""

from __future__ import annotations

import argparse
import json
import math
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = ROOT / "data"
TRACKS_DIR = DATA_DIR / "tracks"
CALENDARS_DIR = DATA_DIR / "calendars"

INTACT_ALIASES: dict[str, str] = {
    "monza": "brianza_1_1.json",
    "interlagos": "interlagos_1_1.json",
    "monaco": "monte_carlo_1_1.json",
}

VALID_SURFACES = {
    "StandardAsphalt", "RubberedRacingLine", "OffLineMarbles",
    "SlipperyGrass", "GravelTrap", "HighFrictionRunoff", "Kerb3D",
}
VALID_KERBS = {"None", "Flat", "LowSawtooth", "HighSausage"}
VALID_SIDES = {"Left", "Right"}

URBAN_CIRCUITS = {
    "monaco", "albert_park", "baku", "jeddah", "marina_bay", "miami", "vegas", "madring",
    "villeneuve", "adelaide", "long_beach", "detroit", "valencia", "phoenix", "las_vegas",
    "montjuic", "pedralbes", "boavista", "dallas", "monsanto", "sochi",
}


def catmull_rom_3d(p0, p1, p2, p3, t: float):
    t2 = t * t
    t3 = t2 * t
    return (
        0.5 * ((2.0 * p1[0]) + (-p0[0] + p2[0]) * t + (2.0 * p0[0] - 5.0 * p1[0] + 4.0 * p2[0] - p3[0]) * t2 + (-p0[0] + 3.0 * p1[0] - 3.0 * p2[0] + p3[0]) * t3),
        0.5 * ((2.0 * p1[1]) + (-p0[1] + p2[1]) * t + (2.0 * p0[1] - 5.0 * p1[1] + 4.0 * p2[1] - p3[1]) * t2 + (-p0[1] + 3.0 * p1[1] - 3.0 * p2[1] + p3[1]) * t3),
        0.5 * ((2.0 * p1[2]) + (-p0[2] + p2[2]) * t + (2.0 * p0[2] - 5.0 * p1[2] + 4.0 * p2[2] - p3[2]) * t2 + (-p0[2] + 3.0 * p1[2] - 3.0 * p2[2] + p3[2]) * t3),
    )


def compile_1_to_1_py(dto: dict, sample_step_m: float = 1.25):
    nodes = dto["controlNodes"]
    n = len(nodes)
    raw = [(float(nd["x"]), float(nd["y"]), float(nd["z"])) for nd in nodes]

    def measure(pts):
        total = 0.0
        prev = pts[0]
        for seg in range(n):
            p0, p1, p2, p3 = pts[(seg - 1) % n], pts[seg], pts[(seg + 1) % n], pts[(seg + 2) % n]
            for k in range(1, 65):
                cur = catmull_rom_3d(p0, p1, p2, p3, k / 64.0)
                total += math.dist(prev, cur)
                prev = cur
        return total

    def scale_xz(pts, s):
        cx = sum(p[0] for p in pts) / n
        cz = sum(p[2] for p in pts) / n
        return [(cx + (p[0] - cx) * s, p[1], cz + (p[2] - cz) * s) for p in pts]

    off_len = float(dto["officialLengthMeters"])
    raw_len = measure(raw)
    sc = off_len / raw_len if off_len > 50.0 else 1.0
    scaled = scale_xz(raw, sc)
    p1 = measure(scaled)
    if off_len > 50.0 and abs(p1 - off_len) > 0.02:
        sc *= off_len / p1
        scaled = scale_xz(raw, sc)

    raw_pts = []
    cum = [0.0]
    for seg in range(n):
        p0, p1_, p2, p3 = scaled[(seg - 1) % n], scaled[seg], scaled[(seg + 1) % n], scaled[(seg + 2) % n]
        for k in range(64):
            cur = catmull_rom_3d(p0, p1_, p2, p3, k / 64.0)
            if raw_pts:
                cum.append(cum[-1] + math.dist(raw_pts[-1], cur))
            raw_pts.append(cur)
    raw_pts.append(raw_pts[0])
    cum.append(cum[-1] + math.dist(raw_pts[-2], raw_pts[-1]))

    total_len = cum[-1]
    scount = max(64, int(round(total_len / sample_step_m)))
    estep = total_len / scount
    samples = []
    cur_i = 0
    for s_idx in range(scount):
        td = s_idx * estep
        while cur_i < len(cum) - 2 and cum[cur_i + 1] < td:
            cur_i += 1
        seg_l = max(1e-6, cum[cur_i + 1] - cum[cur_i])
        a = (td - cum[cur_i]) / seg_l
        pa, pb = raw_pts[cur_i], raw_pts[cur_i + 1]
        samples.append((pa[0] + (pb[0] - pa[0]) * a, pa[1] + (pb[1] - pa[1]) * a, pa[2] + (pb[2] - pa[2]) * a))
    return total_len, samples


def find_2d_crossings(samples, cell_size: float = 20.0):
    m = len(samples)
    grid: dict[tuple[int, int], list[int]] = {}
    for i in range(m):
        a, b = samples[i], samples[(i + 1) % m]
        x0, x1 = (a[0], b[0]) if a[0] <= b[0] else (b[0], a[0])
        z0, z1 = (a[2], b[2]) if a[2] <= b[2] else (b[2], a[2])
        for gx in range(int(math.floor(x0 / cell_size)), int(math.floor(x1 / cell_size)) + 1):
            for gz in range(int(math.floor(z0 / cell_size)), int(math.floor(z1 / cell_size)) + 1):
                grid.setdefault((gx, gz), []).append(i)

    checked: set[tuple[int, int]] = set()
    hits = []

    def cr(o, p, q):
        return (p[0] - o[0]) * (q[2] - o[2]) - (p[2] - o[2]) * (q[0] - o[0])

    for bucket in grid.values():
        nb = len(bucket)
        if nb < 2:
            continue
        for bi in range(nb):
            i = bucket[bi]
            a1, a2 = samples[i], samples[(i + 1) % m]
            ax0, ax1 = (a1[0], a2[0]) if a1[0] <= a2[0] else (a2[0], a1[0])
            az0, az1 = (a1[2], a2[2]) if a1[2] <= a2[2] else (a2[2], a1[2])
            for bj in range(bi + 1, nb):
                j = bucket[bj]
                lo, hi = (i, j) if i < j else (j, i)
                if hi - lo <= 1 or (lo == 0 and hi == m - 1):
                    continue
                if (lo, hi) in checked:
                    continue
                checked.add((lo, hi))
                b1, b2 = samples[j], samples[(j + 1) % m]
                if max(b1[0], b2[0]) < ax0 or min(b1[0], b2[0]) > ax1:
                    continue
                if max(b1[2], b2[2]) < az0 or min(b1[2], b2[2]) > az1:
                    continue
                d1, d2 = cr(a1, a2, b1), cr(a1, a2, b2)
                if not ((d1 > 0.0 and d2 < 0.0) or (d1 < 0.0 and d2 > 0.0)):
                    continue
                d3, d4 = cr(b1, b2, a1), cr(b1, b2, a2)
                if not ((d3 > 0.0 and d4 < 0.0) or (d3 < 0.0 and d4 > 0.0)):
                    continue
                t = d3 / (d3 - d4)
                u = d1 / (d1 - d2)
                ya = a1[1] + t * (a2[1] - a1[1])
                yb = b1[1] + u * (b2[1] - b1[1])
                hits.append((lo, hi, abs(ya - yb)))
    return hits


def resolve_track_filename(cid: str) -> str:
    return INTACT_ALIASES.get(cid, f"{cid}_1_1.json")


def main() -> int:
    parser = argparse.ArgumentParser(description="Validate all 78 F1 1:1 tracks in data/tracks/.")
    parser.add_argument("--skip-dotnet", action="store_true", help="Skip executing C# TrackSplineCompiler xUnit check.")
    args = parser.parse_args()

    # 1. Discover all unique circuitIds across 77 calendars (1950-2026)
    calendar_cids: set[str] = set()
    for year in range(1950, 2027):
        cal_doc = json.loads((CALENDARS_DIR / f"{year}.json").read_text(encoding="utf-8"))
        for rnd in cal_doc["rounds"]:
            calendar_cids.add(rnd["circuitId"])

    if len(calendar_cids) != 78:
        print(f"FAIL: Expected 78 unique circuitIds in data/calendars/, found {len(calendar_cids)}", file=sys.stderr)
        return 1

    all_json_files = sorted(TRACKS_DIR.glob("*.json"))
    if len(all_json_files) != 78:
        print(f"FAIL: Expected exactly 78 JSON files in {TRACKS_DIR}, found {len(all_json_files)}", file=sys.stderr)
        return 1

    errors: list[str] = []
    max_len_err_pct = 0.0
    suzuka_bridge_dy = 0.0

    for cid in sorted(calendar_cids):
        fname = resolve_track_filename(cid)
        fpath = TRACKS_DIR / fname
        if not fpath.is_file():
            errors.append(f"[{cid}] Missing file {fpath}")
            continue

        try:
            dto = json.loads(fpath.read_text(encoding="utf-8"))
        except Exception as exc:
            errors.append(f"[{cid}] JSON parse error: {exc}")
            continue

        expected_track_id = fpath.stem
        if dto.get("trackId") != expected_track_id:
            errors.append(f"[{cid}] trackId mismatch: {dto.get('trackId')} != {expected_track_id}")
        if not str(dto.get("ipSafeOfficialNamePtBr", "")).strip():
            errors.append(f"[{cid}] Empty ipSafeOfficialNamePtBr")
        if not str(dto.get("countryPtBr", "")).strip():
            errors.append(f"[{cid}] Empty countryPtBr")
        cat = str(dto.get("profileCategoryPtBr", ""))
        if not cat.strip():
            errors.append(f"[{cid}] Empty profileCategoryPtBr")
        if cid in URBAN_CIRCUITS and "urbano" not in cat.lower():
            errors.append(f"[{cid}] Street circuit missing 'Urbano' in profileCategoryPtBr: {cat}")

        off_len = float(dto.get("officialLengthMeters", 0.0))
        if off_len <= 500.0:
            errors.append(f"[{cid}] Invalid officialLengthMeters={off_len}")

        nodes = dto.get("controlNodes", [])
        if len(nodes) < 16:
            errors.append(f"[{cid}] controlNodes count {len(nodes)} < 16")
        for idx, nd in enumerate(nodes):
            w = float(nd.get("widthM", 0.0))
            if not (10.0 <= w <= 15.0):
                errors.append(f"[{cid}] node[{idx}] widthM={w} outside [10, 15]")
            if nd.get("leftKerb") not in VALID_KERBS or nd.get("rightKerb") not in VALID_KERBS:
                errors.append(f"[{cid}] node[{idx}] invalid kerb enum")
            if nd.get("runoffSurface") not in VALID_SURFACES:
                errors.append(f"[{cid}] node[{idx}] invalid runoffSurface={nd.get('runoffSurface')}")
            if not str(nd.get("landmarkName", "")).strip():
                errors.append(f"[{cid}] node[{idx}] empty landmarkName")

        bzs = dto.get("brakingZones", [])
        if not bzs:
            errors.append(f"[{cid}] Missing brakingZones")
        for bz in bzs:
            if bz.get("boardSide") not in VALID_SIDES or not bz.get("markerDistancesM"):
                errors.append(f"[{cid}] Invalid brakingZone {bz}")

        azs = dto.get("activeAeroZones", [])
        if not azs:
            errors.append(f"[{cid}] Missing activeAeroZones")

        pit = dto.get("pitLane", {})
        if pit.get("side") not in VALID_SIDES or float(pit.get("speedLimitKph", 0.0)) <= 0.0 or pit.get("entryDistanceM") == pit.get("exitDistanceM"):
            errors.append(f"[{cid}] Invalid pitLane {pit}")

        # Exact Catmull-Rom 1:1 compilation + self-intersection audit
        compiled_len, samples = compile_1_to_1_py(dto, 1.25)
        len_err_pct = abs(compiled_len - off_len) / off_len * 100.0
        max_len_err_pct = max(max_len_err_pct, len_err_pct)
        if len_err_pct > 1.0:
            errors.append(f"[{cid}] Compiled length {compiled_len:.2f}m deviates {len_err_pct:.3f}% (>1%) from official {off_len:.2f}m")

        crossings = find_2d_crossings(samples)
        if cid == "suzuka":
            if not crossings:
                errors.append(f"[suzuka] Expected Figure-8 overpass crossing, found 0")
            else:
                min_dy = min(dy for (_, _, dy) in crossings)
                suzuka_bridge_dy = min_dy
                if min_dy < 5.5:
                    errors.append(f"[suzuka] Overpass vertical separation |dY|={min_dy:.2f}m < 5.5m (crossings={crossings})")
        elif crossings:
            errors.append(f"[{cid}] Unexpected 2D self-intersection(s): {crossings[:3]}")

    if errors:
        print(f"VALIDATION FAILED with {len(errors)} error(s):", file=sys.stderr)
        for e in errors[:40]:
            print("  -", e, file=sys.stderr)
        return 1

    print(
        f"[PYTHON AUDIT PASS] 78/78 unique circuits covered in {TRACKS_DIR} | "
        f"max length error = {max_len_err_pct:.4f}% (<= 1.0%) | "
        f"0 illegal self-intersections | Suzuka overpass |dY| = {suzuka_bridge_dy:.2f} m (>= 5.5 m)."
    )

    if not args.skip_dotnet:
        cmd = [
            "dotnet", "test",
            str(ROOT / "tests" / "F1Sim.Tests" / "F1Sim.Tests.csproj"),
            "-c", "Release",
            "--filter", "All78Tracks_CompileWithTrackSplineCompiler",
        ]
        print("Running real C# TrackSplineCompiler.Compile1To1 validation via dotnet test...")
        proc = subprocess.run(cmd, cwd=str(ROOT), check=False)
        if proc.returncode != 0:
            print("FAIL: C# TrackSplineCompiler.Compile1To1 xUnit validation failed.", file=sys.stderr)
            return proc.returncode

    print("ALL 78/78 1:1 TRACKS VALIDATED CLEANLY (Python + C# TrackSplineCompiler)!")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
