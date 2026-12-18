#!/usr/bin/env python3
"""
FASE 1 / LOTE 1 & LOTE 2 — Official Historical Database Generator (1950–2026)
Cross-platform (Windows & Linux) pipeline with zero hardcoded machine paths.

Cache / Source Resolution Order:
  1. --cache-dir <PATH> (CLI argument)
  2. F1SIM_JOLPICA_CACHE_DIR (environment variable)
  3. ./build/.cache/jolpica (repository-local cache directory)
  4. Existing repository data/seasons/*.json & data/calendars/*.json (unless --refresh-api)
  5. Live Jolpica-F1 API (https://api.jolpi.ca/ergast/f1/)

Historical Entry / Car Number / Engine Enrichment (F1DB CSV):
  1. --f1db-dir <PATH> (CLI argument)
  2. F1SIM_F1DB_DIR (environment variable)
  3. <cache_dir>/f1db (auto-downloaded from official F1DB release zip if missing)

Generates:
  - data/seasons/1950.json .. data/seasons/2026.json (77 files)
  - data/calendars/1950.json .. data/calendars/2026.json (77 files)
  - data/climates.json (all historical F1 circuits 1950-2026 with calibrated topography & climate)
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import html
import json
import os
import re
import sys
import time
import unicodedata
import urllib.error
import urllib.request
import zipfile
from collections import Counter, defaultdict
from pathlib import Path

ROOT_DIR = Path(__file__).resolve().parent.parent
SEASONS_OUT_DIR = ROOT_DIR / "data" / "seasons"
CALENDARS_OUT_DIR = ROOT_DIR / "data" / "calendars"
CLIMATES_OUT_PATH = ROOT_DIR / "data" / "climates.json"
DEFAULT_LOCAL_CACHE_DIR = ROOT_DIR / "build" / ".cache" / "jolpica"
API_BASE = "https://api.jolpi.ca/ergast/f1"
F1DB_CSV_ZIP_URL = "https://github.com/f1db/f1db/releases/download/v2026.23.0/f1db-csv.zip"

INDY500_ONLY_CONSTRUCTORS = {
    "kurtis_kraft", "deidt", "watson", "epperly", "kuzma", "lesovsky", "phillips",
    "trevis", "moore", "pankratz", "schroeder", "stevens", "marchese", "bromme",
    "christensen", "dunn", "elder", "ewing", "hall", "langley", "meskowski",
    "nicolson", "olson", "pawl", "rae", "sherman", "snowberger", "sutton", "turner",
    "adams", "del_roy", "emery", "meyer", "etter", "mcguire",
}

TEAM_COLORS: dict[str, tuple[int, int, int]] = {
    "ferrari": (0xDC0000, 0xFFF200, 0xFFFFFF),
    "mclaren": (0xFF8000, 0x181C24, 0x47C7FC),
    "mercedes": (0x00D2BE, 0x141619, 0xC8CDD2),
    "red_bull": (0x121F45, 0xFCD700, 0xCC1E4A),
    "williams": (0x005AFF, 0xFFFFFF, 0x041E42),
    "lotus": (0x154734, 0xE6C229, 0x111111),
    "team_lotus": (0x111111, 0xD4AF37, 0x154734),
    "lotus_climax": (0x154734, 0xF4D03F, 0xFFFFFF),
    "lotus_ford": (0x111111, 0xD4AF37, 0xCC0000),
    "lotus_f1": (0x111111, 0xD4AF37, 0xC8102E),
    "alfa": (0x9B0000, 0xF5F5F0, 0x1E4D2B),
    "maserati": (0xB80F0A, 0xE8E8E8, 0x003366),
    "vanwall": (0x004225, 0xE5E5E5, 0xFFD700),
    "cooper": (0x003B2B, 0xFFFFFF, 0x1A1A1A),
    "cooper-climax": (0x003B2B, 0xFFFFFF, 0x1A1A1A),
    "brabham": (0x002B5C, 0xFFFFFF, 0xC5A059),
    "brm": (0x0B3B24, 0xFF6600, 0xE0E0E0),
    "tyrrell": (0x003399, 0xFFFFFF, 0xCC0000),
    "benetton": (0x00994C, 0x0066CC, 0xFFCC00),
    "renault": (0xFFF500, 0x111111, 0xFFFFFF),
    "alpine": (0x0090FF, 0xFF66B2, 0x0A1128),
    "aston_martin": (0x006F62, 0xCEDC00, 0x0A2420),
    "haas": (0xE6002B, 0xFFFFFF, 0x18181B),
    "rb": (0x1634CB, 0xFFFFFF, 0xE10600),
    "racing_bulls": (0x1634CB, 0xFFFFFF, 0xE10600),
    "alphatauri": (0x2B4562, 0xFFFFFF, 0x142130),
    "toro_rosso": (0x0032FF, 0xCC0000, 0xFFD700),
    "sauber": (0x006EFF, 0xFFFFFF, 0x52E252),
    "audi": (0xBB0A30, 0x1A1C1E, 0xE5E7EB),
    "cadillac": (0xD4AF37, 0x0B192C, 0xE5E7EB),
    "jordan": (0xEAB308, 0x111111, 0xFFFFFF),
    "bar": (0xF5F5F5, 0xCC0000, 0x8C7853),
    "honda": (0xF8F9FA, 0xCC0000, 0x111111),
    "brawn": (0xF5F7FA, 0xB8FF00, 0x111111),
    "toyota": (0xE10600, 0xFFFFFF, 0xCCCCCC),
    "jaguar": (0x004225, 0xFFFFFF, 0xC0C0C0),
    "minardi": (0x141414, 0xFFD700, 0xFFFFFF),
    "ligier": (0x0055A4, 0xFFFFFF, 0xEF4135),
    "arrows": (0xFF7F00, 0x141414, 0xFFFFFF),
    "matra": (0x0047AB, 0xFFFFFF, 0xED2939),
    "march": (0xD92B2B, 0xFFFFFF, 0x1A1A1A),
    "shadow": (0x111111, 0xE5E5E5, 0xCC0000),
    "wolf": (0x0B0E14, 0xD4AF37, 0xCC0000),
    "hesketh": (0xFFFFFF, 0x003399, 0xCC0000),
    "force_india": (0xFF80C7, 0xFF7F00, 0x008000),
    "racing_point": (0xF596C8, 0x1E3A8A, 0xFFFFFF),
    "bmw_sauber": (0xFFFFFF, 0x003399, 0xCC0000),
}

# Canonical 10 Team-Merit Reward Vehicles (100% parity with schemas/art_manifest.json & OfficialConstructorGiftCatalog)
# Format: constructor_id -> (model_origin_year, min_award_season, canonical_vehicle_id, display_name)
TEAM_GIFT_CARS: dict[str, tuple[int, int, str, str]] = {
    "alfa": (1950, 1951, "alfa_158_1950", "Alfa Romeo 158 Alfetta Compressore (1950)"),
    "team_lotus": (1978, 1979, "lotus_79_1978", "Team Lotus 79 Venturi Ground Effect (1978)"),
    "mclaren": (1988, 1989, "mclaren_mp4_4_1988", "McLaren-Honda MP4/4 Turbo (1988)"),
    "williams": (1992, 1993, "williams_fw14b_1992", "Williams-Renault FW14B Active (1992)"),
    "benetton": (1995, 1996, "benetton_b195_1995", "Benetton-Renault B195 V10 (1995)"),
    "ferrari": (2004, 2005, "ferrari_f2004_2004", "Scuderia Ferrari F2004 V10 (2004)"),
    "renault": (2005, 2006, "renault_r25_2005", "Renault F1 R25 V10 (2005)"),
    "brawn": (2009, 2010, "brawn_bgp001_2009", "Brawn GP BGP 001 Double Diffuser (2009)"),
    "mercedes": (2020, 2021, "mercedes_w11_2020", "Mercedes-AMG F1 W11 EQ Performance (2020)"),
    "red_bull": (2023, 2024, "red_bull_rb19_2023", "Red Bull Racing RB19 Venturi (2023)"),
}


def build_merit_gift_car(constructor_id: str, season_year: int) -> dict | None:
    entry = TEAM_GIFT_CARS.get(constructor_id)
    if entry is None:
        return None
    origin_year, min_award_season, vehicle_id, display_name = entry
    # Strictly null whenever seasonYear <= modelOriginYear (eligible only from min_award_season onward)
    if season_year <= origin_year or season_year < min_award_season:
        return None
    return {
        "giftCarId": vehicle_id,
        "displayName": display_name,
        "modelOriginYear": origin_year,
        "minAwardSeason": min_award_season,
        "eligibleConstructorId": constructor_id,
    }

# Explicit meteorological and topographic calibration for key F1 circuits (1950-2026)
CIRCUIT_CLIMATE_PROFILES: dict[str, dict] = {
    "losail": {
        "zone": "hyper_arid_desert", "altitude_m": 13, "ambient_c": 27.5, "track_dry_c": 33.0,
        "humidity": 0.44, "peak_rain_mm_h": 0.0, "drainage_per_s": 0.012, "ponding_factor": 1.2,
        "base_rain_prob": 0.000, "drizzle_share": 0.0, "rain_disabled": True, "max_monthly_cap": 0.0,
    },
    "yas_marina": {
        "zone": "hyper_arid_desert", "altitude_m": 4, "ambient_c": 28.0, "track_dry_c": 34.5,
        "humidity": 0.48, "peak_rain_mm_h": 0.0, "drainage_per_s": 0.012, "ponding_factor": 1.2,
        "base_rain_prob": 0.000, "drizzle_share": 0.0, "rain_disabled": True, "max_monthly_cap": 0.0,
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
    "vegas": {
        "zone": "mojave_arid_desert", "altitude_m": 610, "ambient_c": 15.5, "track_dry_c": 19.5,
        "humidity": 0.26, "peak_rain_mm_h": 8.0, "drainage_per_s": 0.011, "ponding_factor": 1.8,
        "base_rain_prob": 0.025, "drizzle_share": 0.82, "rain_disabled": False, "max_monthly_cap": 0.035,
    },
    "las_vegas": {
        "zone": "mojave_arid_desert", "altitude_m": 610, "ambient_c": 15.5, "track_dry_c": 19.5,
        "humidity": 0.26, "peak_rain_mm_h": 8.0, "drainage_per_s": 0.011, "ponding_factor": 1.8,
        "base_rain_prob": 0.025, "drizzle_share": 0.82, "rain_disabled": False, "max_monthly_cap": 0.035,
    },
    "caesars_palace": {
        "zone": "mojave_arid_desert", "altitude_m": 610, "ambient_c": 15.5, "track_dry_c": 19.5,
        "humidity": 0.26, "peak_rain_mm_h": 8.0, "drainage_per_s": 0.011, "ponding_factor": 1.8,
        "base_rain_prob": 0.025, "drizzle_share": 0.82, "rain_disabled": False, "max_monthly_cap": 0.035,
    },
    "phoenix": {
        "zone": "sonoran_arid_desert", "altitude_m": 331, "ambient_c": 27.0, "track_dry_c": 42.0,
        "humidity": 0.24, "peak_rain_mm_h": 9.0, "drainage_per_s": 0.011, "ponding_factor": 1.8,
        "base_rain_prob": 0.024, "drizzle_share": 0.80, "rain_disabled": False, "max_monthly_cap": 0.035,
    },
    "baku": {
        "zone": "caspian_semi_arid_depression", "altitude_m": -28, "ambient_c": 24.0, "track_dry_c": 37.0,
        "humidity": 0.50, "peak_rain_mm_h": 14.0, "drainage_per_s": 0.010, "ponding_factor": 2.1,
        "base_rain_prob": 0.052, "drizzle_share": 0.78, "rain_disabled": False, "max_monthly_cap": 0.065,
    },
    "miami": {
        "zone": "tropical_monsoon_coastal", "altitude_m": 2, "ambient_c": 29.5, "track_dry_c": 46.0,
        "humidity": 0.74, "peak_rain_mm_h": 82.0, "drainage_per_s": 0.0092, "ponding_factor": 4.3,
        "base_rain_prob": 0.280, "drizzle_share": 0.45, "rain_disabled": False,
    },
    "albert_park": {
        "zone": "oceanic_temperate_bay", "altitude_m": 10, "ambient_c": 21.5, "track_dry_c": 34.0,
        "humidity": 0.64, "peak_rain_mm_h": 46.0, "drainage_per_s": 0.0090, "ponding_factor": 3.5,
        "base_rain_prob": 0.240, "drizzle_share": 0.62, "rain_disabled": False,
    },
    "zandvoort": {
        "zone": "north_sea_coastal_dunes", "altitude_m": 3, "ambient_c": 18.5, "track_dry_c": 28.5,
        "humidity": 0.77, "peak_rain_mm_h": 54.0, "drainage_per_s": 0.0092, "ponding_factor": 3.7,
        "base_rain_prob": 0.360, "drizzle_share": 0.64, "rain_disabled": False,
    },
    "marina_bay": {
        "zone": "equatorial_maritime_night", "altitude_m": 5, "ambient_c": 29.5, "track_dry_c": 35.5,
        "humidity": 0.82, "peak_rain_mm_h": 88.0, "drainage_per_s": 0.0090, "ponding_factor": 4.7,
        "base_rain_prob": 0.310, "drizzle_share": 0.42, "rain_disabled": False,
    },
    "imola": {
        "zone": "emilia_romagna_subcontinental", "altitude_m": 37, "ambient_c": 20.5, "track_dry_c": 33.5,
        "humidity": 0.66, "peak_rain_mm_h": 56.0, "drainage_per_s": 0.0088, "ponding_factor": 3.9,
        "base_rain_prob": 0.270, "drizzle_share": 0.58, "rain_disabled": False,
    },
    "villeneuve": {
        "zone": "st_lawrence_humid_continental", "altitude_m": 15, "ambient_c": 22.0, "track_dry_c": 35.0,
        "humidity": 0.68, "peak_rain_mm_h": 62.0, "drainage_per_s": 0.0086, "ponding_factor": 4.1,
        "base_rain_prob": 0.340, "drizzle_share": 0.56, "rain_disabled": False,
    },
    "catalunya": {
        "zone": "mediterranean_catalonia", "altitude_m": 120, "ambient_c": 24.5, "track_dry_c": 41.0,
        "humidity": 0.57, "peak_rain_mm_h": 42.0, "drainage_per_s": 0.0095, "ponding_factor": 3.1,
        "base_rain_prob": 0.160, "drizzle_share": 0.62, "rain_disabled": False,
    },
    "hungaroring": {
        "zone": "pannonian_continental_basin", "altitude_m": 210, "ambient_c": 27.5, "track_dry_c": 45.0,
        "humidity": 0.56, "peak_rain_mm_h": 58.0, "drainage_per_s": 0.0090, "ponding_factor": 3.7,
        "base_rain_prob": 0.240, "drizzle_share": 0.54, "rain_disabled": False,
    },
    "red_bull_ring": {
        "zone": "styrian_alpine_foothills", "altitude_m": 677, "ambient_c": 21.0, "track_dry_c": 35.0,
        "humidity": 0.70, "peak_rain_mm_h": 68.0, "drainage_per_s": 0.0092, "ponding_factor": 4.0,
        "base_rain_prob": 0.350, "drizzle_share": 0.55, "rain_disabled": False,
    },
    "oesterreichring": {
        "zone": "styrian_alpine_foothills", "altitude_m": 677, "ambient_c": 21.0, "track_dry_c": 34.5,
        "humidity": 0.70, "peak_rain_mm_h": 68.0, "drainage_per_s": 0.0088, "ponding_factor": 4.1,
        "base_rain_prob": 0.350, "drizzle_share": 0.55, "rain_disabled": False,
    },
    "americas": {
        "zone": "central_texas_subtropical", "altitude_m": 161, "ambient_c": 26.5, "track_dry_c": 41.5,
        "humidity": 0.60, "peak_rain_mm_h": 60.0, "drainage_per_s": 0.0092, "ponding_factor": 3.6,
        "base_rain_prob": 0.210, "drizzle_share": 0.55, "rain_disabled": False,
    },
    "kyalami": {
        "zone": "highveld_subtropical_plateau", "altitude_m": 1500, "ambient_c": 24.5, "track_dry_c": 40.0,
        "humidity": 0.52, "peak_rain_mm_h": 55.0, "drainage_per_s": 0.0095, "ponding_factor": 3.3,
        "base_rain_prob": 0.190, "drizzle_share": 0.52, "rain_disabled": False,
    },
    "rodriguez": {
        "zone": "valley_of_mexico_high_altitude", "altitude_m": 2240, "ambient_c": 21.5, "track_dry_c": 39.5,
        "humidity": 0.50, "peak_rain_mm_h": 52.0, "drainage_per_s": 0.0090, "ponding_factor": 3.5,
        "base_rain_prob": 0.190, "drizzle_share": 0.58, "rain_disabled": False,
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
    "nurburgring": {
        "zone": "eifel_upland_temperate", "altitude_m": 620, "ambient_c": 17.5, "track_dry_c": 27.0,
        "humidity": 0.78, "peak_rain_mm_h": 64.0, "drainage_per_s": 0.0085, "ponding_factor": 4.3,
        "base_rain_prob": 0.410, "drizzle_share": 0.60, "rain_disabled": False,
    },
    "hockenheimring": {
        "zone": "rhine_valley_continental", "altitude_m": 103, "ambient_c": 24.0, "track_dry_c": 37.5,
        "humidity": 0.64, "peak_rain_mm_h": 56.0, "drainage_per_s": 0.0090, "ponding_factor": 3.8,
        "base_rain_prob": 0.340, "drizzle_share": 0.56, "rain_disabled": False,
    },
    "fuji": {
        "zone": "mount_fuji_foothills_humid", "altitude_m": 580, "ambient_c": 18.5, "track_dry_c": 27.5,
        "humidity": 0.81, "peak_rain_mm_h": 84.0, "drainage_per_s": 0.0084, "ponding_factor": 4.7,
        "base_rain_prob": 0.460, "drizzle_share": 0.50, "rain_disabled": False,
    },
    "shanghai": {
        "zone": "yangtze_delta_subtropical", "altitude_m": 5, "ambient_c": 21.0, "track_dry_c": 32.0,
        "humidity": 0.73, "peak_rain_mm_h": 62.0, "drainage_per_s": 0.0086, "ponding_factor": 4.2,
        "base_rain_prob": 0.320, "drizzle_share": 0.58, "rain_disabled": False,
    },
}


def resolve_cache_dir(cli_cache_dir: str | None) -> Path:
    if cli_cache_dir and cli_cache_dir.strip():
        return Path(cli_cache_dir).expanduser().resolve()
    env_cache = os.environ.get("F1SIM_JOLPICA_CACHE_DIR", "").strip()
    if env_cache:
        return Path(env_cache).expanduser().resolve()
    return DEFAULT_LOCAL_CACHE_DIR


def fetch_json(url: str) -> dict:
    for attempt in range(6):
        try:
            time.sleep(0.32)
            req = urllib.request.Request(url, headers={"User-Agent": "F1Sim1950To2026-HistoricalPipeline/2.0"})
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


def load_or_fetch_circuits_metadata(cache_dir: Path, refresh_api: bool) -> dict[str, dict]:
    cache_meta_file = cache_dir / "circuits_meta.json"
    if not refresh_api and cache_meta_file.is_file():
        with cache_meta_file.open("r", encoding="utf-8") as fp:
            return json.load(fp)

    if not refresh_api and CLIMATES_OUT_PATH.is_file():
        try:
            with CLIMATES_OUT_PATH.open("r", encoding="utf-8") as fp:
                existing = json.load(fp).get("circuits", {})
            seeded: dict[str, dict] = {}
            for cid, entry in existing.items():
                if cid.endswith("_1_1") or cid == "caesars_palace":
                    continue
                seeded[cid] = {
                    "circuitName": entry.get("circuit_name", cid),
                    "locality": entry.get("locality", ""),
                    "country": entry.get("country", ""),
                    "lat": float(entry.get("latitude_deg", 0.0)),
                    "long": float(entry.get("longitude_deg", 0.0)),
                }
            if len(seeded) >= 75:
                return seeded
        except Exception:
            pass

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
        if circuits:
            cache_dir.mkdir(parents=True, exist_ok=True)
            with cache_meta_file.open("w", encoding="utf-8") as fp:
                json.dump(circuits, fp, indent=2, ensure_ascii=False)
    except Exception as exc:
        print(f"Warning: Jolpica circuits endpoint fallback ({exc})", file=sys.stderr)
    return circuits


def infer_engine_supplier(constructor_id: str, constructor_name: str, year: int) -> str:
    cid = constructor_id.lower()
    if year == 2026:
        return {
            "mercedes": "Mercedes-AMG F1 M17 E Performance",
            "ferrari": "Ferrari 067/6 Hybrid",
            "mclaren": "Mercedes-AMG F1 M17 E Performance",
            "williams": "Mercedes-AMG F1 M17 E Performance",
            "alpine": "Mercedes-AMG F1 M17 E Performance",
            "red_bull": "Red Bull Ford DM01",
            "rb": "Red Bull Ford DM01",
            "racing_bulls": "Red Bull Ford DM01",
            "aston_martin": "Honda RA626H",
            "haas": "Ferrari 067/6 Hybrid",
            "cadillac": "Ferrari 067/6 Hybrid",
            "audi": "Audi AFR 26 Hybrid",
        }.get(cid, constructor_name)
    if cid == "mclaren":
        if 1995 <= year <= 2014 or year >= 2021:
            return "Mercedes"
        if 1988 <= year <= 1992 or 2015 <= year <= 2017:
            return "Honda"
        if 2018 <= year <= 2020:
            return "Renault"
        if 1984 <= year <= 1987:
            return "TAG Porsche Turbo"
        return "Ford Cosworth"
    if cid == "williams":
        if 2000 <= year <= 2005:
            return "BMW"
        if 1989 <= year <= 1997 or 2012 <= year <= 2013:
            return "Renault"
        if 1983 <= year <= 1987:
            return "Honda Turbo"
        if year >= 2014:
            return "Mercedes"
        return "Ford Cosworth"
    if cid == "red_bull":
        if 2007 <= year <= 2018:
            return "Renault"
        if 2019 <= year <= 2025:
            return "Honda RBPT"
        return "Ferrari"
    if cid in ("bar", "jordan") and 2000 <= year <= 2005:
        return "Honda" if cid == "bar" else ("Honda" if year <= 2002 else ("Ford Cosworth" if year <= 2004 else "Toyota"))
    if cid == "sauber":
        if 1997 <= year <= 2005 or 2010 <= year <= 2025:
            return "Ferrari"
        if 2006 <= year <= 2009:
            return "BMW"
        return "Mercedes / Ilmor"
    if cid == "haas":
        return "Ferrari"
    if cid == "aston_martin":
        return "Mercedes" if year <= 2025 else "Honda"
    if cid == "alpine":
        return "Renault E-Tech" if year <= 2025 else "Mercedes"
    if cid in ("rb", "racing_bulls", "alphatauri", "toro_rosso"):
        return "Honda RBPT" if year >= 2018 else "Ferrari / Renault"
    if "-" in constructor_name:
        return html.unescape(constructor_name.split("-", 1)[1].strip())
    return html.unescape(constructor_name)


CANONICAL_TIRE_SUPPLIERS: tuple[str, ...] = (
    "Pirelli",
    "Goodyear",
    "Bridgestone",
    "Michelin",
    "Dunlop",
    "Firestone",
    "Englebert",
    "Continental",
    "Avon",
)


def infer_tire_supplier(constructor_id: str, year: int) -> str:
    """Era-authentic fallback tire supplier resolver when F1DB CSVs are unavailable or for unmapped 1950s–60s privateers."""
    cid = constructor_id.lower()
    if year >= 2011:
        return "Pirelli"
    if 2007 <= year <= 2010:
        return "Bridgestone"
    if 2001 <= year <= 2006:
        bs_teams = {"ferrari", "sauber", "jordan", "minardi", "mf1", "spyker_mf1", "super_aguri", "arrows", "prost"}
        if cid in bs_teams or (cid == "bar" and year <= 2003) or (cid in ("williams", "toyota") and year == 2006):
            return "Bridgestone"
        return "Michelin"
    if 1999 <= year <= 2000:
        return "Bridgestone"
    if 1997 <= year <= 1998:
        bs_97_98 = {"prost", "arrows", "stewart", "minardi"}
        if cid in bs_97_98 or (year == 1998 and cid in ("mclaren", "benetton")):
            return "Bridgestone"
        return "Goodyear"
    if 1992 <= year <= 1996:
        return "Goodyear"
    if 1968 <= year <= 1991:
        if year in (1977, 1978, 1979, 1980, 1981, 1982, 1983, 1984) and cid in ("renault", "ferrari") and year <= 1980:
            return "Michelin"
        return "Goodyear"
    if 1958 <= year <= 1967:
        if cid in ("ferrari", "lotus-ford", "lotus-brm", "lotus-climax", "cooper-maserati", "honda") and year >= 1966:
            return "Firestone"
        if cid in ("brabham-repco", "brm", "eagle-weslake", "mclaren-brm") and year >= 1966:
            return "Goodyear"
        return "Dunlop"
    # 1950–1957 historical front-engine era
    if cid == "mercedes":
        return "Continental"
    if cid in ("simca", "gordini") or (cid == "ferrari" and year >= 1955):
        return "Englebert"
    if cid in ("bmw", "mbm", "re", "cooper", "connaught", "era", "alta", "hwm", "lago", "frazer_nash"):
        return "Dunlop"
    if cid in ("nichels", "wetteroth"):
        return "Firestone"
    return "Pirelli"


def compute_team_tire_thermal_profile(
    year: int,
    constructor_id: str,
    perf_idx: float,
    tire_supplier: str,
) -> tuple[float, float, float]:
    """
    Deterministic per-constructor tire thermal signature:
      - tireHeatGenerationScale in [0.84, 1.18] (high-warmup / thermal-aggressive vs. gentle / slow-warmup chassis)
      - frontRearThermalBias in [-0.30, +0.30] (negative = rear-axle thermal bias; positive = front-axle thermal bias)
      - tireCoolingDuctEfficiency in [0.88, 1.12] (brake/rim cooling duct rejection efficiency)
    """
    cid = constructor_id.lower()
    digest = hashlib.sha256(f"f1sim_thermal:{year}:{cid}:{tire_supplier}".encode("utf-8")).digest()
    u_heat = int.from_bytes(digest[0:4], "big") / 4294967295.0
    u_bias = int.from_bytes(digest[4:8], "big") / 4294967295.0
    u_cool = int.from_bytes(digest[8:12], "big") / 4294967295.0

    # Team/era engineering philosophies layered onto deterministic chassis signature
    heat_offset = 0.0
    if cid in ("haas", "ferrari", "renault", "alpine", "jordan", "arrows"):
        heat_offset += 0.045
    elif cid in ("mercedes", "mclaren", "red_bull", "williams", "sauber", "brawn"):
        heat_offset -= 0.030

    if year in (2022, 2023) and cid == "mercedes":
        heat_offset -= 0.055  # notoriously slow warm-up W13/W14
    elif year in (2024, 2025) and cid in ("mclaren", "red_bull"):
        heat_offset -= 0.025  # elite race-stint thermal preservation
    elif year >= 2022 and cid == "haas":
        heat_offset += 0.060  # high tire energy input / quick warm-up

    if tire_supplier == "Michelin":
        heat_offset -= 0.015
    elif tire_supplier == "Pirelli" and year >= 2011:
        heat_offset += 0.015

    heat_scale = 1.00 + heat_offset + (u_heat - 0.5) * 0.24
    heat_scale = round(max(0.84, min(1.18, heat_scale)), 4)

    # Era weight-distribution and torque-driven front/rear thermal bias
    if year <= 1957:
        era_bias = 0.13  # front-engine 52/48 weight bias loads front bias-ply tires
    elif year <= 1967:
        era_bias = -0.05  # rear-engine 38/62 monocoque
    elif 1983 <= year <= 1988:
        era_bias = -0.11  # 1.5L turbo rear-traction thermal load
    elif year >= 2022:
        era_bias = 0.03  # 18-inch heavy front-limited understeer tendency
    else:
        era_bias = 0.00

    fr_bias = era_bias + (u_bias - 0.5) * 0.28
    fr_bias = round(max(-0.30, min(0.30, fr_bias)), 4)

    # Cooling duct efficiency scales plausibly with team engineering level and opposes excessive heat buildup
    perf_norm = max(0.0, min(1.0, (perf_idx - 0.885) / 0.115))
    era_cool_base = 0.945 if year < 1970 else (0.975 if year < 2000 else 1.005)
    cooling_eff = era_cool_base + (perf_norm - 0.5) * 0.09 + (u_cool - 0.5) * 0.10 - (heat_scale - 1.0) * 0.12
    cooling_eff = round(max(0.88, min(1.12, cooling_eff)), 4)

    return heat_scale, fr_bias, cooling_eff


# Official FIA 2026 Formula One World Championship 24-Round Calendar
# (Restores Bahrain R4 & Saudi Arabia R5 and removes Jolpica R16 "Bahrain Grand Prix in Malaysia" at Sepang)
OFFICIAL_FIA_2026_CALENDAR: list[dict] = [
    {"round": 1, "officialRaceName": "Australian Grand Prix", "circuitId": "albert_park", "circuitName": "Albert Park Grand Prix Circuit", "locality": "Melbourne", "country": "Australia", "dateIso": "2026-03-08"},
    {"round": 2, "officialRaceName": "Chinese Grand Prix", "circuitId": "shanghai", "circuitName": "Shanghai International Circuit", "locality": "Shanghai", "country": "China", "dateIso": "2026-03-15"},
    {"round": 3, "officialRaceName": "Japanese Grand Prix", "circuitId": "suzuka", "circuitName": "Suzuka Circuit", "locality": "Suzuka", "country": "Japan", "dateIso": "2026-03-29"},
    {"round": 4, "officialRaceName": "Bahrain Grand Prix", "circuitId": "bahrain", "circuitName": "Bahrain International Circuit", "locality": "Sakhir", "country": "Bahrain", "dateIso": "2026-04-12"},
    {"round": 5, "officialRaceName": "Saudi Arabian Grand Prix", "circuitId": "jeddah", "circuitName": "Jeddah Corniche Circuit", "locality": "Jeddah", "country": "Saudi Arabia", "dateIso": "2026-04-19"},
    {"round": 6, "officialRaceName": "Miami Grand Prix", "circuitId": "miami", "circuitName": "Miami International Autodrome", "locality": "Miami", "country": "USA", "dateIso": "2026-05-03"},
    {"round": 7, "officialRaceName": "Canadian Grand Prix", "circuitId": "villeneuve", "circuitName": "Circuit Gilles Villeneuve", "locality": "Montreal", "country": "Canada", "dateIso": "2026-05-24"},
    {"round": 8, "officialRaceName": "Monaco Grand Prix", "circuitId": "monaco", "circuitName": "Circuit de Monaco", "locality": "Monte Carlo", "country": "Monaco", "dateIso": "2026-06-07"},
    {"round": 9, "officialRaceName": "Barcelona-Catalunya Grand Prix", "circuitId": "catalunya", "circuitName": "Circuit de Barcelona-Catalunya", "locality": "Barcelona", "country": "Spain", "dateIso": "2026-06-14"},
    {"round": 10, "officialRaceName": "Austrian Grand Prix", "circuitId": "red_bull_ring", "circuitName": "Red Bull Ring", "locality": "Spielberg", "country": "Austria", "dateIso": "2026-06-28"},
    {"round": 11, "officialRaceName": "British Grand Prix", "circuitId": "silverstone", "circuitName": "Silverstone Circuit", "locality": "Silverstone", "country": "UK", "dateIso": "2026-07-05"},
    {"round": 12, "officialRaceName": "Belgian Grand Prix", "circuitId": "spa", "circuitName": "Circuit de Spa-Francorchamps", "locality": "Spa", "country": "Belgium", "dateIso": "2026-07-19"},
    {"round": 13, "officialRaceName": "Hungarian Grand Prix", "circuitId": "hungaroring", "circuitName": "Hungaroring", "locality": "Budapest", "country": "Hungary", "dateIso": "2026-07-26"},
    {"round": 14, "officialRaceName": "Dutch Grand Prix", "circuitId": "zandvoort", "circuitName": "Circuit Park Zandvoort", "locality": "Zandvoort", "country": "Netherlands", "dateIso": "2026-08-23"},
    {"round": 15, "officialRaceName": "Italian Grand Prix", "circuitId": "monza", "circuitName": "Autodromo Nazionale di Monza", "locality": "Monza", "country": "Italy", "dateIso": "2026-09-06"},
    {"round": 16, "officialRaceName": "Spanish Grand Prix", "circuitId": "madring", "circuitName": "Madring", "locality": "Madrid", "country": "Spain", "dateIso": "2026-09-13"},
    {"round": 17, "officialRaceName": "Azerbaijan Grand Prix", "circuitId": "baku", "circuitName": "Baku City Circuit", "locality": "Baku", "country": "Azerbaijan", "dateIso": "2026-09-26"},
    {"round": 18, "officialRaceName": "Singapore Grand Prix", "circuitId": "marina_bay", "circuitName": "Marina Bay Street Circuit", "locality": "Marina Bay", "country": "Singapore", "dateIso": "2026-10-11"},
    {"round": 19, "officialRaceName": "United States Grand Prix", "circuitId": "americas", "circuitName": "Circuit of the Americas", "locality": "Austin", "country": "USA", "dateIso": "2026-10-25"},
    {"round": 20, "officialRaceName": "Mexico City Grand Prix", "circuitId": "rodriguez", "circuitName": "Autódromo Hermanos Rodríguez", "locality": "Mexico City", "country": "Mexico", "dateIso": "2026-11-01"},
    {"round": 21, "officialRaceName": "São Paulo Grand Prix", "circuitId": "interlagos", "circuitName": "Autódromo José Carlos Pace", "locality": "São Paulo", "country": "Brazil", "dateIso": "2026-11-08"},
    {"round": 22, "officialRaceName": "Las Vegas Grand Prix", "circuitId": "vegas", "circuitName": "Las Vegas Strip Street Circuit", "locality": "Las Vegas", "country": "USA", "dateIso": "2026-11-21"},
    {"round": 23, "officialRaceName": "Qatar Grand Prix", "circuitId": "losail", "circuitName": "Lusail International Circuit", "locality": "Lusail", "country": "Qatar", "dateIso": "2026-11-29"},
    {"round": 24, "officialRaceName": "Abu Dhabi Grand Prix", "circuitId": "yas_marina", "circuitName": "Yas Marina Circuit", "locality": "Abu Dhabi", "country": "UAE", "dateIso": "2026-12-06"},
]

HYPHEN_KEEP_CONSTRUCTORS = {"arzani-volpini", "behra-porsche", "tec-mec"}

CONSTRUCTOR_F1DB_ALIASES: dict[str, str] = {
    "alfa": "alfa-romeo",
    "lago": "talbot-lago",
    "simca": "simca-gordini",
    "team_lotus": "lotus",
    "tomaso": "de-tomaso",
    "derrington": "derrington-francis",
    "leyton": "leyton-house",
    "lambo": "modena",
    "moda": "andrea-moda",
    "mf1": "midland",
    "spyker_mf1": "midland",
    "racing_bulls": "racing-bulls",
    "red_bull": "red-bull",
    "aston_martin": "aston-martin",
    "force_india": "force-india",
    "racing_point": "racing-point",
    "bmw_sauber": "bmw-sauber",
    "toro_rosso": "toro-rosso",
    "super_aguri": "super-aguri",
    "lotus_f1": "lotus-f1",
    "lotus_racing": "lotus-racing",
    "iso_marlboro": "iso-marlboro",
    "frazer_nash": "frazer-nash",
}

ENGINE_HINT_ALIASES: dict[str, str] = {
    "pw": "pratt-whitney",
    "seren": "serenissima",
    "alfa_romeo": "alfa-romeo",
    "castellotti": "castellotti",
    "brm": "brm",
    "climax": "climax",
    "ford": "ford",
    "maserati": "maserati",
    "repco": "repco",
    "weslake": "weslake",
    "matra": "matra",
    "borgward": "borgward",
    "osca": "osca",
    "ferrari": "ferrari",
    "ats": "ats",
    "bmw": "bmw",
    "offenhauser": "offenhauser",
    "jaguar": "jaguar",
    "honda": "honda",
}

# Jolpica duplicate/phantom 0-driver artifacts that never started separately in FIA/F1DB
PHANTOM_CONSTRUCTORS_TO_DROP: set[tuple[int, str]] = {
    (1962, "cooper"),        # duplicate of cooper-climax & cooper-alfa_romeo
    (1963, "team_lotus"),    # duplicate of lotus-climax / lotus-brm / lotus-ford / lotus-maserati
    (1967, "mclaren-ford"),  # McLaren only ran BRM in 1967 (mclaren-brm already present)
    (1968, "mclaren"),       # duplicate of mclaren-ford & mclaren-brm
    (1969, "brm-ford"),      # BRM only ran BRM V12 in 1969 (brm already present)
}

# Mid-season rebrands / chassis-entrant splits representing the exact same 2-car FIA entry
DUPLICATE_CONSTRUCTORS_TO_MERGE: dict[tuple[int, str], str] = {
    (1991, "lola"): "larrousse",   # Larrousse ran Lola LC91 chassis (combined 2.0 pts, Suzuki & Bernard)
    (2006, "spyker_mf1"): "mf1",   # Midland F1 renamed Spyker MF1 for final 3 GPs (Monteiro & Albers)
}


def _normalize_person_name(text: str) -> str:
    decomposed = unicodedata.normalize("NFKD", text or "")
    stripped = "".join(ch for ch in decomposed if not unicodedata.combining(ch))
    cleaned = re.sub(r"[^a-z0-9]+", " ", stripped.lower()).strip()
    cleaned = re.sub(r"\bjr\b", "", cleaned).strip()
    return re.sub(r"\s+", " ", cleaned)


def map_constructor_to_f1db(year: int, cid: str) -> tuple[str, str | None]:
    base_cid = cid
    eng_hint: str | None = None
    if "-" in cid and cid not in HYPHEN_KEEP_CONSTRUCTORS:
        base_cid, eng_hint = cid.split("-", 1)
    if base_cid == "alfa" and year in (1963, 1965):
        fcid = "alfa-special"
    elif base_cid == "williams" and year <= 1975:
        fcid = "frank-williams-racing-cars"
    elif base_cid in ("williams", "wolf") and year == 1976:
        fcid = "wolf-williams"
    elif base_cid == "ats" and year >= 1978:
        fcid = "ats-wheels"
    elif base_cid == "larrousse" and year <= 1991:
        fcid = "lola"
    elif base_cid == "larrousse" and year == 1992:
        fcid = "venturi"
    elif base_cid == "manor" and year == 2015:
        fcid = "marussia"
    elif base_cid == "sauber" and year in (2024, 2025):
        fcid = "kick-sauber"
    elif base_cid == "racing_bulls" and year == 2024:
        fcid = "rb"
    else:
        fcid = CONSTRUCTOR_F1DB_ALIASES.get(base_cid, base_cid.replace("_", "-"))
    feng = ENGINE_HINT_ALIASES.get(eng_hint, eng_hint.replace("_", "-")) if eng_hint else None
    return fcid, feng


def resolve_f1db_dir(cli_f1db_dir: str | None, cache_dir: Path) -> Path | None:
    candidates: list[Path] = []
    if cli_f1db_dir and cli_f1db_dir.strip():
        candidates.append(Path(cli_f1db_dir).expanduser().resolve())
    env_f1db = os.environ.get("F1SIM_F1DB_DIR", "").strip()
    if env_f1db:
        candidates.append(Path(env_f1db).expanduser().resolve())
    local_default = cache_dir / "f1db"
    candidates.append(local_default)

    for cand in candidates:
        if (cand / "f1db-races-race-results.csv").is_file():
            return cand

    # Download & extract official F1DB CSV release into <cache_dir>/f1db if not present
    try:
        local_default.mkdir(parents=True, exist_ok=True)
        zip_path = local_default / "f1db-csv.zip"
        print(f"Downloading F1DB historical CSV archive into {local_default}...")
        req = urllib.request.Request(F1DB_CSV_ZIP_URL, headers={"User-Agent": "F1Sim1950To2026-HistoricalPipeline/2.1"})
        with urllib.request.urlopen(req, timeout=60) as resp:
            zip_path.write_bytes(resp.read())
        with zipfile.ZipFile(zip_path, "r") as zf:
            zf.extractall(local_default)
        if (local_default / "f1db-races-race-results.csv").is_file():
            return local_default
    except Exception as exc:
        print(f"Warning: F1DB CSV archive unavailable ({exc}); keeping existing local entries.", file=sys.stderr)
    return None


class F1DbHistoricalIndex:
    """In-memory index of F1DB historical race entries (1950–2026) for exact annual car numbers, engines, drivers, and wins."""

    def __init__(self, f1db_dir: Path) -> None:
        self.driver_name: dict[str, str] = {}
        self.driver_norm_keys: dict[str, set[str]] = defaultdict(set)
        self.eng_name: dict[str, str] = {}
        self.tyre_name: dict[str, str] = {}
        self.final_driver_pts: dict[tuple[int, str], float] = {}
        self.wins_yc: dict[tuple[int, str], set[str]] = defaultdict(set)
        self.wins_yce: dict[tuple[int, str, str], set[str]] = defaultdict(set)
        self.yc_engs: dict[tuple[int, str], Counter] = defaultdict(Counter)
        self.yc_tyres: dict[tuple[int, str], Counter] = defaultdict(Counter)
        self.yce_tyres: dict[tuple[int, str, str], Counter] = defaultdict(Counter)
        self.yc_drvs: dict[tuple[int, str], dict[str, dict]] = defaultdict(dict)
        self.yce_drvs: dict[tuple[int, str, str], dict[str, dict]] = defaultdict(dict)
        self.yd_nums: dict[tuple[int, str], Counter] = defaultdict(Counter)
        self._load(f1db_dir)

    def _load(self, f1db_dir: Path) -> None:
        with (f1db_dir / "f1db-drivers.csv").open("r", encoding="utf-8", newline="") as fp:
            for r in csv.DictReader(fp):
                did = r["id"]
                name = r["name"]
                self.driver_name[did] = name
                for variant in (
                    name,
                    f"{r.get('firstName', '')} {r.get('lastName', '')}".strip(),
                    r.get("fullName", ""),
                ):
                    nk = _normalize_person_name(variant)
                    if nk:
                        self.driver_norm_keys[nk].add(did)

        with (f1db_dir / "f1db-engine-manufacturers.csv").open("r", encoding="utf-8", newline="") as fp:
            for r in csv.DictReader(fp):
                self.eng_name[r["id"]] = r["name"]

        tyre_path = f1db_dir / "f1db-tyre-manufacturers.csv"
        if tyre_path.is_file():
            with tyre_path.open("r", encoding="utf-8", newline="") as fp:
                for r in csv.DictReader(fp):
                    self.tyre_name[r["id"].strip()] = r["name"].strip()

        # Exact official season Championship points (including Sprint points)
        max_round_seen: dict[tuple[int, str], int] = {}
        standings_path = f1db_dir / "f1db-races-driver-standings.csv"
        if standings_path.is_file():
            with standings_path.open("r", encoding="utf-8", newline="") as fp:
                for r in csv.DictReader(fp):
                    y = int(r["year"])
                    did = r["driverId"]
                    rnd = int(r["round"])
                    pts = float(r["points"] or 0.0)
                    key = (y, did)
                    if rnd >= max_round_seen.get(key, -1):
                        max_round_seen[key] = rnd
                        self.final_driver_pts[key] = pts

        def _ensure_stat(bucket: dict[str, dict], did: str) -> dict:
            st = bucket.get(did)
            if st is None:
                st = {"starts": 0, "qual": 0, "race_pts": 0.0, "nums": Counter(), "first_round": 999}
                bucket[did] = st
            return st

        with (f1db_dir / "f1db-races-race-results.csv").open("r", encoding="utf-8", newline="") as fp:
            for r in csv.DictReader(fp):
                y = int(r["year"])
                fcid = r["constructorId"]
                feng = r["engineManufacturerId"]
                ftyr = (r.get("tyreManufacturerId") or "").strip()
                did = r["driverId"]
                rnd = int(r["round"])
                pts = float(r["points"] or 0.0)
                dnum_raw = r["driverNumber"].strip()
                dnum = int(dnum_raw) if dnum_raw.isdigit() else None

                self.yc_engs[(y, fcid)][feng] += 1
                if ftyr:
                    self.yc_tyres[(y, fcid)][ftyr] += 3
                    self.yce_tyres[(y, fcid, feng)][ftyr] += 3
                if r["positionNumber"] == "1":
                    self.wins_yc[(y, fcid)].add(r["raceId"])
                    self.wins_yce[(y, fcid, feng)].add(r["raceId"])

                for b in (self.yc_drvs[(y, fcid)], self.yce_drvs[(y, fcid, feng)]):
                    st = _ensure_stat(b, did)
                    st["starts"] += 1
                    st["race_pts"] += pts
                    if rnd < st["first_round"]:
                        st["first_round"] = rnd
                    if dnum is not None:
                        st["nums"][dnum] += 2  # prefer race number over qualifying-only number
                if dnum is not None:
                    self.yd_nums[(y, did)][dnum] += 2

        qual_path = f1db_dir / "f1db-races-qualifying-results.csv"
        if qual_path.is_file():
            with qual_path.open("r", encoding="utf-8", newline="") as fp:
                for r in csv.DictReader(fp):
                    y = int(r["year"])
                    fcid = r["constructorId"]
                    feng = r["engineManufacturerId"]
                    ftyr = (r.get("tyreManufacturerId") or "").strip()
                    did = r["driverId"]
                    rnd = int(r["round"])
                    dnum_raw = r["driverNumber"].strip()
                    dnum = int(dnum_raw) if dnum_raw.isdigit() else None

                    if not self.yc_engs[(y, fcid)]:
                        self.yc_engs[(y, fcid)][feng] += 1
                    if ftyr:
                        self.yc_tyres[(y, fcid)][ftyr] += 1
                        self.yce_tyres[(y, fcid, feng)][ftyr] += 1
                    for b in (self.yc_drvs[(y, fcid)], self.yce_drvs[(y, fcid, feng)]):
                        st = _ensure_stat(b, did)
                        st["qual"] += 1
                        if rnd < st["first_round"]:
                            st["first_round"] = rnd
                        if dnum is not None:
                            st["nums"][dnum] += 1
                    if dnum is not None:
                        self.yd_nums[(y, did)][dnum] += 1

        et_path = f1db_dir / "f1db-seasons-entrants-tyre-manufacturers.csv"
        if et_path.is_file():
            with et_path.open("r", encoding="utf-8", newline="") as fp:
                for r in csv.DictReader(fp):
                    ftyr = (r.get("tyreManufacturerId") or "").strip()
                    if not ftyr:
                        continue
                    y = int(r["year"])
                    fcid = r["constructorId"]
                    feng = r["engineManufacturerId"]
                    if not self.yc_tyres[(y, fcid)]:
                        self.yc_tyres[(y, fcid)][ftyr] += 1
                    if not self.yce_tyres[(y, fcid, feng)]:
                        self.yce_tyres[(y, fcid, feng)][ftyr] += 1

        ed_path = f1db_dir / "f1db-seasons-entrants-drivers.csv"
        if ed_path.is_file():
            with ed_path.open("r", encoding="utf-8", newline="") as fp:
                for r in csv.DictReader(fp):
                    if r.get("testDriver") == "true":
                        continue
                    y = int(r["year"])
                    fcid = r["constructorId"]
                    feng = r["engineManufacturerId"]
                    did = r["driverId"]
                    if not self.yc_engs[(y, fcid)]:
                        self.yc_engs[(y, fcid)][feng] += 1
                    for b in (self.yc_drvs[(y, fcid)], self.yce_drvs[(y, fcid, feng)]):
                        _ensure_stat(b, did)

    def resolve_tire_supplier(self, year: int, cid: str, fcid: str, feng_hint: str | None) -> str:
        # Official FIA single-supplier eras
        if year >= 2011:
            return "Pirelli"
        if 2007 <= year <= 2010 or 1999 <= year <= 2000:
            return "Bridgestone"
        if 1992 <= year <= 1996:
            return "Goodyear"
        if (year, cid) in ((1952, "bmw"), (1953, "bmw"), (1961, "mbm"), (1965, "re")):
            return "Dunlop"

        cnt = self.yce_tyres.get((year, fcid, feng_hint)) if feng_hint else None
        if not cnt:
            cnt = self.yc_tyres.get((year, fcid))
        if cnt:
            tid = cnt.most_common(1)[0][0]
            brand = self.tyre_name.get(tid, tid.title())
            if brand in CANONICAL_TIRE_SUPPLIERS:
                return brand
        return infer_tire_supplier(cid, year)

    def format_engine_name(self, year: int, cid: str, cname: str, fcid: str, feng_hint: str | None) -> str:
        cname_clean = html.unescape(cname)
        if year == 2026:
            return infer_engine_supplier(cid, cname_clean, 2026)
        if (year, cid) in ((1952, "bmw"), (1953, "bmw")):
            return "BMW"
        if (year, cid) == (1961, "mbm"):
            return "Porsche"
        if (year, cid) == (1965, "re"):
            return "Alfa Romeo"

        eid = feng_hint
        if not eid:
            eng_counter = self.yc_engs.get((year, fcid))
            if eng_counter:
                eid = eng_counter.most_common(1)[0][0]
        if not eid:
            return infer_engine_supplier(cid, cname_clean, year)

        # Normalize customer rebadges and official F1 historical engine manufacturer names
        if eid == "petronas":
            return "Ferrari"
        if eid == "acer":
            return "Ferrari"
        if eid == "arrows":
            return "Hart"
        if eid == "osella":
            return "Alfa Romeo"
        if eid == "sauber":
            return "Ilmor"
        if eid == "toro-rosso":
            return "Renault"
        if eid == "bwt-mercedes":
            return "Mercedes"
        if eid == "tag-heuer":
            return "Renault"
        if eid == "playlife":
            return "Renault"
        if eid == "fondmetal":
            return "Cosworth"
        if eid == "european":
            return "Cosworth"
        if eid == "de-tomaso" and cid == "tomaso":
            return "OSCA"
        if eid == "simca-gordini":
            return "Gordini"
        if eid == "honda-rbpt":
            return "Honda RBPT"
        if eid == "rbpt":
            return "RBPT"
        if eid == "cosworth":
            return "Cosworth"
        if eid == "ford":
            return "Ford Cosworth" if 1967 <= year <= 2004 else "Ford"
        if eid == "tag-porsche":
            return "TAG Porsche"
        if eid == "mugen-honda":
            return "Mugen-Honda"
        if eid == "pratt-whitney":
            return "Pratt & Whitney"
        if eid == "serenissima":
            return "Serenissima"

        return html.unescape(self.eng_name.get(eid, eid.replace("-", " ").title()))

    def match_f1db_driver_id(self, year: int, jolpica_id: str, full_name: str, candidate_dids: set[str] | None = None) -> str | None:
        nk = _normalize_person_name(full_name)
        # Direct slug match
        slug = jolpica_id.replace("_", "-").lower()
        if slug in self.driver_name and (candidate_dids is None or slug in candidate_dids):
            return slug
        # Exact normalized name match
        matches = self.driver_norm_keys.get(nk, set())
        if candidate_dids:
            in_cand = matches & candidate_dids
            if len(in_cand) == 1:
                return next(iter(in_cand))
            if in_cand:
                return sorted(in_cand)[0]
        if len(matches) == 1:
            return next(iter(matches))
        # Match among drivers who raced in `year`
        year_cands = candidate_dids if candidate_dids is not None else {
            did for (yr, did) in self.yd_nums.keys() if yr == year
        }
        for did in year_cands:
            if _normalize_person_name(self.driver_name.get(did, "")) == nk:
                return did
        # Surname + first-initial fallback within year candidates
        parts = nk.split()
        if len(parts) >= 2:
            surname = parts[-1]
            first_ch = parts[0][0]
            surname_hits = [
                did for did in year_cands
                if _normalize_person_name(self.driver_name.get(did, "")).endswith(" " + surname)
                and _normalize_person_name(self.driver_name.get(did, "")).startswith(first_ch)
            ]
            if len(surname_hits) == 1:
                return surname_hits[0]
            surname_only = [
                did for did in year_cands
                if _normalize_person_name(self.driver_name.get(did, "")).endswith(" " + surname)
            ]
            if len(surname_only) == 1:
                return surname_only[0]
        return None

    def get_constructor_wins(self, year: int, fcid: str, feng_hint: str | None) -> int:
        if feng_hint and (year, fcid, feng_hint) in self.wins_yce:
            return len(self.wins_yce[(year, fcid, feng_hint)])
        return len(self.wins_yc.get((year, fcid), set()))

    def reconcile_season(self, year: int, raw: dict) -> None:
        constructors = list(raw.get("constructors", []))

        # 1. Merge mid-season duplicate rebrands & drop phantom 0-driver Jolpica duplicates
        merged_pts: dict[str, float] = {}
        merged_wins: dict[str, int] = {}
        filtered: list[dict] = []
        for c in constructors:
            cid = c["constructorId"]
            if (year, cid) in PHANTOM_CONSTRUCTORS_TO_DROP:
                continue
            target = DUPLICATE_CONSTRUCTORS_TO_MERGE.get((year, cid))
            if target:
                merged_pts[target] = merged_pts.get(target, 0.0) + float(c.get("constructorPoints", 0.0))
                merged_wins[target] = merged_wins.get(target, 0) + int(c.get("seasonWins", 0))
                continue
            filtered.append(c)

        for c in filtered:
            cid = c["constructorId"]
            if cid in merged_pts:
                c["constructorPoints"] = round(float(c.get("constructorPoints", 0.0)) + merged_pts[cid], 2)
                c["seasonWins"] = int(c.get("seasonWins", 0)) + merged_wins[cid]

        # Re-index championship positions cleanly after removing duplicate artifacts
        for idx, c in enumerate(filtered, start=1):
            c["championshipPosition"] = idx

        # Build lookup of existing Jolpica driverId & fullName by normalized name in this season
        existing_jolpica_by_norm: dict[str, tuple[str, str, float]] = {}
        for c in filtered:
            for dr in c.get("drivers", []):
                if "_reserve_" in dr.get("driverId", "") or "Driver #" in dr.get("fullName", ""):
                    continue
                nk = _normalize_person_name(dr.get("fullName", ""))
                if nk and nk not in existing_jolpica_by_norm:
                    existing_jolpica_by_norm[nk] = (
                        dr["driverId"],
                        html.unescape(dr["fullName"]),
                        float(dr.get("driverPoints", 0.0)),
                    )

        used_numbers: set[int] = set()
        used_driver_ids_in_season: set[str] = set()
        champion_f1db_id = self.match_f1db_driver_id(
            year,
            raw.get("worldDriversChampion", {}).get("driverId", ""),
            raw.get("worldDriversChampion", {}).get("fullName", ""),
        )
        champion_assigned_num: int | None = None

        def allocate_car_number(f1db_did: str | None, team_nums: Counter | None, is_champion: bool = False) -> int:
            ordered_candidates: list[int] = []
            if team_nums:
                for num, _ in sorted(team_nums.items(), key=lambda kv: (-kv[1], kv[0])):
                    if num not in ordered_candidates:
                        ordered_candidates.append(num)
            if f1db_did and (year, f1db_did) in self.yd_nums:
                for num, _ in sorted(self.yd_nums[(year, f1db_did)].items(), key=lambda kv: (-kv[1], kv[0])):
                    if num not in ordered_candidates:
                        ordered_candidates.append(num)
            for num in ordered_candidates:
                if num >= 0 and num not in used_numbers:
                    used_numbers.add(num)
                    return num
            # Fallback strictly unused number (never steal #1 for a non-champion)
            fallback = 2
            while fallback in used_numbers:
                fallback += 1
            used_numbers.add(fallback)
            return fallback

        for c in filtered:
            cid = c["constructorId"]
            c["constructorName"] = html.unescape(c["constructorName"])
            fcid, feng_hint = map_constructor_to_f1db(year, cid)

            # Fix engineSupplier and tireSupplier from F1DB (zero non-factory teams repeating own name; 9 canonical tire brands)
            c["engineSupplier"] = self.format_engine_name(year, cid, c["constructorName"], fcid, feng_hint)
            c["tireSupplier"] = self.resolve_tire_supplier(year, cid, fcid, feng_hint)

            # Fix 1950-1957 constructor seasonWins directly from F1DB distinct race wins
            if year <= 1957:
                c["seasonWins"] = self.get_constructor_wins(year, fcid, feng_hint)

            # Select real drivers from F1DB for this (year, constructor[, engine])
            stats_map = self.yce_drvs.get((year, fcid, feng_hint)) if feng_hint else None
            if not stats_map:
                stats_map = self.yc_drvs.get((year, fcid))

            # Separate real existing drivers (excluding placeholders)
            existing_real = [
                dr for dr in c.get("drivers", [])
                if "_reserve_" not in dr.get("driverId", "") and "Driver #" not in dr.get("fullName", "")
            ]

            new_drivers: list[dict] = []
            if stats_map:
                # Rank drivers who genuinely raced for this constructor in `year`:
                # Prioritize primary full-season drivers (race starts & points with this team),
                # preferring drivers not yet assigned to a higher-ranked constructor in this year.
                def _drv_sort_key(item: tuple[str, dict]) -> tuple:
                    did, st = item
                    already_used = 1 if did in used_driver_ids_in_season else 0
                    # Primary full-season criteria: race starts & points scored for THIS team
                    return (
                        already_used,
                        -st["race_pts"],
                        -st["starts"],
                        -st["qual"],
                        st["first_round"],
                        did,
                    )

                ranked = sorted(stats_map.items(), key=_drv_sort_key)
                # Prefer up to 2 unused drivers; if only 1 unused exists, keep 1 (only reuse if team has 0 unused drivers)
                unused_ranked = [item for item in ranked if item[0] not in used_driver_ids_in_season]
                if unused_ranked:
                    chosen = unused_ranked[:2]
                else:
                    chosen = ranked[:1]

                for did, st in chosen:
                    used_driver_ids_in_season.add(did)
                    f1db_full = self.driver_name.get(did, did.replace("-", " ").title())
                    nk = _normalize_person_name(f1db_full)
                    if nk in existing_jolpica_by_norm:
                        out_did, out_name, existing_pts = existing_jolpica_by_norm[nk]
                    else:
                        out_did = did.replace("-", "_")
                        out_name = f1db_full
                        existing_pts = st["race_pts"]

                    # Official championship points from F1DB driver standings (includes Sprint points)
                    pts = self.final_driver_pts.get((year, did), max(existing_pts, st["race_pts"]))
                    car_num = allocate_car_number(did, st["nums"], is_champion=(did == champion_f1db_id))
                    if did == champion_f1db_id and champion_assigned_num is None:
                        champion_assigned_num = car_num

                    new_drivers.append({
                        "driverId": out_did,
                        "fullName": out_name,
                        "carNumber": car_num,
                        "driverPoints": round(float(pts), 2),
                    })
            else:
                # Edge cases not in F1DB constructor table (1952/1953 bmw, 1961 mbm, 1965 re):
                # Keep ONLY real existing drivers (1 or 2), resolving their real annual race numbers via F1DB driver index!
                for dr in existing_real[:2]:
                    f1db_did = self.match_f1db_driver_id(year, dr["driverId"], dr["fullName"])
                    car_num = allocate_car_number(f1db_did, None)
                    new_drivers.append({
                        "driverId": dr["driverId"],
                        "fullName": html.unescape(dr["fullName"]),
                        "carNumber": car_num,
                        "driverPoints": round(float(dr.get("driverPoints", 0.0)), 2),
                    })

            c["drivers"] = new_drivers

        raw["constructors"] = filtered
        raw["totalConstructors"] = len(filtered)

        # Synchronize worldDriversChampion.permanentNumber to champion's real car number in THIS season
        wdc = raw.get("worldDriversChampion")
        if isinstance(wdc, dict):
            if champion_assigned_num is not None:
                wdc["permanentNumber"] = champion_assigned_num
            elif champion_f1db_id and (year, champion_f1db_id) in self.yd_nums:
                wdc["permanentNumber"] = self.yd_nums[(year, champion_f1db_id)].most_common(1)[0][0]

        # Synchronize worldConstructorsChampion points/name with P1 constructor
        if filtered and isinstance(raw.get("worldConstructorsChampion"), dict):
            raw["worldConstructorsChampion"]["constructorId"] = filtered[0]["constructorId"]
            raw["worldConstructorsChampion"]["constructorName"] = filtered[0]["constructorName"]
            raw["worldConstructorsChampion"]["points"] = filtered[0]["constructorPoints"]


def compute_base_annual_regulation_spec(year: int) -> dict:
    if year <= 1957:
        era_idx, era_id, archetype = 0, "era_01_1950_1957", "FrontEngineCigar_1950s"
        min_kg, wb = 710.0 - (year - 1950) * 8.0, 2.50 - (year - 1950) * 0.015
        cyl, rpm, kw = (8 if year <= 1955 else 6), 8500 + (year - 1950) * 110, 295 + (year - 1950) * 3.5
        cl_s, cd_s, porp = 1.0, 1.0 - (year - 1950) * 0.006, 0.0
    elif year <= 1967:
        era_idx, era_id, archetype = 1, "era_02_1958_1967", "RearEngineMonocoque_1960s"
        is_3l = year >= 1966
        min_kg = 450.0 if 1961 <= year <= 1965 else (500.0 if is_3l else 530.0)
        wb = 2.34 + (0.09 if is_3l else 0.0)
        cyl, rpm, kw = 8, (10600 if is_3l else 10200), (155 if 1961 <= year <= 1965 else (305 if is_3l else 210))
        cl_s, cd_s, porp = 1.0, (1.0 if is_3l else 0.96), 0.0
    elif year <= 1976:
        era_idx, era_id = 2, "era_03_1968_1976"
        archetype = "HighStrutWings_1968" if year <= 1969 else "WedgeSlickWings_1970s"
        min_kg, wb = 530.0 + (year - 1968) * 5.5, 2.52 + (year - 1968) * 0.012
        cyl, rpm, kw = (12 if year >= 1974 else 8), 10800 + (year - 1968) * 180, 325 + (year - 1968) * 6.0
        cl_s, cd_s, porp = 0.82 + (year - 1968) * 0.03, 0.96 + (year - 1968) * 0.01, 0.0
    elif year <= 1982:
        era_idx, era_id, archetype = 3, "era_04_1977_1982", "VenturiSlidingSkirts_1978"
        min_kg, wb = 575.0 + (year - 1977) * 2.0, 2.72 + (year - 1977) * 0.015
        cyl, rpm, kw = (6 if year >= 1981 else 8), (11500 if year >= 1981 else 11100), 365 + (year - 1977) * 14.0
        cl_s, cd_s, porp = (1.08 if year in (1979, 1980, 1982) else 0.95), 1.0, 0.14
    elif year <= 1988:
        era_idx, era_id, archetype = 4, "era_05_1983_1988", "FlatBottomTwinTurbo_1986"
        min_kg, wb = 540.0, 2.82 + (year - 1983) * 0.012
        peak_kw = {1983: 620, 1984: 680, 1985: 760, 1986: 940, 1987: 735, 1988: 515}[year]
        cyl, rpm, kw = 6, 11800 + (year - 1983) * 180, peak_kw
        cl_s, cd_s, porp = 0.92 + (year - 1983) * 0.025, 1.0, 0.08
    elif year <= 1993:
        era_idx, era_id, archetype = 5, "era_06_1989_1993", "ActiveSuspensionV10V12_1992"
        min_kg, wb = 505.0, 2.89 + (year - 1989) * 0.015
        cyl, rpm, kw = (10 if year >= 1991 else 12), 13200 + (year - 1989) * 320, 505 + (year - 1989) * 16.0
        cl_s, cd_s, porp = 0.94 + (year - 1989) * 0.022, 0.99, 0.05
    elif year <= 1997:
        era_idx, era_id, archetype = 6, "era_07_1994_1997", "SteppedFloorHighNose_1996"
        min_kg, wb = (515.0 if year == 1994 else 595.0), 2.94 + (year - 1994) * 0.015
        cyl, rpm, kw = 10, 14500 + (year - 1994) * 550, (535 if year == 1995 else 560 + (year - 1994) * 8)
        cl_s, cd_s, porp = 0.95 + (year - 1994) * 0.02, 1.0, 0.06
    elif year <= 2008:
        era_idx, era_id = 7, "era_08_1998_2008"
        is_v8 = year >= 2006
        archetype = "GroovedV8AeroAppendages_2008" if is_v8 else "GroovedV10NeedleNose_2004"
        min_kg, wb = (600.0 if year <= 2004 else 605.0), 3.05 + (year - 1998) * 0.008
        cyl = 8 if is_v8 else 10
        rpm = 19000 if is_v8 else (17400 + min(2000, (year - 1998) * 300))
        kw = 565 if is_v8 else (590 + (year - 1998) * 16.0)
        cl_s = 1.075 if year == 2004 else (0.935 if year == 2005 else (1.035 if year == 2008 else 0.98))
        cd_s, porp = (0.98 if year == 2004 else 1.01), 0.05
    elif year <= 2013:
        era_idx, era_id, archetype = 8, "era_09_2009_2013", "HighNarrowRearWingKers_2013"
        min_kg = 605.0 if year == 2009 else (620.0 if year == 2010 else 642.0)
        wb = 3.12 + (year - 2009) * 0.015
        cyl, rpm, kw = 8, 18000, 560 + (60 if year != 2010 else 0)
        cl_s, cd_s, porp = (1.05 if year in (2011, 2013) else 0.97), 1.0, 0.06
    elif year <= 2021:
        era_idx, era_id = 9, "era_10_2014_2021"
        wide_17 = year >= 2017
        archetype = "WideHybridHalo_2020" if year >= 2018 else ("WideHybridSharkFin_2017" if wide_17 else "NarrowV6Hybrid_2014")
        min_kg, wb = 691.0 + (year - 2014) * 8.5, (3.68 if wide_17 else 3.45)
        cyl, rpm, kw = 6, 12500, 650 + (year - 2014) * 14.0
        cl_s = 0.82 if not wide_17 else (1.06 if year == 2020 else (0.97 if year == 2021 else 1.01))
        cd_s, porp = (1.0 if wide_17 else 0.91), 0.08
    elif year <= 2025:
        era_idx, era_id, archetype = 10, "era_11_2022_2025", "ModernVenturi18Inch_2022_2025"
        min_kg, wb = {2022: 798.0, 2023: 798.0, 2024: 798.0, 2025: 800.0}[year], 3.60
        cyl, rpm, kw = 6, 12800, 745 + (year - 2022) * 5.0
        porp = {2022: 0.96, 2023: 0.62, 2024: 0.42, 2025: 0.24}[year]
        cl_s = {2022: 0.96, 2023: 1.01, 2024: 1.04, 2025: 1.065}[year]
        cd_s = {2022: 1.01, 2023: 0.99, 2024: 0.98, 2025: 0.97}[year]
    else:
        era_idx, era_id, archetype = 11, "era_12_2026_active_aero", "ActiveAeroXZCompact_2026"
        min_kg, wb = 768.0, 3.40
        cyl, rpm, kw = 6, 12600, 750.0
        cl_s, cd_s, porp = 1.0, 1.0, 0.08

    return {
        "baseEraIndex": era_idx,
        "baseEraId": era_id,
        "chassis3DArchetype": archetype,
        "minWeightKg": round(min_kg, 1),
        "wheelbaseM": round(wb, 3),
        "wheelRimInches": 18 if year >= 2022 else 13,
        "tireGrooves": 4 if 1998 <= year <= 2008 else 0,
        "hasHalo": year >= 2018,
        "hasActiveSuspension": 1992 <= year <= 1993,
        "hasRefueling": 1994 <= year <= 2009,
        "hasKers": 2009 <= year <= 2013 and year != 2010,
        "hasDrs": 2011 <= year <= 2025,
        "has2026ActiveAeroXZ": year == 2026,
        "engineCylinders": cyl,
        "maxRpm": int(rpm),
        "combinedPeakPowerKw": round(kw, 1),
        "annualAeroClMultiplier": round(cl_s, 4),
        "annualAeroCdMultiplier": round(cd_s, 4),
        "annualPorpoisingSensitivity": round(porp, 3),
    }


def map_3d_track_profile(circuit_id: str) -> str:
    cid = circuit_id.lower()
    if cid in ("monaco", "marina_bay", "baku", "jeddah", "madring", "vegas", "las_vegas", "caesars_palace",
               "detroit", "phoenix", "long_beach", "adelaide", "montjuic", "boavista", "pedralbes", "valencia"):
        return "monte_carlo_1_1"
    if cid in ("monza", "spa", "silverstone", "red_bull_ring", "oesterreichring", "villeneuve", "hockenheimring",
               "reims", "avus", "pescara", "bahrain", "shanghai", "zeltweg"):
        return "brianza_1_1"
    return "interlagos_1_1"


def normalize_team_name(cid: str, raw_name: str, year: int) -> tuple[str, str]:
    if year >= 2025 and cid == "rb":
        return ("racing_bulls", "Racing Bulls")
    if year == 2026:
        mapping_2026 = {
            "mercedes": ("mercedes", "Mercedes"),
            "ferrari": ("ferrari", "Ferrari"),
            "mclaren": ("mclaren", "McLaren"),
            "red_bull": ("red_bull", "Red Bull"),
            "rb": ("racing_bulls", "Racing Bulls"),
            "racing_bulls": ("racing_bulls", "Racing Bulls"),
            "alpine": ("alpine", "Alpine"),
            "aston_martin": ("aston_martin", "Aston Martin"),
            "haas": ("haas", "Haas"),
            "williams": ("williams", "Williams"),
            "cadillac": ("cadillac", "Cadillac"),
            "audi": ("audi", "Audi"),
        }
        if cid in mapping_2026:
            return mapping_2026[cid]
    return (cid, raw_name.replace(" F1 Team", "").strip())


def fetch_all_races_bulk() -> dict[int, list[dict]]:
    by_year: dict[int, list[dict]] = {}
    offset = 0
    while True:
        page = fetch_json(f"{API_BASE}/races.json?limit=100&offset={offset}")
        mr = page.get("MRData", {})
        total = int(mr.get("total", "0") or 0)
        races = mr.get("RaceTable", {}).get("Races", [])
        if not races:
            break
        for r in races:
            by_year.setdefault(int(r["season"]), []).append(r)
        offset += len(races)
        if offset >= total:
            break
    return by_year


def fetch_season_from_jolpica_api(year: int, races_raw: list[dict]) -> dict:
    drivers_data = fetch_json(f"{API_BASE}/{year}/driverStandings.json?limit=150")
    constructors_data = fetch_json(f"{API_BASE}/{year}/constructorStandings.json?limit=100") if year >= 1958 else {}

    d_lists = drivers_data.get("MRData", {}).get("StandingsTable", {}).get("StandingsLists", [])
    d_standings = d_lists[0].get("DriverStandings", []) if d_lists else []
    c_lists = constructors_data.get("MRData", {}).get("StandingsTable", {}).get("StandingsLists", []) if year >= 1958 else []
    c_standings = c_lists[0].get("ConstructorStandings", []) if c_lists else []

    team_drivers: dict[str, list[dict]] = {}
    agg_team_points: dict[str, float] = {}
    agg_team_names: dict[str, str] = {}
    wdc_info = {
        "driverId": "unknown", "fullName": "Unknown Champion", "constructorId": "unknown",
        "constructorName": "Unknown", "permanentNumber": 1, "points": 0.0,
    }

    for idx, ds in enumerate(d_standings):
        drv = ds.get("Driver", {})
        d_id = drv.get("driverId", f"drv_{idx}")
        full_name = f"{drv.get('givenName', '')} {drv.get('familyName', '')}".strip()
        perm_raw = drv.get("permanentNumber")
        perm_num = int(perm_raw) if (perm_raw and str(perm_raw).isdigit()) else ((idx * 2 + 2) % 98 + 1)
        pts = float(ds.get("points", "0") or 0.0)
        c_arr = ds.get("Constructors", [])
        primary_c = next(
            (ci for ci in c_arr if not (year <= 1960 and ci.get("constructorId", "").lower() in INDY500_ONLY_CONSTRUCTORS)),
            c_arr[0] if c_arr else None,
        )
        if primary_c:
            raw_cid = primary_c.get("constructorId", "privateer")
            norm_cid, norm_cname = normalize_team_name(raw_cid, primary_c.get("name", raw_cid), year)
            if idx == 0:
                wdc_info = {
                    "driverId": d_id, "fullName": full_name, "constructorId": norm_cid,
                    "constructorName": norm_cname, "permanentNumber": perm_num, "points": pts,
                }
            if year <= 1960 and raw_cid.lower() in INDY500_ONLY_CONSTRUCTORS:
                continue
            agg_team_names[norm_cid] = norm_cname
            agg_team_points[norm_cid] = agg_team_points.get(norm_cid, 0.0) + pts
            if len(team_drivers.setdefault(norm_cid, [])) < 2:
                team_drivers[norm_cid].append({
                    "driverId": d_id, "fullName": full_name, "carNumber": perm_num, "driverPoints": pts,
                })

    raw_teams = []
    if c_standings:
        for cs in c_standings:
            c_obj = cs.get("Constructor", {})
            raw_cid = c_obj.get("constructorId", "")
            if year <= 1960 and raw_cid.lower() in INDY500_ONLY_CONSTRUCTORS:
                continue
            norm_cid, norm_cname = normalize_team_name(raw_cid, c_obj.get("name", raw_cid), year)
            raw_teams.append((norm_cid, norm_cname, float(cs.get("points", "0") or 0.0), int(cs.get("wins", "0") or 0)))
    else:
        for norm_cid, pts in sorted(agg_team_points.items(), key=lambda kv: kv[1], reverse=True)[:12]:
            raw_teams.append((norm_cid, agg_team_names[norm_cid], pts, 0))

    max_pts = max((t[2] for t in raw_teams), default=1.0) or 1.0
    constructors_out = []
    for pos_idx, (cid, cname, pts, wins) in enumerate(raw_teams, start=1):
        ratio = max(0.0, min(1.0, pts / max_pts))
        perf_idx = round(0.885 + 0.115 * (ratio ** 0.72), 5)
        rookie_wt = round((1.045 - perf_idx) ** 2.25 * 100.0, 4)
        pri, sec, acc = TEAM_COLORS.get(cid, (0x2A4B7C, 0xF0F2F5, 0xD97706))
        drvs = list(team_drivers.get(cid, []))
        gift_spec = build_merit_gift_car(cid, year)
        constructors_out.append({
            "championshipPosition": pos_idx,
            "constructorId": cid,
            "constructorName": html.unescape(cname),
            "engineSupplier": infer_engine_supplier(cid, cname, year),
            "chassisCode": f"{cname.split()[0].upper()[:4]}-{str(year)[2:]}",
            "constructorPoints": pts,
            "seasonWins": wins,
            "proportionalPerformanceIndex": perf_idx,
            "rookieOfferProbabilityWeight": rookie_wt,
            "primaryLiveryHex": pri,
            "secondaryLiveryHex": sec,
            "accentLiveryHex": acc,
            "drivers": drvs,
            "meritGiftCar": gift_spec,
        })

    wcc_info = {
        "constructorId": constructors_out[0]["constructorId"] if constructors_out else wdc_info["constructorId"],
        "constructorName": constructors_out[0]["constructorName"] if constructors_out else wdc_info["constructorName"],
        "points": constructors_out[0]["constructorPoints"] if constructors_out else wdc_info["points"],
    }

    calendar_out = []
    for r in races_raw:
        r_num = int(r.get("round", len(calendar_out) + 1))
        circ = r.get("Circuit", {})
        c_id = circ.get("circuitId", f"circuit_{r_num}")
        loc = circ.get("Location", {})
        calendar_out.append({
            "round": r_num,
            "gpId": f"{year}_r{r_num:02d}_{c_id}",
            "officialRaceName": r.get("raceName", f"Round {r_num}"),
            "circuitId": c_id,
            "circuitName": circ.get("circuitName", c_id),
            "locality": loc.get("locality", ""),
            "country": loc.get("country", ""),
            "dateIso": r.get("date", f"{year}-06-01"),
            "mapped3DTrackProfileId": map_3d_track_profile(c_id),
            "target3DTrackAssetId": c_id,
        })

    return {
        "seasonYear": year,
        "totalRounds": len(calendar_out),
        "totalConstructors": len(constructors_out),
        "annualRegulationSpec": compute_base_annual_regulation_spec(year),
        "worldDriversChampion": wdc_info,
        "worldConstructorsChampion": wcc_info,
        "constructors": constructors_out,
        "calendar": calendar_out,
    }


def load_raw_season_with_fallback(
    year: int,
    cache_dir: Path,
    refresh_api: bool,
    bulk_races_holder: dict[str, dict[int, list[dict]]],
) -> dict:
    # 1. Explicit / configured cache directory (supports either <cache_dir>/<year>.json or <cache_dir>/seasons/<year>.json)
    for candidate in (cache_dir / f"{year}.json", cache_dir / "seasons" / f"{year}.json"):
        if not refresh_api and candidate.is_file():
            with candidate.open("r", encoding="utf-8") as fp:
                cached = json.load(fp)
            if "calendar" not in cached:
                cal_cache = cache_dir / "calendars" / f"{year}.json"
                if cal_cache.is_file():
                    with cal_cache.open("r", encoding="utf-8") as cfp:
                        cached["calendar"] = json.load(cfp).get("rounds", [])
            if cached.get("calendar"):
                return cached

    # 2. Existing repository data/seasons/{year}.json + data/calendars/{year}.json (offline deterministic re-calibration)
    repo_season = SEASONS_OUT_DIR / f"{year}.json"
    repo_cal = CALENDARS_OUT_DIR / f"{year}.json"
    if not refresh_api and repo_season.is_file() and repo_cal.is_file():
        with repo_season.open("r", encoding="utf-8") as sfp, repo_cal.open("r", encoding="utf-8") as cfp:
            s_doc = json.load(sfp)
            c_doc = json.load(cfp)
        s_doc["calendar"] = c_doc.get("rounds", [])
        return s_doc

    # 3. Live Jolpica-F1 API fetch + local cache write
    if "races" not in bulk_races_holder:
        print("Fetching historical Grand Prix index from Jolpica-F1 API...")
        bulk_races_holder["races"] = fetch_all_races_bulk()

    fetched = fetch_season_from_jolpica_api(year, bulk_races_holder["races"].get(year, []))
    cache_seasons_dir = cache_dir / "seasons"
    cache_seasons_dir.mkdir(parents=True, exist_ok=True)
    with (cache_seasons_dir / f"{year}.json").open("w", encoding="utf-8") as fp:
        json.dump(fetched, fp, indent=2, ensure_ascii=False)
    return fetched


def build_monthly_probabilities(
    base_prob: float,
    lat: float,
    disabled: bool,
    max_monthly_cap: float | None = None,
) -> dict[str, float]:
    if disabled or base_prob <= 0.001:
        return {str(m): 0.0 for m in range(1, 13)}
    out: dict[str, float] = {}
    southern = lat < -5.0
    cap = max_monthly_cap if max_monthly_cap is not None else 0.85
    for m in range(1, 13):
        if southern:
            seasonal = 1.15 if m in (10, 11, 12, 1, 2, 3) else 0.72
        elif abs(lat) < 12.0:
            seasonal = 1.12 if m in (3, 4, 9, 10, 11) else 0.88
        else:
            seasonal = 1.12 if m in (4, 5, 9, 10, 11) else 0.88
        out[str(m)] = round(min(cap, max(0.0, base_prob * seasonal)), 4)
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
                "zone": "tropical_brazil", "altitude_m": 5 if "jacarepagua" in cid else 765,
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
                "zone": "temperate_continental", "altitude_m": 140,
                "ambient_c": 23.5, "track_dry_c": 36.0, "humidity": 0.60,
                "peak_rain_mm_h": 48.0, "drainage_per_s": 0.0090, "ponding_factor": 3.6,
                "base_rain_prob": 0.210, "drizzle_share": 0.60, "rain_disabled": False,
            }

    base_prob = float(preset["base_rain_prob"])
    disabled = bool(preset["rain_disabled"])
    drizzle_share = float(preset["drizzle_share"])
    max_cap = preset.get("max_monthly_cap")
    monthly = build_monthly_probabilities(base_prob, lat, disabled, max_cap)

    return {
        "circuit_id": cid,
        "circuit_name": meta.get("circuitName", cid),
        "locality": meta.get("locality", ""),
        "country": meta.get("country", ""),
        "climate_zone": preset["zone"],
        "calibration": "historical_geographic_meteorology_v2",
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


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Generate F1Sim 1950-2026 historical seasons, calendars, and calibrated climates (Windows & Linux)."
    )
    parser.add_argument(
        "--cache-dir",
        default=None,
        help="Optional Jolpica cache directory (fallback: F1SIM_JOLPICA_CACHE_DIR -> ./build/.cache/jolpica -> Jolpica-F1 API).",
    )
    parser.add_argument(
        "--f1db-dir",
        default=None,
        help="Optional F1DB CSV directory (fallback: F1SIM_F1DB_DIR -> <cache-dir>/f1db -> auto-download F1DB release zip).",
    )
    parser.add_argument(
        "--refresh-api",
        action="store_true",
        help="Force fresh HTTP fetch from Jolpica-F1 API ignoring local cached JSON files.",
    )
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> None:
    args = parse_args(argv)
    cache_dir = resolve_cache_dir(args.cache_dir)
    f1db_dir = resolve_f1db_dir(args.f1db_dir, cache_dir)
    f1db_index = F1DbHistoricalIndex(f1db_dir) if f1db_dir is not None else None

    SEASONS_OUT_DIR.mkdir(parents=True, exist_ok=True)
    CALENDARS_OUT_DIR.mkdir(parents=True, exist_ok=True)

    circuits_meta = load_or_fetch_circuits_metadata(cache_dir, args.refresh_api)
    seen_circuits: dict[str, dict] = {}
    bulk_races_holder: dict[str, dict[int, list[dict]]] = {}

    for year in range(1950, 2027):
        raw = load_raw_season_with_fallback(year, cache_dir, args.refresh_api, bulk_races_holder)

        if f1db_index is not None:
            f1db_index.reconcile_season(year, raw)

        constructors = raw["constructors"]
        leader_pts = max((float(c["constructorPoints"]) for c in constructors), default=1.0) or 1.0

        enriched_constructors = []
        for c in constructors:
            pts = float(c["constructorPoints"])
            ratio = max(0.0, min(1.0, pts / leader_pts))
            perf_idx = round(0.885 + 0.115 * (ratio ** 0.72), 5)
            rookie_wt = round((1.045 - perf_idx) ** 2.25 * 100.0, 4)
            cid = c["constructorId"]
            tire_supplier = c.get("tireSupplier")
            if tire_supplier not in CANONICAL_TIRE_SUPPLIERS:
                tire_supplier = infer_tire_supplier(cid, year)
            heat_scale, fr_bias, cool_eff = compute_team_tire_thermal_profile(year, cid, perf_idx, tire_supplier)
            c_copy = {
                "championshipPosition": c["championshipPosition"],
                "constructorId": cid,
                "constructorName": c["constructorName"],
                "engineSupplier": c["engineSupplier"],
                "tireSupplier": tire_supplier,
                "tireHeatGenerationScale": heat_scale,
                "frontRearThermalBias": fr_bias,
                "tireCoolingDuctEfficiency": cool_eff,
                "chassisCode": c["chassisCode"],
                "constructorPoints": c["constructorPoints"],
                "seasonWins": c["seasonWins"],
                "proportionalPerformanceIndex": perf_idx,
                "performanceDeficitToLeaderPct": round((1.0 - perf_idx) * 100.0, 3),
                "rookieOfferProbabilityWeight": rookie_wt,
                "primaryLiveryHex": c["primaryLiveryHex"],
                "secondaryLiveryHex": c["secondaryLiveryHex"],
                "accentLiveryHex": c["accentLiveryHex"],
                "drivers": c["drivers"],
                "meritGiftCar": build_merit_gift_car(cid, year),
            }
            enriched_constructors.append(c_copy)

        if year == 2026:
            source_calendar = [
                {
                    **entry,
                    "gpId": f"2026_r{entry['round']:02d}_{entry['circuitId']}",
                    "mapped3DTrackProfileId": map_3d_track_profile(entry["circuitId"]),
                }
                for entry in OFFICIAL_FIA_2026_CALENDAR
            ]
        else:
            source_calendar = raw["calendar"]

        cal_rounds = []
        for r in source_calendar:
            cid = r["circuitId"]
            date_iso = r["dateIso"]
            month = int(date_iso.split("-")[1]) if "-" in date_iso else 6
            cmeta = dict(circuits_meta.get(cid, {
                "circuitName": r["circuitName"],
                "locality": r["locality"],
                "country": r["country"],
                "lat": float(r.get("latitudeDeg", 0.0)),
                "long": float(r.get("longitudeDeg", 0.0)),
            }))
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
                "mapped3DTrackProfileId": r.get("mapped3DTrackProfileId") or map_3d_track_profile(cid),
                "target3DTrackAssetId": cid,
            })

        calendar_doc = {
            "seasonYear": year,
            "dataSource": (
                "Official FIA 2026 Formula One World Championship Calendar (24 Rounds)"
                if year == 2026
                else "Jolpica-F1 & F1DB Historical World Championship Database"
            ),
            "totalRounds": len(cal_rounds),
            "rounds": cal_rounds,
        }
        with (CALENDARS_OUT_DIR / f"{year}.json").open("w", encoding="utf-8") as fp:
            json.dump(calendar_doc, fp, indent=2, ensure_ascii=False)

        season_doc = {
            "seasonYear": year,
            "dataSource": "Jolpica-F1 & F1DB Historical World Championship Database",
            "calendarRef": f"data/calendars/{year}.json",
            "totalRounds": len(cal_rounds),
            "totalConstructors": len(enriched_constructors),
            "annualRegulationSpec": enrich_annual_spec(year, raw["annualRegulationSpec"]),
            "worldDriversChampion": raw["worldDriversChampion"],
            "worldConstructorsChampion": raw["worldConstructorsChampion"],
            "constructors": enriched_constructors,
        }
        with (SEASONS_OUT_DIR / f"{year}.json").open("w", encoding="utf-8") as fp:
            json.dump(season_doc, fp, indent=2, ensure_ascii=False)

    circuits_climates: dict[str, dict] = {}
    for cid in sorted(seen_circuits.keys()):
        circuits_climates[cid] = infer_climate_entry(cid, seen_circuits[cid])

    # Explicit aliases (1:1 track profiles + Caesars Palace canonical alias)
    if "las_vegas" in circuits_climates:
        circuits_climates["caesars_palace"] = dict(
            circuits_climates["las_vegas"],
            circuit_id="caesars_palace",
            circuit_name="Caesars Palace Grand Prix Circuit",
        )
    circuits_climates["brianza_1_1"] = dict(circuits_climates["monza"], circuit_id="brianza_1_1")
    circuits_climates["interlagos_1_1"] = dict(circuits_climates["interlagos"], circuit_id="interlagos_1_1")
    circuits_climates["monte_carlo_1_1"] = dict(circuits_climates["monaco"], circuit_id="monte_carlo_1_1")

    climates_doc = {
        "schema_version": "1.1.0",
        "total_circuits": len(seen_circuits),
        "circuits": circuits_climates,
    }
    with CLIMATES_OUT_PATH.open("w", encoding="utf-8") as fp:
        json.dump(climates_doc, fp, indent=2, ensure_ascii=False)

    print(
        f"HISTORICAL DB READY (cache={cache_dir}, f1db={f1db_dir}): 77 seasons in {SEASONS_OUT_DIR}, "
        f"77 calendars in {CALENDARS_OUT_DIR}, "
        f"{len(seen_circuits)} historical circuits (+aliases) in {CLIMATES_OUT_PATH}."
    )


if __name__ == "__main__":
    main()
