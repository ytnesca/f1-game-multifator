#!/usr/bin/env python3
"""
FASE 1 — Official Historical Database Generator (1950–2026)
Generates:
  - data/seasons/1950.json .. data/seasons/2026.json (77 files)
  - data/calendars/1950.json .. data/calendars/2026.json (77 files)
  - data/climates.json (all historical F1 circuits 1950-2026 with monthly & geographic climate physics)
Source: Jolpica-F1 API (https://api.jolpi.ca/ergast/f1/) with local cache support.
"""

from __future__ import annotations
import json
import os
import sys
import time
import urllib.error
import urllib.request

ROOT_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SEASONS_OUT_DIR = os.path.join(ROOT_DIR, "data", "seasons")
CALENDARS_OUT_DIR = os.path.join(ROOT_DIR, "data", "calendars")
CLIMATES_OUT_PATH = os.path.join(ROOT_DIR, "data", "climates.json")
LOCAL_JOLPICA_CACHE_DIR = "/home/antigravity/ytnesca/IPC-ia-programadora-geral-/data/seasons"
API_BASE = "https://api.jolpi.ca/ergast/f1"

# Explicit meteorological and topographic calibration for key F1 circuits
CIRCUIT_CLIMATE_PROFILES: dict[str, dict] = {
    "losail": {
        "zone": "hyper_arid_desert", "altitude_m": 13, "ambient_c": 27.5, "track_dry_c": 33.0,
        "humidity": 0.44, "peak_rain_mm_h": 0.0, "drainage_per_s": 0.012, "ponding_factor": 1.2,
        "base_rain_prob": 0.000, "drizzle_share": 0.0, "rain_disabled": True,
    },
    "yas_marina": {
        "zone": "hyper_arid_desert", "altitude_m": 4, "ambient_c": 28.0, "track_dry_c": 34.5,
        "humidity": 0.48, "peak_rain_mm_h": 0.0, "drainage_per_s": 0.012, "ponding_factor": 1.2,
        "base_rain_prob": 0.000, "drizzle_share": 0.0, "rain_disabled": True,
    },
    "bahrain": {
        "zone": "arid_desert", "altitude_m": 17, "ambient_c": 29.0, "track_dry_c": 36.0,
        "humidity": 0.42, "peak_rain_mm_h": 4.0, "drainage_per_s": 0.011, "ponding_factor": 1.5,
        "base_rain_prob": 0.008, "drizzle_share": 0.90, "rain_disabled": False,
    },
    "jeddah": {
        "zone": "arid_coastal", "altitude_m": 6, "ambient_c": 28.5, "track_dry_c": 34.0,
        "humidity": 0.55, "peak_rain_mm_h": 5.0, "drainage_per_s": 0.010, "ponding_factor": 1.6,
        "base_rain_prob": 0.010, "drizzle_share": 0.85, "rain_disabled": False,
    },
    "interlagos": {
        "zone": "humid_subtropical_highland", "altitude_m": 765, "ambient_c": 23.5, "track_dry_c": 39.0,
        "humidity": 0.78, "peak_rain_mm_h": 78.0, "drainage_per_s": 0.0085, "ponding_factor": 4.6,
        "base_rain_prob": 0.460, "drizzle_share": 0.58, "rain_disabled": False,
    },
    "spa": {
        "zone": "ardennes_temperate_forest", "altitude_m": 415, "ambient_c": 18.5, "track_dry_c": 28.0,
        "humidity": 0.80, "peak_rain_mm_h": 70.0, "drainage_per_s": 0.0080, "ponding_factor": 4.5,
        "base_rain_prob": 0.480, "drizzle_share": 0.55, "rain_disabled": False,
    },
    "silverstone": {
        "zone": "maritime_temperate", "altitude_m": 153, "ambient_c": 19.5, "track_dry_c": 30.0,
        "humidity": 0.74, "peak_rain_mm_h": 55.0, "drainage_per_s": 0.0090, "ponding_factor": 3.8,
        "base_rain_prob": 0.420, "drizzle_share": 0.65, "rain_disabled": False,
    },
    "suzuka": {
        "zone": "pacific_typhoon_humid", "altitude_m": 52, "ambient_c": 22.0, "track_dry_c": 32.0,
        "humidity": 0.76, "peak_rain_mm_h": 85.0, "drainage_per_s": 0.0082, "ponding_factor": 4.8,
        "base_rain_prob": 0.390, "drizzle_share": 0.48, "rain_disabled": False,
    },
    "sepang": {
        "zone": "equatorial_monsoon", "altitude_m": 18, "ambient_c": 32.5, "track_dry_c": 48.0,
        "humidity": 0.84, "peak_rain_mm_h": 95.0, "drainage_per_s": 0.0095, "ponding_factor": 5.0,
        "base_rain_prob": 0.540, "drizzle_share": 0.35, "rain_disabled": False,
    },
    "monza": {
        "zone": "continental_lombardy", "altitude_m": 162, "ambient_c": 25.0, "track_dry_c": 38.0,
        "humidity": 0.59, "peak_rain_mm_h": 65.0, "drainage_per_s": 0.0090, "ponding_factor": 4.2,
        "base_rain_prob": 0.180, "drizzle_share": 0.55, "rain_disabled": False,
    },
    "monaco": {
        "zone": "mediterranean_coastal", "altitude_m": 12, "ambient_c": 23.0, "track_dry_c": 36.0,
        "humidity": 0.70, "peak_rain_mm_h": 50.0, "drainage_per_s": 0.0060, "ponding_factor": 3.7,
        "base_rain_prob": 0.220, "drizzle_share": 0.60, "rain_disabled": False,
    },
    "madring": {
        "zone": "continental_mediterranean_plateau", "altitude_m": 655, "ambient_c": 24.5, "track_dry_c": 39.0,
        "humidity": 0.45, "peak_rain_mm_h": 35.0, "drainage_per_s": 0.0100, "ponding_factor": 2.6,
        "base_rain_prob": 0.120, "drizzle_share": 0.65, "rain_disabled": False,
    },
}


def fetch_json(url: str) -> dict:
    for attempt in range(6):
        try:
            time.sleep(0.30)
            req = urllib.request.Request(url, headers={"User-Agent": "F1Sim1950To2026-Fase1Pipeline/1.0"})
            with urllib.request.urlopen(req, timeout=20) as resp:
                return json.loads(resp.read().decode("utf-8"))
        except urllib.error.HTTPError as he:
            if he.code == 429 and attempt < 5:
                time.sleep(float(he.headers.get("Retry-After", 3 + attempt * 2)))
                continue
            if attempt == 5:
                raise
            time.sleep(1.2 * (attempt + 1))
        except Exception:
            if attempt == 5:
                raise
            time.sleep(1.0 * (attempt + 1))
    return {}


def fetch_all_circuits_metadata() -> dict[str, dict]:
    circuits: dict[str, dict] = {}
    offset = 0
    try:
        while True:
            page = fetch_json(f"{API_BASE}/circuits.json?limit=100&offset={offset}")
            mr = page.get("MRData", {})
            total = int(mr.get("total", "0") or 0)
            items = mr.get("CircuitTable", {}).get("Circuits", [])
            if not items:
                break
            for c in items:
                cid = c.get("circuitId", "").strip()
                loc = c.get("Location", {})
                circuits[cid] = {
                    "circuitName": c.get("circuitName", cid),
                    "locality": loc.get("locality", ""),
                    "country": loc.get("country", ""),
                    "lat": float(loc.get("lat", "0") or 0.0),
                    "long": float(loc.get("long", "0") or 0.0),
                }
            offset += len(items)
            if offset >= total:
                break
    except Exception as exc:
        print(f"Warning: Jolpica circuits endpoint fallback ({exc})", file=sys.stderr)
    return circuits


def build_monthly_probabilities(base_prob: float, lat: float, disabled: bool) -> dict[str, float]:
    if disabled or base_prob <= 0.001:
        return {str(m): 0.0 for m in range(1, 13)}
    out: dict[str, float] = {}
    southern = lat < -5.0
    for m in range(1, 13):
        if southern:
            # Southern hemisphere (e.g. Interlagos Nov/Feb/Mar wetter than Jul)
            seasonal = 1.15 if m in (10, 11, 12, 1, 2, 3) else 0.72
        elif abs(lat) < 12.0:
            # Equatorial monsoon
            seasonal = 1.12 if m in (3, 4, 9, 10, 11) else 0.88
        else:
            # Northern hemisphere
            seasonal = 1.12 if m in (4, 5, 9, 10, 11) else 0.88
        out[str(m)] = round(min(0.85, max(0.0, base_prob * seasonal)), 4)
    return out


def infer_climate_entry(cid: str, meta: dict) -> dict:
    lat = float(meta.get("lat", 45.0))
    lon = float(meta.get("long", 9.0))
    country = str(meta.get("country", "")).lower()
    preset = CIRCUIT_CLIMATE_PROFILES.get(cid)

    if preset is None:
        if country in ("qatar", "uae", "united arab emirates"):
            preset = CIRCUIT_CLIMATE_PROFILES["losail"]
        elif country in ("saudi arabia", "bahrain"):
            preset = CIRCUIT_CLIMATE_PROFILES["bahrain"]
        elif country in ("brazil",):
            preset = {
                "zone": "tropical_brazil", "altitude_m": 25 if "jacarepagua" in cid else 765,
                "ambient_c": 27.0, "track_dry_c": 41.0, "humidity": 0.76,
                "peak_rain_mm_h": 72.0, "drainage_per_s": 0.0085, "ponding_factor": 4.4,
                "base_rain_prob": 0.400, "drizzle_share": 0.55, "rain_disabled": False,
            }
        elif country in ("uk", "united kingdom", "belgium", "netherlands", "germany"):
            preset = {
                "zone": "northern_europe_maritime", "altitude_m": 180,
                "ambient_c": 19.5, "track_dry_c": 29.5, "humidity": 0.74,
                "peak_rain_mm_h": 58.0, "drainage_per_s": 0.0085, "ponding_factor": 4.0,
                "base_rain_prob": 0.370, "drizzle_share": 0.62, "rain_disabled": False,
            }
        elif country in ("japan", "malaysia", "singapore", "china", "korea"):
            preset = {
                "zone": "east_asia_monsoon", "altitude_m": 35,
                "ambient_c": 26.0, "track_dry_c": 37.0, "humidity": 0.78,
                "peak_rain_mm_h": 76.0, "drainage_per_s": 0.0088, "ponding_factor": 4.5,
                "base_rain_prob": 0.350, "drizzle_share": 0.50, "rain_disabled": False,
            }
        else:
            preset = {
                "zone": "temperate_continental", "altitude_m": 140 if "rodriguez" not in cid else 2240,
                "ambient_c": 23.5, "track_dry_c": 36.0, "humidity": 0.60,
                "peak_rain_mm_h": 48.0, "drainage_per_s": 0.0090, "ponding_factor": 3.6,
                "base_rain_prob": 0.210, "drizzle_share": 0.60, "rain_disabled": False,
            }

    base_prob = float(preset["base_rain_prob"])
    disabled = bool(preset["rain_disabled"])
    drizzle_share = float(preset["drizzle_share"])
    monthly = build_monthly_probabilities(base_prob, lat, disabled)

    return {
        "circuit_id": cid,
        "circuit_name": meta.get("circuitName", cid),
        "locality": meta.get("locality", ""),
        "country": meta.get("country", ""),
        "climate_zone": preset["zone"],
        "calibration": "historical_geographic_meteorology_v1",
        "latitude_deg": round(lat, 5),
        "longitude_deg": round(lon, 5),
        "altitude_m": preset["altitude_m"],
        "ambient_c": preset["ambient_c"],
        "track_dry_c": preset["track_dry_c"],
        "humidity": preset["humidity"],
        "peak_rain_mm_h": preset["peak_rain_mm_h"],
        "drainage_per_s": preset["drainage_per_s"],
        "ponding_factor": preset["ponding_factor"],
        "rain_disabled": disabled,
        "default_rain_probability_01": round(base_prob, 4),
        "drizzle_share_when_wet_01": round(drizzle_share, 4),
        "heavy_rain_share_when_wet_01": round(0.0 if disabled else (1.0 - drizzle_share), 4),
        "monthly_rain_probability_01": monthly,
    }


def enrich_annual_spec(year: int, base_spec: dict) -> dict:
    """Guarantees unmistakable year-by-year physics differentiation (e.g. 2004 != 2005 != 2008, 2022 != 2025 != 2026)."""
    spec = dict(base_spec)
    if year == 2004:
        spec["regulationHighlightPtBr"] = "Auge V10 3.0L (~19.000 RPM), pneus sulcados com troca permitida e aerodinâmica irrestrita."
        spec["annualAeroClMultiplier"] = 1.075
        spec["annualAeroCdMultiplier"] = 0.980
        spec["tireChangeAllowedInRace"] = True
    elif year == 2005:
        spec["regulationHighlightPtBr"] = "Asa dianteira elevada em 50mm, difusor reduzido e regra de pneu único para toda a corrida."
        spec["annualAeroClMultiplier"] = 0.935
        spec["annualAeroCdMultiplier"] = 0.995
        spec["tireChangeAllowedInRace"] = False
    elif year == 2008:
        spec["regulationHighlightPtBr"] = "Motor V8 2.4L limitado a 19.000 RPM, ECU padrão sem Controle de Tração e apêndices aerodinâmicos extremos."
        spec["annualAeroClMultiplier"] = 1.035
        spec["annualAeroCdMultiplier"] = 1.015
        spec["tireChangeAllowedInRace"] = True
    elif year == 2022:
        spec["regulationHighlightPtBr"] = "Estreia do efeito solo moderno com rodas 18\" e alta sensibilidade a porpoising em retas."
        spec["annualPorpoisingSensitivity"] = 0.960
        spec["annualAeroClMultiplier"] = 0.960
    elif year == 2025:
        spec["regulationHighlightPtBr"] = "Maturidade final da geração Venturi 18\" pós-TD039 com assoalho estabilizado e porpoising mitigado."
        spec["annualPorpoisingSensitivity"] = 0.240
        spec["annualAeroClMultiplier"] = 1.065
    elif year == 2026:
        spec["regulationHighlightPtBr"] = "Novo regulamento 2026: 768 kg, chassi estreito 1,90m, Aerodinâmica Ativa Modo X/Z sem DRS e híbrido 50/50 (350 kW MGU-K) com 11 equipes."
        spec["annualPorpoisingSensitivity"] = 0.080
        spec["has2026ActiveAeroXZ"] = True
        spec["hasDrs"] = False
        spec["ersPowerKw"] = 350.0
        spec["icePeakPowerKw"] = 400.0
    else:
        spec["regulationHighlightPtBr"] = f"Especificação técnica histórica FIA temporada {year} ({spec['chassis3DArchetype']})."
        spec["tireChangeAllowedInRace"] = year != 2005

    if "ersPowerKw" not in spec:
        if year >= 2014:
            spec["ersPowerKw"] = 120.0
        elif 2009 <= year <= 2013 and year != 2010:
            spec["ersPowerKw"] = 60.0
        else:
            spec["ersPowerKw"] = 0.0
    if "icePeakPowerKw" not in spec:
        spec["icePeakPowerKw"] = round(float(spec["combinedPeakPowerKw"]) - float(spec["ersPowerKw"]), 1)
    spec["chassisWidthM"] = 1.90 if year == 2026 else (2.00 if (1973 <= year <= 1997 or 2017 <= year <= 2025) else 1.80)
    return spec


def main() -> None:
    os.makedirs(SEASONS_OUT_DIR, exist_ok=True)
    os.makedirs(CALENDARS_OUT_DIR, exist_ok=True)

    circuits_meta = fetch_all_circuits_metadata()
    seen_circuits: dict[str, dict] = {}

    for year in range(1950, 2027):
        cache_file = os.path.join(LOCAL_JOLPICA_CACHE_DIR, f"{year}.json")
        if not os.path.exists(cache_file):
            raise FileNotFoundError(f"Expected cached Jolpica season file {cache_file}")

        with open(cache_file, "r", encoding="utf-8") as fp:
            raw = json.load(fp)

        # Ensure strict proportional ranking metrics & gap to leader
        constructors = raw["constructors"]
        leader_pts = max((float(c["constructorPoints"]) for c in constructors), default=1.0)
        if leader_pts <= 0.0:
            leader_pts = 1.0

        enriched_constructors = []
        for c in constructors:
            pts = float(c["constructorPoints"])
            ratio = max(0.0, min(1.0, pts / leader_pts))
            perf_idx = round(0.885 + 0.115 * (ratio ** 0.72), 5)
            rookie_wt = round((1.045 - perf_idx) ** 2.25 * 100.0, 4)
            c_copy = dict(c)
            c_copy["proportionalPerformanceIndex"] = perf_idx
            c_copy["performanceDeficitToLeaderPct"] = round((1.0 - perf_idx) * 100.0, 3)
            c_copy["rookieOfferProbabilityWeight"] = rookie_wt
            enriched_constructors.append(c_copy)

        # Build dedicated calendar JSON & collect circuit metadata for climates.json
        cal_rounds = []
        for r in raw["calendar"]:
            cid = r["circuitId"]
            date_iso = r["dateIso"]
            month = int(date_iso.split("-")[1]) if "-" in date_iso else 6
            cmeta = circuits_meta.get(cid, {
                "circuitName": r["circuitName"],
                "locality": r["locality"],
                "country": r["country"],
                "lat": 0.0,
                "long": 0.0,
            })
            if not cmeta.get("locality"):
                cmeta["locality"] = r["locality"]
            if not cmeta.get("country"):
                cmeta["country"] = r["country"]
            if not cmeta.get("circuitName"):
                cmeta["circuitName"] = r["circuitName"]
            seen_circuits[cid] = cmeta

            clim = infer_climate_entry(cid, cmeta)
            month_rain = clim["monthly_rain_probability_01"][str(month)]

            cal_rounds.append({
                "round": int(r["round"]),
                "gpId": r["gpId"],
                "officialRaceName": r["officialRaceName"],
                "circuitId": cid,
                "circuitName": r["circuitName"],
                "locality": r["locality"],
                "country": r["country"],
                "latitudeDeg": clim["latitude_deg"],
                "longitudeDeg": clim["longitude_deg"],
                "altitudeMeters": clim["altitude_m"],
                "dateIso": date_iso,
                "month": month,
                "climateKey": cid,
                "rainDisabled": clim["rain_disabled"],
                "monthlyRainProbability01": month_rain,
                "drizzleProbability01": round(month_rain * clim["drizzle_share_when_wet_01"], 4),
                "heavyRainProbability01": round(month_rain * clim["heavy_rain_share_when_wet_01"], 4),
                "mapped3DTrackProfileId": r["mapped3DTrackProfileId"],
            })

        calendar_doc = {
            "seasonYear": year,
            "dataSource": "Jolpica-F1 Historical World Championship Database",
            "totalRounds": len(cal_rounds),
            "rounds": cal_rounds,
        }
        with open(os.path.join(CALENDARS_OUT_DIR, f"{year}.json"), "w", encoding="utf-8") as fp:
            json.dump(calendar_doc, fp, indent=2, ensure_ascii=False)

        season_doc = {
            "seasonYear": year,
            "dataSource": "Jolpica-F1 Historical World Championship Database",
            "calendarRef": f"data/calendars/{year}.json",
            "totalRounds": len(cal_rounds),
            "totalConstructors": len(enriched_constructors),
            "annualRegulationSpec": enrich_annual_spec(year, raw["annualRegulationSpec"]),
            "worldDriversChampion": raw["worldDriversChampion"],
            "worldConstructorsChampion": raw["worldConstructorsChampion"],
            "constructors": enriched_constructors,
        }
        with open(os.path.join(SEASONS_OUT_DIR, f"{year}.json"), "w", encoding="utf-8") as fp:
            json.dump(season_doc, fp, indent=2, ensure_ascii=False)

    # Build comprehensive data/climates.json covering all historical circuits + 1:1 aliases
    circuits_climates: dict[str, dict] = {}
    for cid in sorted(seen_circuits.keys()):
        circuits_climates[cid] = infer_climate_entry(cid, seen_circuits[cid])

    # Add 1:1 Godot/Physics track aliases for seamless WeatherLutSystem lookups
    circuits_climates["brianza_1_1"] = dict(circuits_climates["monza"], circuit_id="brianza_1_1")
    circuits_climates["interlagos_1_1"] = dict(circuits_climates["interlagos"], circuit_id="interlagos_1_1")
    circuits_climates["monte_carlo_1_1"] = dict(circuits_climates["monaco"], circuit_id="monte_carlo_1_1")

    climates_doc = {
        "schema_version": "1.0.0",
        "total_circuits": len(seen_circuits),
        "circuits": circuits_climates,
    }
    with open(CLIMATES_OUT_PATH, "w", encoding="utf-8") as fp:
        json.dump(climates_doc, fp, indent=2, ensure_ascii=False)

    print(
        f"FASE 1 DATA READY: 77 seasons in {SEASONS_OUT_DIR}, "
        f"77 calendars in {CALENDARS_OUT_DIR}, "
        f"{len(seen_circuits)} historical circuits (+3 aliases) in {CLIMATES_OUT_PATH}."
    )


if __name__ == "__main__":
    main()
