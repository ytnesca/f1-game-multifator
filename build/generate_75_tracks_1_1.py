#!/usr/bin/env python3
"""
Generator for all 75 missing 1:1 F1 tracks (data/tracks/{circuitId}_1_1.json)
completing the 78/78 unique circuits present across data/calendars/1950.json..2026.json
while leaving brianza_1_1.json (monza), interlagos_1_1.json (interlagos), and
monte_carlo_1_1.json (monaco) 100% untouched.

Geometry sources (real surveyed GPS / vector centerlines):
  - 37 circuits (all 21 remaining 2026 circuits + 16 top classics): bacinger/f1-circuits GeoJSON
  - 1 circuit (brands_hatch): TUMFTM/racetrack-database surveyed centerline CSV
  - 37 historical circuits: MisterSix2295/f1-circuits-svg closed centerline SVGs

Every generated track is verified with an exact Catmull-Rom compiler matching
src/F1SimCore.Physics/Track/TrackSpline1To1.cs (sub=64, sampleStepM=1.25m) to guarantee:
  - >= 16 control nodes in closed loop (typically 28-56 curvature-adaptive nodes)
  - Compiled spline length within +-1% of officialLengthMeters
  - Zero 2D self-intersections (except Suzuka figure-8 overpass with |dY| >= 5.5m)
  - Authentic altitude, ambient/track temps from data/climates.json, real elevation Y,
    banking, kerbs, runoff, braking zones (300/200/150/100/50m), DRS/Mode-X zones, and pit lane.
"""

from __future__ import annotations

import argparse
import csv
import json
import math
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = ROOT / "data"
TRACKS_DIR = DATA_DIR / "tracks"
CALENDARS_DIR = DATA_DIR / "calendars"
CLIMATES_PATH = DATA_DIR / "climates.json"

EXISTING_INTACT_CIDS = {"monza", "interlagos", "monaco"}
PROTECTED_FILES = {"brianza_1_1.json", "interlagos_1_1.json", "monte_carlo_1_1.json"}

# --------------------------------------------------------------------------------------
# Geometry source mappings (37 GeoJSON + 1 TUMFTM + 37 SVG = 75 missing circuits)
# --------------------------------------------------------------------------------------
GEOJSON_MAP: dict[str, str] = {
    "yas_marina": "ae-2009.geojson",
    "galvez": "ar-1952.geojson",
    "red_bull_ring": "at-1969.geojson",
    "albert_park": "au-1953.geojson",
    "baku": "az-2016.geojson",
    "spa": "be-1925.geojson",
    "bahrain": "bh-2002.geojson",
    "jacarepagua": "br-1977.geojson",
    "villeneuve": "ca-1978.geojson",
    "shanghai": "cn-2004.geojson",
    "nurburgring": "de-1927.geojson",
    "hockenheimring": "de-1932.geojson",
    "catalunya": "es-1991.geojson",
    "madring": "es-2026.geojson",
    "magny_cours": "fr-1960.geojson",
    "ricard": "fr-1969.geojson",
    "silverstone": "gb-1948.geojson",
    "hungaroring": "hu-1986.geojson",
    "mugello": "it-1914.geojson",
    "imola": "it-1953.geojson",
    "suzuka": "jp-1962.geojson",
    "rodriguez": "mx-1962.geojson",
    "sepang": "my-1999.geojson",
    "zandvoort": "nl-1948.geojson",
    "estoril": "pt-1972.geojson",
    "portimao": "pt-2008.geojson",
    "losail": "qa-2004.geojson",
    "sochi": "ru-2014.geojson",
    "jeddah": "sa-2021.geojson",
    "marina_bay": "sg-2008.geojson",
    "istanbul": "tr-2005.geojson",
    "indianapolis": "us-1909.geojson",
    "watkins_glen": "us-1956.geojson",
    "americas": "us-2012.geojson",
    "miami": "us-2022.geojson",
    "vegas": "us-2023.geojson",
    "kyalami": "za-1961.geojson",
}

TUMFTM_MAP: dict[str, str] = {
    "brands_hatch": "BrandsHatch.csv",
}

SVG_MAP: dict[str, str] = {
    "adelaide": "adelaide-1.svg",
    "ain-diab": "ain-diab-1.svg",
    "aintree": "aintree-1.svg",
    "anderstorp": "anderstorp-1.svg",
    "avus": "avus-1.svg",
    "boavista": "porto-1.svg",
    "bremgarten": "bremgarten-1.svg",
    "buddh": "buddh-1.svg",
    "charade": "clermont-ferrand-1.svg",
    "dallas": "dallas-1.svg",
    "detroit": "detroit-2.svg",
    "dijon": "dijon-2.svg",
    "donington": "donington-1.svg",
    "essarts": "rouen-2.svg",
    "fuji": "fuji-2.svg",
    "george": "east-london-1.svg",
    "jarama": "jarama-2.svg",
    "jerez": "jerez-2.svg",
    "las_vegas": "caesars-palace-1.svg",
    "lemans": "bugatti-1.svg",
    "long_beach": "long-beach-3.svg",
    "monsanto": "monsanto-1.svg",
    "montjuic": "montjuic-1.svg",
    "mosport": "mosport-1.svg",
    "nivelles": "nivelles-1.svg",
    "okayama": "aida-1.svg",
    "pedralbes": "pedralbes-1.svg",
    "pescara": "pescara-1.svg",
    "phoenix": "phoenix-2.svg",
    "reims": "reims-2.svg",
    "riverside": "riverside-1.svg",
    "sebring": "sebring-1.svg",
    "tremblant": "mont-tremblant-1.svg",
    "valencia": "valencia-1.svg",
    "yeongam": "yeongam-1.svg",
    "zeltweg": "zeltweg-1.svg",
    "zolder": "zolder-2.svg",
}

# --------------------------------------------------------------------------------------
# Engineering metadata, elevation profiles (u in [0,1] -> y_m), banking, and landmarks
# for all 75 circuits (21 remaining 2026 + 15 major classics + 39 historical venues).
# --------------------------------------------------------------------------------------
COUNTRY_PT_BR: dict[str, str] = {
    "Australia": "Austrália", "China": "China", "Japan": "Japão", "Bahrain": "Bahrein",
    "Saudi Arabia": "Arábia Saudita", "USA": "Estados Unidos", "Canada": "Canadá",
    "Spain": "Espanha", "Austria": "Áustria", "UK": "Reino Unido", "Belgium": "Bélgica",
    "Hungary": "Hungria", "Netherlands": "Países Baixos", "Italy": "Itália",
    "Azerbaijan": "Azerbaijão", "Singapore": "Singapura", "Mexico": "México",
    "Qatar": "Catar", "UAE": "Emirados Árabes Unidos", "Germany": "Alemanha",
    "South Africa": "África do Sul", "Argentina": "Argentina", "France": "França",
    "Malaysia": "Malásia", "Portugal": "Portugal", "Brazil": "Brasil",
    "Turkey": "Turquia", "Russia": "Rússia", "Sweden": "Suécia",
    "Switzerland": "Suíça", "Korea": "Coreia do Sul", "India": "Índia",
    "Morocco": "Marrocos",
}

# Format per circuit:
#   name: PT-BR official/IP-safe display name
#   cat: profileCategoryPtBr (MUST include "Urbano" for street/semi-urban circuits)
#   length: official length in meters (FIA/F1DB)
#   dir: "CW" or "CCW"
#   urban: bool
#   width: nominal track width in [10.0, 15.0]
#   pit_side: "Left" or "Right"
#   pit_speed: 60.0 or 80.0
#   runoff: default SurfaceKind ("HighFrictionRunoff", "GravelTrap", "SlipperyGrass")
#   nodes: target control node count
#   elev: list of (u_fraction, elevation_m) anchors (smooth periodic spline)
#   bank: list of (u_start, u_end, peak_banking_deg)
#   landmarks: list of (u_fraction, corner_name)
CIRCUIT_SPECS: dict[str, dict] = {
    # ===================== 21 REMAINING 2026 CALENDAR CIRCUITS =====================
    "albert_park": {
        "name": "Circuito de Albert Park (Melbourne)",
        "cat": "Circuito Semi-Urbano Rápido de Parque & Fluxo Fluido",
        "length": 5278.0, "dir": "CW", "urban": True, "width": 12.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 2.0), (0.20, 4.5), (0.45, 3.0), (0.70, 5.2), (0.90, 2.5)],
        "bank": [(0.55, 0.65, 2.5)],
        "landmarks": [(0.0, "Reta Principal Albert Park"), (0.09, "Curva Jones (T1)"), (0.14, "Brabham (T2)"),
                      (0.24, "Sports Centre (T3)"), (0.36, "Whiteford (T6)"), (0.53, "Lakeside Alta Velocidade"),
                      (0.61, "Chicane Rápida T9–T10"), (0.76, "Waite (T11)"), (0.85, "Ascari (T13)"), (0.93, "Prost (T14)")],
    },
    "shanghai": {
        "name": "Circuito Internacional de Xangai",
        "cat": "Autódromo Moderno Técnico com Caracol T1–T3 & Reta de 1,17 km",
        "length": 5451.0, "dir": "CW", "urban": False, "width": 14.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 42,
        "elev": [(0.0, 3.0), (0.12, 6.0), (0.28, 2.5), (0.50, 7.2), (0.75, 4.0), (0.92, 3.2)],
        "bank": [(0.62, 0.72, 4.5)],
        "landmarks": [(0.0, "Reta Principal Xangai"), (0.10, "Caracol T1–T2"), (0.19, "Saída Caracol T3"),
                      (0.32, "Hairpin T6"), (0.44, "Esses Rápidos T7–T8"), (0.56, "T11–T12"),
                      (0.66, "Curvão Inclinado T13"), (0.82, "Reta Oposta 1,17 km"), (0.89, "Hairpin T14"), (0.96, "Curva Final T16")],
    },
    "suzuka": {
        "name": "Circuito Internacional de Suzuka (Figura-8)",
        "cat": "Clássico Técnico Figura-8 com Viaduto Real & Curvas de Alta Carga",
        "length": 5807.0, "dir": "CW", "urban": False, "width": 12.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 48,
        # Exact overpass geometry: pass 1 underpass at u=0.400 (y=2.0m), pass 2 overpass at u=0.808 (y=9.8m) => |dY|=7.8m >= 5.5m
        "elev": [(0.00, 21.0), (0.08, 12.5), (0.17, 17.0), (0.26, 26.0), (0.31, 31.5), (0.36, 15.0),
                 (0.400, 2.0), (0.46, 10.5), (0.53, 18.0), (0.61, 31.0), (0.68, 37.5), (0.75, 22.0),
                 (0.808, 9.8), (0.86, 17.5), (0.92, 22.5), (0.97, 21.8)],
        "bank": [(0.08, 0.14, 3.0), (0.64, 0.72, 3.2), (0.84, 0.89, 2.8)],
        "landmarks": [(0.0, "Reta Principal Suzuka"), (0.09, "Primeira Curva T1–T2"), (0.18, "Esses de Suzuka"),
                      (0.28, "Curva Dunlop"), (0.36, "Degner 1 e 2"), (0.40, "Passagem Inferior do Viaduto"),
                      (0.48, "Hairpin T11"), (0.58, "200R"), (0.67, "Curva Spoon"), (0.81, "Viaduto Crossover"),
                      (0.86, "130R"), (0.93, "Chicane Casio Triangle")],
    },
    "bahrain": {
        "name": "Circuito Internacional do Bahrein (Sakhir)",
        "cat": "Autódromo do Deserto de Tração Intensa & Frenagens Fortes",
        "length": 5412.0, "dir": "CW", "urban": False, "width": 14.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 8.0), (0.12, 11.5), (0.26, 15.0), (0.40, 12.0), (0.55, 6.0), (0.72, 13.5), (0.88, 9.5)],
        "bank": [(0.62, 0.70, 2.5)],
        "landmarks": [(0.0, "Reta Principal Sakhir"), (0.12, "Curva Michael Schumacher (T1)"), (0.26, "Curva T4"),
                      (0.37, "Esses T5–T7"), (0.47, "Hairpin T8"), (0.57, "Descida Cega T9–T10"),
                      (0.71, "Curva Rápida T11–T12"), (0.81, "Curva T13"), (0.93, "Curva Final T14–T15")],
    },
    "jeddah": {
        "name": "Circuito Urbano Corniche de Jeddah",
        "cat": "Circuito Urbano Ultra-Veloz (252 km/h de Média) & Muros Próximos",
        "length": 6174.0, "dir": "CCW", "urban": True, "width": 11.5, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 52,
        "elev": [(0.0, 2.0), (0.22, 4.0), (0.48, 6.5), (0.72, 3.0), (0.90, 2.2)],
        "bank": [(0.44, 0.52, 12.0)],
        "landmarks": [(0.0, "Reta Principal Corniche"), (0.07, "Chicane T1–T2"), (0.20, "Esses T4–T10"),
                      (0.48, "Hairpin Inclinado T13 (12°)"), (0.64, "Sequência T16–T21"),
                      (0.76, "Chicane Rápida T22–T24"), (0.88, "Hairpin T27")],
    },
    "miami": {
        "name": "Autódromo Internacional de Miami",
        "cat": "Circuito Urbano Técnico com Chicane Elevada & Longa Reta Oposta",
        "length": 5412.0, "dir": "CCW", "urban": True, "width": 12.2, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 44,
        "elev": [(0.0, 1.5), (0.20, 2.2), (0.42, 1.8), (0.63, 7.0), (0.76, 2.0), (0.92, 1.5)],
        "bank": [(0.14, 0.24, 2.0)],
        "landmarks": [(0.0, "Reta Principal Hard Rock"), (0.08, "Curva T1"), (0.22, "Esses T4–T8"),
                      (0.44, "Complexo da Marina T11–T13"), (0.63, "Chicane Elevada T14–T16"),
                      (0.84, "Hairpin da Reta Oposta T17"), (0.94, "Curva T19")],
    },
    "villeneuve": {
        "name": "Circuito Gilles Villeneuve (Montreal)",
        "cat": "Circuito Semi-Urbano Stop-and-Go & Muro dos Campeões",
        "length": 4361.0, "dir": "CW", "urban": True, "width": 11.8, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 38,
        "elev": [(0.0, 2.0), (0.25, 3.2), (0.55, 2.4), (0.80, 1.8)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Montreal"), (0.07, "S do Senna T1–T2"), (0.22, "Chicane T3–T4"),
                      (0.36, "Chicane T6–T7"), (0.52, "Chicane T8–T9"), (0.66, "Épingle Hairpin T10"),
                      (0.82, "Reta do Cassino"), (0.93, "Muro dos Campeões T13–T14")],
    },
    "catalunya": {
        "name": "Circuito de Barcelona-Catalunha",
        "cat": "Referência Aerodinâmica de Alta Carga Lateral & Curvas Longas",
        "length": 4657.0, "dir": "CW", "urban": False, "width": 13.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 40,
        "elev": [(0.0, 18.0), (0.14, 15.0), (0.28, 22.0), (0.43, 6.0), (0.58, 26.0), (0.74, 10.0), (0.88, 16.0)],
        "bank": [(0.20, 0.30, 3.0), (0.56, 0.64, 3.2)],
        "landmarks": [(0.0, "Reta Principal Catalunha"), (0.14, "Curva Elf T1–T2"), (0.25, "Curvão Renault T3"),
                      (0.36, "Repsol T4"), (0.45, "Seat T5"), (0.58, "Campsa T9"),
                      (0.75, "La Caixa T10"), (0.86, "Banc Sabadell T12"), (0.94, "Curva Final T14")],
    },
    "red_bull_ring": {
        "name": "Red Bull Ring (Spielberg)",
        "cat": "Autódromo Alpino de 65 m de Desnível Real & Alta Velocidade",
        "length": 4326.0, "dir": "CW", "urban": False, "width": 13.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 34,
        "elev": [(0.00, 18.0), (0.09, 32.0), (0.20, 50.0), (0.29, 65.0), (0.42, 42.0),
                 (0.50, 26.0), (0.64, 14.0), (0.76, 8.0), (0.88, 12.0), (0.96, 16.0)],
        "bank": [(0.08, 0.13, 3.5), (0.85, 0.94, 3.0)],
        "landmarks": [(0.0, "Reta Principal Spielberg"), (0.09, "Niki Lauda Kurve (T1)"), (0.20, "Subida Íngreme T2"),
                      (0.29, "Crista Remus (T3 — 65m)"), (0.48, "Descida Rauch (T4)"),
                      (0.65, "Curvas Rápidas T6–T7"), (0.85, "Jochen Rindt (T9)"), (0.93, "Red Bull Mobile (T10)")],
    },
    "silverstone": {
        "name": "Circuito de Silverstone",
        "cat": "Clássico Britânico de Alta Velocidade & Sequência Maggotts–Becketts",
        "length": 5891.0, "dir": "CW", "urban": False, "width": 14.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 44,
        "elev": [(0.0, 5.0), (0.15, 7.5), (0.35, 3.0), (0.55, 8.2), (0.75, 4.5), (0.90, 6.0)],
        "bank": [(0.48, 0.56, 2.2)],
        "landmarks": [(0.0, "Hamilton Straight"), (0.08, "Abbey (T1)"), (0.16, "Village e The Loop"),
                      (0.29, "Wellington Straight"), (0.37, "Brooklands e Luffield"), (0.49, "Copse (T9)"),
                      (0.58, "Maggotts e Becketts"), (0.66, "Chapel e Hangar Straight"),
                      (0.79, "Stowe (T15)"), (0.89, "Vale e Club")],
    },
    "spa": {
        "name": "Circuito de Spa-Francorchamps",
        "cat": "Catedral das Ardenas com 98 m de Desnível Real (Eau Rouge / Raidillon)",
        "length": 7004.0, "dir": "CW", "urban": False, "width": 13.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 52,
        "elev": [(0.00, 52.0), (0.05, 54.0), (0.105, 22.0), (0.145, 62.0), (0.24, 88.0),
                 (0.30, 98.0), (0.38, 72.0), (0.45, 44.0), (0.54, 24.0), (0.63, 14.0),
                 (0.71, 4.0), (0.80, 20.0), (0.87, 36.0), (0.94, 49.0)],
        "bank": [(0.10, 0.16, 4.0), (0.52, 0.58, 3.5), (0.84, 0.90, 2.5)],
        "landmarks": [(0.0, "Reta Principal Spa"), (0.05, "La Source (T1)"), (0.105, "Eau Rouge"),
                      (0.145, "Raidillon (Aclive 14%)"), (0.23, "Reta Kemmel"), (0.31, "Les Combes e Malmedy"),
                      (0.43, "Bruxelles / Rivage"), (0.54, "Pouhon (Dupla Esquerda)"), (0.63, "Fagnes / Campus"),
                      (0.71, "Stavelot"), (0.86, "Blanchimont"), (0.94, "Bus Stop Chicane")],
    },
    "hungaroring": {
        "name": "Hungaroring (Budapeste)",
        "cat": "Autódromo Sinuoso de Alta Carga Aerodinâmica & 34 m de Desnível",
        "length": 4381.0, "dir": "CW", "urban": False, "width": 12.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 22.0), (0.12, 26.0), (0.24, 6.0), (0.38, 18.0), (0.52, 34.0), (0.70, 28.0), (0.85, 16.0)],
        "bank": [(0.34, 0.42, 2.5)],
        "landmarks": [(0.0, "Reta Principal Hungaroring"), (0.11, "Curva T1"), (0.22, "Descida T2–T3"),
                      (0.36, "Curva Mansell (T4)"), (0.48, "Chicane T6–T7"), (0.64, "Sequência Técnica T8–T11"),
                      (0.82, "Curva T12–T13"), (0.93, "Curva Final T14")],
    },
    "zandvoort": {
        "name": "Circuito de Zandvoort",
        "cat": "Clássico das Dunas com Inclinação Real de 18° (Hugenholtz & Luyendyk)",
        "length": 4259.0, "dir": "CW", "urban": False, "width": 11.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 38,
        "elev": [(0.0, 3.0), (0.12, 4.5), (0.24, 9.5), (0.38, 14.5), (0.48, 15.2), (0.62, 7.0), (0.78, 5.5), (0.91, 4.0)],
        "bank": [(0.20, 0.27, 18.0), (0.87, 0.95, 18.0)],
        "landmarks": [(0.0, "Reta Principal Zandvoort"), (0.11, "Tarzanbocht (T1)"), (0.23, "Hugenholtzbocht (Banking 18°)"),
                      (0.35, "Hunserug"), (0.47, "Scheivlak"), (0.60, "Mastersbocht"),
                      (0.75, "Chicane Hans Ernst"), (0.90, "Arie Luyendykbocht (Banking 18°)")],
    },
    "madring": {
        "name": "Circuito de Madring (Madri 2026)",
        "cat": "Circuito Semi-Urbano 2026 com Curva Inclinada La Monumental (24%)",
        "length": 5416.0, "dir": "CW", "urban": True, "width": 12.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 44,
        "elev": [(0.0, 12.0), (0.15, 16.0), (0.30, 8.0), (0.45, 2.0), (0.62, 18.5), (0.80, 14.0), (0.93, 12.5)],
        "bank": [(0.56, 0.67, 13.5)],
        "landmarks": [(0.0, "Reta Principal IFEMA"), (0.10, "Chicane T1–T2 IFEMA"), (0.25, "Curva da Hortaleza"),
                      (0.42, "Túnel M-11 Valdebebas"), (0.61, "La Monumental (Banking 24%)"),
                      (0.76, "Setor Técnico Norte"), (0.91, "Curva do Parque Final")],
    },
    "baku": {
        "name": "Circuito Urbano de Baku",
        "cat": "Circuito Urbano com Seção do Castelo Estreita & Reta de 2,2 km",
        "length": 6003.0, "dir": "CCW", "urban": True, "width": 10.8, "pit_side": "Left", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 46,
        "elev": [(0.0, 2.0), (0.18, 3.0), (0.34, 8.0), (0.44, 24.0), (0.52, 26.5), (0.64, 10.0), (0.74, 2.5)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Azadliq"), (0.09, "Curva T1 (90°)"), (0.18, "Curva T3"),
                      (0.32, "Chicane T5–T6"), (0.44, "Seção do Castelo (T8–T11)"),
                      (0.62, "Descida T15"), (0.72, "Curva T16"), (0.86, "Reta da Orla (2,2 km)")],
    },
    "marina_bay": {
        "name": "Circuito Urbano de Marina Bay (Singapura)",
        "cat": "Circuito Urbano Noturno Técnico & Muros de Concreto",
        "length": 4927.0, "dir": "CCW", "urban": True, "width": 10.8, "pit_side": "Left", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 44,
        "elev": [(0.0, 2.0), (0.25, 3.5), (0.50, 2.5), (0.72, 4.2), (0.90, 2.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Pit Building"), (0.08, "Sheares (T1–T3)"), (0.26, "Memorial (T7)"),
                      (0.42, "Stamford (T8–T9)"), (0.58, "Ponte Anderson (T13)"),
                      (0.74, "Esplanade Reta Rápida"), (0.88, "Curvas Finais T16–T19")],
    },
    "americas": {
        "name": "Circuito das Américas (Austin)",
        "cat": "Autódromo Moderno com Aclive de 41 m na Curva 1 & Esses Rápidos",
        "length": 5513.0, "dir": "CCW", "urban": False, "width": 14.5, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 46,
        "elev": [(0.00, 11.0), (0.075, 41.0), (0.16, 26.0), (0.26, 15.0), (0.36, 18.0),
                 (0.47, 6.0), (0.60, 14.0), (0.68, 24.0), (0.78, 12.0), (0.90, 10.0)],
        "bank": [(0.06, 0.10, 3.5), (0.76, 0.86, 2.5)],
        "landmarks": [(0.0, "Reta Principal COTA"), (0.075, "Big Red (T1 — Aclive 41m)"), (0.22, "Esses T3–T6"),
                      (0.36, "Sequência T7–T10"), (0.47, "Hairpin T11"), (0.59, "Reta Oposta 1,0 km"),
                      (0.68, "Frenagem T12"), (0.80, "Triplo Ápice T16–T18"), (0.93, "Curva T20")],
    },
    "rodriguez": {
        "name": "Autódromo Hermanos Rodríguez (Cidade do México)",
        "cat": "Altitude Extrema (2.240 m — Ar Rarefeito), Reta 1,2 km & Foro Sol",
        "length": 4304.0, "dir": "CW", "urban": False, "width": 13.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 2.0), (0.30, 3.0), (0.60, 2.5), (0.85, 1.8)],
        "bank": [(0.92, 0.98, 2.5)],
        "landmarks": [(0.0, "Reta Principal 1,2 km"), (0.19, "Complexo Moisés Solana (T1–T3)"),
                      (0.38, "Chicane T4–T6"), (0.58, "Esses Rápidos T7–T11"),
                      (0.81, "Estádio Foro Sol (T12–T15)"), (0.94, "Peraltada (T17)")],
    },
    "vegas": {
        "name": "Circuito Urbano de Las Vegas Strip",
        "cat": "Circuito Urbano Noturno de Baixo Arrasto & Las Vegas Boulevard 1,9 km",
        "length": 6201.0, "dir": "CCW", "urban": True, "width": 12.2, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 42,
        "elev": [(0.0, 2.0), (0.25, 3.2), (0.55, 4.5), (0.80, 2.5)],
        "bank": [],
        "landmarks": [(0.0, "Harmon Straight / Boxes"), (0.09, "Hairpin T1–T2"), (0.22, "Koval Straight"),
                      (0.36, "Sequência da Esfera (T5–T9)"), (0.55, "Sands Avenue"),
                      (0.64, "Curva T12"), (0.78, "Las Vegas Strip (1,9 km)"), (0.91, "Chicane T14–T16")],
    },
    "losail": {
        "name": "Circuito Internacional de Lusail (Catar)",
        "cat": "Autódromo Noturno do Deserto de Alta Carga Lateral Contínua",
        "length": 5419.0, "dir": "CW", "urban": False, "width": 12.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 2.0), (0.30, 3.5), (0.65, 2.8)],
        "bank": [(0.68, 0.78, 2.0)],
        "landmarks": [(0.0, "Reta Principal Lusail (1,06 km)"), (0.14, "Curva T1"), (0.30, "Sequência T4–T6"),
                      (0.50, "Curvas Médias T7–T10"), (0.73, "Tripla Direita T12–T14"), (0.91, "Curva Final T16")],
    },
    "yas_marina": {
        "name": "Circuito de Yas Marina (Abu Dhabi)",
        "cat": "Autódromo Moderno Crepuscular com Duas Longas Retas & Hotel Marina",
        "length": 5281.0, "dir": "CCW", "urban": False, "width": 13.8, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 42,
        "elev": [(0.0, 2.0), (0.16, 7.5), (0.35, 3.5), (0.65, 4.0), (0.85, 2.2)],
        "bank": [(0.66, 0.74, 4.5)],
        "landmarks": [(0.0, "Reta Principal Yas Marina"), (0.09, "Curva T1"), (0.18, "Esses T2–T4"),
                      (0.31, "Hairpin Norte (T5)"), (0.46, "Reta Oposta 1,2 km"), (0.56, "Chicane T6–T7"),
                      (0.70, "Curva Inclinada Marsa (T9)"), (0.86, "Setor do Hotel W (T12–T16)")],
    },

    # ===================== 15+ MAJOR HISTORICAL CLASSICS =====================
    "nurburgring": {
        "name": "Nürburgring GP-Strecke (Eifel)",
        "cat": "Clássico Alemão das Colinas de Eifel com 56 m de Desnível",
        "length": 5148.0, "dir": "CW", "urban": False, "width": 13.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 42,
        "elev": [(0.0, 48.0), (0.12, 42.0), (0.28, 22.0), (0.44, 4.0), (0.58, 18.0), (0.74, 38.0), (0.88, 56.0)],
        "bank": [(0.42, 0.48, 3.0)],
        "landmarks": [(0.0, "Reta Principal Nürburgring"), (0.10, "Mercedes Arena (T1–T4)"), (0.30, "Ford-Kurve"),
                      (0.45, "Dunlop Kehre (Ponto Mais Baixo)"), (0.58, "Michael Schumacher-S"),
                      (0.74, "Bit-Kurve"), (0.87, "NGK / Veedol Chicane"), (0.95, "Coca-Cola Kurve")],
    },
    "hockenheimring": {
        "name": "Hockenheimring (Baden-Württemberg)",
        "cat": "Autódromo Alemão com Parabolika, Hairpin & Estádio Motodrom",
        "length": 4574.0, "dir": "CW", "urban": False, "width": 13.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 3.0), (0.35, 5.5), (0.65, 4.0), (0.85, 2.5)],
        "bank": [(0.82, 0.90, 2.5)],
        "landmarks": [(0.0, "Reta Principal Hockenheim"), (0.09, "Nordkurve (T1)"), (0.24, "Curva T2"),
                      (0.40, "Parabolika"), (0.52, "Spitzkehre Hairpin (T6)"), (0.72, "Entrada Motodrom"),
                      (0.84, "Sachs-Kurve"), (0.93, "Südkurve")],
    },
    "imola": {
        "name": "Autódromo Enzo e Dino Ferrari (Ímola)",
        "cat": "Clássico Italiano Old-School com 36 m de Desnível & Zebras Altas",
        "length": 4909.0, "dir": "CCW", "urban": False, "width": 12.0, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 42,
        "elev": [(0.0, 9.0), (0.16, 8.0), (0.30, 14.0), (0.40, 22.0), (0.52, 34.0),
                 (0.64, 11.0), (0.76, 36.0), (0.88, 6.0)],
        "bank": [(0.60, 0.68, 3.2)],
        "landmarks": [(0.0, "Reta Principal Ímola"), (0.18, "Variante Tamburello"), (0.30, "Variante Villeneuve"),
                      (0.40, "Tosa Hairpin"), (0.52, "Piratella"), (0.64, "Acque Minerali"),
                      (0.76, "Variante Alta"), (0.88, "Rivazza 1 e 2")],
    },
    "kyalami": {
        "name": "Circuito de Kyalami (África do Sul)",
        "cat": "Planalto Sul-Africano (1.500 m Altitude) com 35 m de Desnível",
        "length": 4261.0, "dir": "CCW", "urban": False, "width": 12.8, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 38,
        "elev": [(0.0, 32.0), (0.14, 20.0), (0.28, 6.0), (0.45, 2.0), (0.64, 16.0), (0.80, 35.0), (0.92, 30.0)],
        "bank": [(0.12, 0.22, 3.0)],
        "landmarks": [(0.0, "Reta Principal Kyalami"), (0.12, "Crowthorne / Sunset"), (0.28, "Descida Mineshaft"),
                      (0.45, "Barbeque / Leeukop"), (0.65, "Esses Técnicos"), (0.82, "Subida Final")],
    },
    "galvez": {
        "name": "Autódromo Oscar e Juan Gálvez (Buenos Aires)",
        "cat": "Clássico Argentino Técnico de Curvas Travadas & Tração",
        "length": 4259.0, "dir": "CW", "urban": False, "width": 12.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 40,
        "elev": [(0.0, 2.0), (0.30, 4.0), (0.65, 3.0), (0.90, 2.2)],
        "bank": [(0.08, 0.16, 2.5)],
        "landmarks": [(0.0, "Reta Principal Gálvez"), (0.10, "S de Senna / Curva 1"), (0.28, "Víbora"),
                      (0.48, "Ombú"), (0.68, "Tobogán"), (0.86, "Horquilla Final")],
    },
    "watkins_glen": {
        "name": "Watkins Glen International (Nova York)",
        "cat": "Clássico Norte-Americano Fluido com Esses em Subida (+36 m) & The Boot",
        "length": 5435.0, "dir": "CW", "urban": False, "width": 13.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 40,
        "elev": [(0.0, 14.0), (0.10, 12.0), (0.22, 38.0), (0.38, 46.0), (0.55, 22.0), (0.68, 10.0), (0.84, 26.0)],
        "bank": [(0.08, 0.14, 4.5), (0.18, 0.28, 3.0)],
        "landmarks": [(0.0, "Reta Principal The Glen"), (0.10, "The Ninety (T1)"), (0.22, "The Esses (Subida)"),
                      (0.38, "Back Straight / Bus Stop"), (0.55, "Outer Loop"), (0.68, "The Boot / Toe"),
                      (0.88, "Curva Final T11")],
    },
    "ricard": {
        "name": "Circuito Paul Ricard (Le Castellet)",
        "cat": "Autódromo Francês de Alta Velocidade com Reta Mistral & Signes",
        "length": 5842.0, "dir": "CW", "urban": False, "width": 13.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 44,
        "elev": [(0.0, 10.0), (0.20, 14.0), (0.48, 6.0), (0.72, 16.0), (0.90, 11.0)],
        "bank": [(0.62, 0.70, 2.2)],
        "landmarks": [(0.0, "Reta Principal Le Castellet"), (0.10, "Chicane Verrerie (T1–T2)"), (0.25, "Sainte-Baume"),
                      (0.46, "Reta Mistral & Chicane Norte"), (0.65, "Signes (300+ km/h)"),
                      (0.74, "Beausset"), (0.90, "Virage du Pont")],
    },
    "sepang": {
        "name": "Circuito Internacional de Sepang (Malásia)",
        "cat": "Autódromo Tropical de Pista Larga (15 m), Duas Retas & Alta Carga",
        "length": 5543.0, "dir": "CW", "urban": False, "width": 14.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 42,
        "elev": [(0.0, 6.0), (0.15, 12.0), (0.35, 16.0), (0.58, 8.0), (0.80, 10.0)],
        "bank": [(0.36, 0.44, 2.5)],
        "landmarks": [(0.0, "Reta Principal Sepang"), (0.12, "Pangkor Laut (T1–T2)"), (0.28, "Curva T4"),
                      (0.42, "Esses Rápidos T5–T6"), (0.58, "Hairpin T9"), (0.76, "Curva T14"),
                      (0.91, "Hairpin T15")],
    },
    "estoril": {
        "name": "Autódromo do Estoril (Portugal)",
        "cat": "Clássico Português de Alta Velocidade & Parabólica Ayrton Senna",
        "length": 4360.0, "dir": "CW", "urban": False, "width": 12.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 36,
        "elev": [(0.0, 12.0), (0.18, 22.0), (0.42, 30.0), (0.65, 18.0), (0.85, 10.0)],
        "bank": [(0.86, 0.94, 3.0)],
        "landmarks": [(0.0, "Reta Principal Estoril"), (0.14, "Curva 1"), (0.30, "Curva VIP"),
                      (0.48, "Orelha / Miolo"), (0.68, "Chicane Gancho"), (0.89, "Parabólica Ayrton Senna")],
    },
    "jacarepagua": {
        "name": "Autódromo Internacional de Jacarepaguá (Rio de Janeiro)",
        "cat": "Clássico Carioca Plano com Longa Reta Oposta & Curva Sul",
        "length": 5031.0, "dir": "CCW", "urban": False, "width": 13.5, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 36,
        "elev": [(0.0, 2.0), (0.35, 2.8), (0.70, 2.2)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Jacarepaguá"), (0.11, "Curva da Vitória"), (0.26, "Curva do Box"),
                      (0.48, "Reta Oposta"), (0.64, "Curva Sul"), (0.80, "Miolo Norte"), (0.92, "Curva do S")],
    },
    "fuji": {
        "name": "Fuji Speedway (Monte Fuji)",
        "cat": "Autódromo Japonês com Reta de 1,47 km & 37 m de Desnível",
        "length": 4563.0, "dir": "CW", "urban": False, "width": 14.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 38,
        "elev": [(0.0, 32.0), (0.16, 12.0), (0.34, 6.0), (0.50, 2.0), (0.66, 16.0), (0.82, 37.0), (0.94, 34.0)],
        "bank": [(0.30, 0.38, 3.0)],
        "landmarks": [(0.0, "Reta Principal Fuji (1,47 km)"), (0.18, "Curva TGR (T1)"), (0.34, "Coca-Cola Corner"),
                      (0.46, "100R"), (0.58, "Hairpin Advan"), (0.72, "Chicane Dunlop"), (0.88, "Setor Técnico Final")],
    },
    "brands_hatch": {
        "name": "Brands Hatch GP (Kent)",
        "cat": "Clássico Britânico Montanha-Russa com Mergulho Paddock Hill (28 m)",
        "length": 4207.0, "dir": "CW", "urban": False, "width": 11.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 38,
        "elev": [(0.0, 24.0), (0.09, 10.0), (0.18, 22.0), (0.28, 8.0), (0.45, 28.0), (0.66, 14.0), (0.84, 20.0)],
        "bank": [(0.06, 0.12, -3.5), (0.85, 0.94, 3.0)],
        "landmarks": [(0.0, "Brabham Straight"), (0.08, "Paddock Hill Bend (Mergulho)"), (0.18, "Druids Hairpin"),
                      (0.28, "Graham Hill Bend"), (0.44, "Hawthorns"), (0.64, "Westfield / Dingle Dell"),
                      (0.78, "Stirlings Bend"), (0.91, "Clearways / Clark Curve")],
    },
    "adelaide": {
        "name": "Circuito Urbano de Adelaide",
        "cat": "Circuito Urbano Histórico Australiano com Reta Brabham & Chicane Senna",
        "length": 3780.0, "dir": "CW", "urban": True, "width": 11.2, "pit_side": "Right", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 36,
        "elev": [(0.0, 3.0), (0.35, 5.0), (0.70, 3.5)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Victoria Park"), (0.10, "Chicane Senna"), (0.26, "Wakefield (90°)"),
                      (0.45, "Dequetteville"), (0.66, "Reta Brabham"), (0.82, "Hairpin Brewery"), (0.93, "Curva Final")],
    },
    "magny_cours": {
        "name": "Circuito de Nevers Magny-Cours",
        "cat": "Autódromo Francês Técnico de Asfalto Liso & Hairpin Adelaide",
        "length": 4411.0, "dir": "CW", "urban": False, "width": 13.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 38,
        "elev": [(0.0, 8.0), (0.18, 16.0), (0.42, 6.0), (0.68, 14.0), (0.88, 9.0)],
        "bank": [(0.14, 0.22, 2.5)],
        "landmarks": [(0.0, "Reta Principal Magny-Cours"), (0.10, "Grande Courbe"), (0.20, "Estoril"),
                      (0.38, "Hairpin Adelaide"), (0.55, "Chicane Nürburgring"), (0.72, "Chicane Imola"),
                      (0.86, "Château d'Eau"), (0.94, "Lycée")],
    },
    "indianapolis": {
        "name": "Indianapolis Motor Speedway (Misto F1)",
        "cat": "Templo Norte-Americano Misto com Curva Oval Inclinada (9,2°)",
        "length": 4192.0, "dir": "CW", "urban": False, "width": 13.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 38,
        "elev": [(0.0, 2.0), (0.40, 3.0), (0.80, 4.5)],
        "bank": [(0.74, 0.88, 9.2)],
        "landmarks": [(0.0, "Yard of Bricks / Reta Principal"), (0.15, "Curva 1 Misto"), (0.36, "Miolo Técnico"),
                      (0.62, "Hulman Boulevard"), (0.81, "Curva Oval T13 (Banking 9,2°)")],
    },

    # ===================== 39 ADDITIONAL HISTORICAL CIRCUITS (78/78 COVERAGE) =====================
    "portimao": {
        "name": "Autódromo Internacional do Algarve (Portimão)",
        "cat": "Autódromo Montanha-Russa de 30 m de Desnível & Ápices Cegos",
        "length": 4653.0, "dir": "CW", "urban": False, "width": 14.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 18.0), (0.12, 6.0), (0.26, 26.0), (0.38, 4.0), (0.54, 30.0), (0.72, 12.0), (0.88, 24.0)],
        "bank": [(0.86, 0.94, 3.0)],
        "landmarks": [(0.0, "Reta Principal Algarve"), (0.12, "Primeira Curva (Descida)"), (0.25, "Torre VIP"),
                      (0.38, "Hairpin T5"), (0.54, "Crista Craig Jones"), (0.88, "Curvão Galp T15")],
    },
    "mugello": {
        "name": "Autódromo Internacional de Mugello",
        "cat": "Clássico Toscano Ultra-Fluido com 41 m de Desnível & Arrabbiata",
        "length": 5245.0, "dir": "CW", "urban": False, "width": 13.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 40,
        "elev": [(0.0, 18.0), (0.15, 22.0), (0.32, 34.0), (0.48, 8.0), (0.62, 41.0), (0.78, 26.0), (0.90, 14.0)],
        "bank": [(0.54, 0.64, 3.0)],
        "landmarks": [(0.0, "Reta Principal Mugello (1,14 km)"), (0.14, "San Donato"), (0.28, "Luco / Poggio Secco"),
                      (0.46, "Casanova-Savelli"), (0.58, "Arrabbiata 1 e 2"), (0.76, "Correntaio"), (0.90, "Bucine")],
    },
    "istanbul": {
        "name": "Istanbul Park (Istambul)",
        "cat": "Autódromo de 46 m de Desnível & Curva 8 Diabolica de Quádruplo Ápice",
        "length": 5338.0, "dir": "CCW", "urban": False, "width": 14.5, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 42,
        "elev": [(0.0, 26.0), (0.10, 6.0), (0.28, 36.0), (0.52, 46.0), (0.74, 18.0), (0.90, 22.0)],
        "bank": [(0.48, 0.58, 3.0)],
        "landmarks": [(0.0, "Reta Principal Istambul"), (0.09, "Mergulho T1"), (0.26, "Esses T3–T6"),
                      (0.52, "Curva 8 Diabolica (Quádruplo Ápice)"), (0.78, "Reta Oposta"), (0.89, "Complexo T12–T14")],
    },
    "sochi": {
        "name": "Autódromo de Sochi (Parque Olímpico)",
        "cat": "Circuito Semi-Urbano Plano de Curvas de 90° & Longa Curva 3",
        "length": 5848.0, "dir": "CW", "urban": True, "width": 13.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 2.0), (0.50, 3.0)],
        "bank": [(0.24, 0.34, 2.0)],
        "landmarks": [(0.0, "Reta Principal Sochi"), (0.14, "Curva T2"), (0.28, "Curvão T3 (Praça das Medalhas)"),
                      (0.55, "Setor Técnico T5–T10"), (0.78, "Frenagem T13"), (0.92, "Curva Final T18")],
    },
    "reims": {
        "name": "Circuito de Reims-Gueux",
        "cat": "Triângulo Clássico Francês de Velocidade Pura em Estradas Rurais",
        "length": 8302.0, "dir": "CW", "urban": False, "width": 11.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 36,
        "elev": [(0.0, 12.0), (0.25, 24.0), (0.55, 8.0), (0.80, 18.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Gueux"), (0.14, "Courbe Annie Bousquet"), (0.36, "Virage de Muizon"),
                      (0.65, "Reta RN31"), (0.84, "Virage de Thillois")],
    },
    "zolder": {
        "name": "Circuito de Zolder (Bélgica)",
        "cat": "Clássico Belga Técnico de Frenagens & Chicanes",
        "length": 4262.0, "dir": "CW", "urban": False, "width": 11.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 36,
        "elev": [(0.0, 6.0), (0.30, 14.0), (0.65, 8.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Zolder"), (0.12, "Eerste Linkse"), (0.36, "Sterrenwachtbocht"),
                      (0.58, "Villeneuve Chicane"), (0.86, "Jacky Ickx Chicane")],
    },
    "jarama": {
        "name": "Circuito do Jarama (Madri)",
        "cat": "Clássico Espanhol Sinuoso com 24 m de Desnível & Curvas Cegas",
        "length": 3314.0, "dir": "CW", "urban": False, "width": 11.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 36,
        "elev": [(0.0, 14.0), (0.22, 26.0), (0.48, 6.0), (0.75, 22.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Jarama"), (0.15, "Curva Nuvolari"), (0.35, "Le Mans / Farina"),
                      (0.58, "Descida Bugatti"), (0.84, "Curva Monza")],
    },
    "mosport": {
        "name": "Mosport International Raceway (Ontário)",
        "cat": "Clássico Canadense Ultra-Veloz com 38 m de Desnível",
        "length": 3957.0, "dir": "CW", "urban": False, "width": 12.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 34,
        "elev": [(0.0, 32.0), (0.18, 8.0), (0.42, 4.0), (0.68, 38.0), (0.88, 30.0)],
        "bank": [(0.14, 0.24, 3.0)],
        "landmarks": [(0.0, "Reta Principal Mosport"), (0.16, "Curva 2 (Mergulho Cego)"), (0.42, "Moss Corner"),
                      (0.68, "Andretti Straight"), (0.88, "Curvas 9–10")],
    },
    "long_beach": {
        "name": "Circuito Urbano de Long Beach (Califórnia)",
        "cat": "Circuito Urbano Californiano de Muros Próximos & Shoreline Drive",
        "length": 3275.0, "dir": "CW", "urban": True, "width": 11.0, "pit_side": "Right", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 36,
        "elev": [(0.0, 2.0), (0.35, 11.0), (0.70, 3.0)],
        "bank": [],
        "landmarks": [(0.0, "Shoreline Drive"), (0.15, "Fountain Turn"), (0.45, "Ocean Boulevard"),
                      (0.75, "Pine Avenue"), (0.90, "Hairpin Final")],
    },
    "detroit": {
        "name": "Circuito Urbano de Detroit (Renaissance Center)",
        "cat": "Circuito Urbano Técnico de 90° & Asfalto Irregular",
        "length": 4023.0, "dir": "CCW", "urban": True, "width": 10.6, "pit_side": "Left", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 2.0), (0.40, 4.5), (0.75, 2.5)],
        "bank": [],
        "landmarks": [(0.0, "Atwater Street"), (0.20, "Jefferson Avenue"), (0.50, "Renaissance Tunnel"),
                      (0.78, "Chicane Final")],
    },
    "jerez": {
        "name": "Circuito de Jerez (Andaluzia)",
        "cat": "Autódromo Espanhol de Curvas Médias & Alta Tração",
        "length": 4428.0, "dir": "CW", "urban": False, "width": 12.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 38,
        "elev": [(0.0, 12.0), (0.25, 20.0), (0.55, 8.0), (0.82, 16.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Jerez"), (0.14, "Expo 92"), (0.38, "Dry Sack (Hairpin)"),
                      (0.65, "Curva Ferrari"), (0.88, "Curva Ducados / Lorenzo")],
    },
    "anderstorp": {
        "name": "Scandinavian Raceway (Anderstorp)",
        "cat": "Clássico Sueco com Pista de Pouso & Curvas Inclinadas de Raio Longo",
        "length": 4031.0, "dir": "CW", "urban": False, "width": 12.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 32,
        "elev": [(0.0, 2.0), (0.45, 4.0), (0.80, 2.5)],
        "bank": [(0.12, 0.24, 5.5), (0.68, 0.80, 5.0)],
        "landmarks": [(0.0, "Flight Straight"), (0.18, "Norra Kurvan (Inclinada)"), (0.52, "Karusellen"),
                      (0.75, "Södra Kurvan")],
    },
    "dijon": {
        "name": "Circuito de Dijon-Prenois",
        "cat": "Clássico Francês Fluido de 30 m de Desnível (Duelo Arnoux–Villeneuve)",
        "length": 3801.0, "dir": "CW", "urban": False, "width": 12.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 32,
        "elev": [(0.0, 24.0), (0.22, 10.0), (0.48, 4.0), (0.72, 28.0), (0.90, 26.0)],
        "bank": [(0.82, 0.92, 4.0)],
        "landmarks": [(0.0, "Reta Principal Dijon (1,1 km)"), (0.18, "Courbe de Villeroy"),
                      (0.45, "Parabolique"), (0.72, "S des Sablières"), (0.88, "Courbe de Pouas")],
    },
    "bremgarten": {
        "name": "Circuito de Bremgarten (Berna)",
        "cat": "Clássico Suíço de Floresta com 40 m de Desnível & Curvas Velozes",
        "length": 7280.0, "dir": "CW", "urban": False, "width": 11.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 40,
        "elev": [(0.0, 28.0), (0.25, 10.0), (0.55, 42.0), (0.80, 22.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta da Floresta"), (0.22, "Bethlehem"), (0.52, "Forsthaus"), (0.82, "Eymatt")],
    },
    "essarts": {
        "name": "Circuito de Rouen-Les-Essarts",
        "cat": "Clássico Francês Montanhoso (60 m de Desnível) & Hairpin Nouveau Monde",
        "length": 6542.0, "dir": "CW", "urban": False, "width": 11.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 38,
        "elev": [(0.0, 56.0), (0.18, 22.0), (0.34, 4.0), (0.58, 46.0), (0.80, 62.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Essarts"), (0.18, "Six Frères (Descida Rápida)"),
                      (0.34, "Nouveau Monde (Hairpin de Paralelepípedo)"), (0.62, "Samson"), (0.85, "Gresil")],
    },
    "aintree": {
        "name": "Circuito de Aintree (Liverpool)",
        "cat": "Clássico Britânico Plano de Alta Velocidade no Hipódromo",
        "length": 4828.0, "dir": "CW", "urban": False, "width": 12.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 32,
        "elev": [(0.0, 2.0), (0.50, 2.5)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Aintree"), (0.20, "Waterway"), (0.50, "Becher's Bend"), (0.80, "Tatts Corner")],
    },
    "valencia": {
        "name": "Circuito Urbano de Valência (Porto)",
        "cat": "Circuito Urbano Portuário de Longas Frenagens & Ponte Giratória",
        "length": 5419.0, "dir": "CW", "urban": True, "width": 12.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 44,
        "elev": [(0.0, 2.0), (0.40, 3.0), (0.75, 2.5)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Marina"), (0.18, "Curva T4"), (0.42, "Ponte Giratória"),
                      (0.68, "Hairpin T17"), (0.90, "Curva Final T25")],
    },
    "charade": {
        "name": "Circuito de Charade (Clermont-Ferrand)",
        "cat": "Mini-Nürburgring Vulcânico Francês com 48 Curvas & 110 m de Desnível",
        "length": 8055.0, "dir": "CW", "urban": False, "width": 10.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 56,
        "elev": [(0.0, 68.0), (0.18, 108.0), (0.38, 45.0), (0.58, 10.0), (0.78, 86.0), (0.92, 74.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Charade"), (0.20, "Belvédère"), (0.45, "Descida de Gravenoire"),
                      (0.62, "Tertre de Thèdes"), (0.85, "Rosier")],
    },
    "montjuic": {
        "name": "Circuito Urbano de Montjuïc (Barcelona)",
        "cat": "Circuito Urbano Histórico de Montanha com 42 m de Desnível & Salto Rasante",
        "length": 3791.0, "dir": "CCW", "urban": True, "width": 11.2, "pit_side": "Left", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 36,
        "elev": [(0.0, 34.0), (0.22, 16.0), (0.45, 4.0), (0.72, 42.0), (0.90, 38.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta do Estádio Olímpico"), (0.22, "Pérgola"), (0.46, "Font del Gat"),
                      (0.70, "Subida do Teatro Grego"), (0.88, "Ángulo de Miramar")],
    },
    "yeongam": {
        "name": "Circuito Internacional da Coreia (Yeongam)",
        "cat": "Autódromo Coreano Misto com Reta de 1,2 km & Setor Portuário",
        "length": 5615.0, "dir": "CCW", "urban": False, "width": 13.8, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 42,
        "elev": [(0.0, 2.0), (0.30, 5.0), (0.65, 3.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Yeongam"), (0.14, "Curva T3"), (0.42, "Esses T7–T9"),
                      (0.72, "Setor da Marina T11–T16"), (0.92, "Curva T18")],
    },
    "george": {
        "name": "Circuito Prince George (East London)",
        "cat": "Clássico Sul-Africano Costeiro de Alta Velocidade",
        "length": 3920.0, "dir": "CW", "urban": False, "width": 12.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 32,
        "elev": [(0.0, 6.0), (0.35, 16.0), (0.70, 8.0)],
        "bank": [(0.10, 0.20, 3.0)],
        "landmarks": [(0.0, "Reta Principal East London"), (0.16, "Potters Pass"), (0.36, "Rifle Bend"),
                      (0.66, "Cocabana"), (0.86, "Beacon Bend")],
    },
    "phoenix": {
        "name": "Circuito Urbano de Phoenix (Arizona)",
        "cat": "Circuito Urbano Retilíneo de 90° no Deserto de Sonora",
        "length": 3721.0, "dir": "CCW", "urban": True, "width": 10.8, "pit_side": "Left", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 38,
        "elev": [(0.0, 2.0), (0.50, 2.8)],
        "bank": [],
        "landmarks": [(0.0, "Jefferson Street"), (0.25, "Washington Street"), (0.55, "Central Avenue"),
                      (0.82, "Chicane Final")],
    },
    "buddh": {
        "name": "Circuito Internacional de Buddh (Índia)",
        "cat": "Autódromo Moderno Fluido com Reta de 1,06 km & Curva 10–11 Longa",
        "length": 5125.0, "dir": "CW", "urban": False, "width": 14.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 40,
        "elev": [(0.0, 4.0), (0.14, 16.0), (0.38, 10.0), (0.68, 12.0), (0.90, 5.0)],
        "bank": [(0.62, 0.74, 4.0)],
        "landmarks": [(0.0, "Reta Principal Buddh"), (0.14, "Aclive T3"), (0.34, "Reta Oposta"),
                      (0.68, "Curvão Duplo T10–T11"), (0.92, "Curva Final T16")],
    },
    "pedralbes": {
        "name": "Circuito Urbano de Pedralbes (Barcelona)",
        "cat": "Circuito Urbano Histórico de Avenidas Largas & Velocidade Máxima",
        "length": 6316.0, "dir": "CW", "urban": True, "width": 13.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "HighFrictionRunoff", "nodes": 30,
        "elev": [(0.0, 12.0), (0.35, 22.0), (0.70, 8.0)],
        "bank": [],
        "landmarks": [(0.0, "Avenida Diagonal"), (0.28, "Palácio Real"), (0.60, "Esplugues"), (0.85, "Pedralbes")],
    },
    "boavista": {
        "name": "Circuito Urbano da Boavista (Porto)",
        "cat": "Circuito Urbano Histórico Portuário com Paralelepípedos & 32 m de Desnível",
        "length": 7406.0, "dir": "CCW", "urban": True, "width": 10.8, "pit_side": "Left", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 42,
        "elev": [(0.0, 18.0), (0.30, 4.0), (0.62, 32.0), (0.88, 22.0)],
        "bank": [],
        "landmarks": [(0.0, "Avenida da Boavista"), (0.28, "Esplanada do Castelo"), (0.60, "Circunvalação"),
                      (0.86, "Rotunda")],
    },
    "tremblant": {
        "name": "Circuito de Mont-Tremblant (Quebec)",
        "cat": "Clássico Canadense Montanhoso com 36 m de Desnível & Curvas Cegas",
        "length": 4265.0, "dir": "CW", "urban": False, "width": 11.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 36,
        "elev": [(0.0, 22.0), (0.20, 36.0), (0.48, 6.0), (0.74, 28.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Tremblant"), (0.18, "The Hump"), (0.45, "Namerow"), (0.78, "Bridge Turn")],
    },
    "nivelles": {
        "name": "Circuito de Nivelles-Baulers (Bélgica)",
        "cat": "Autódromo Belga Plano de Curvas Amplas & Alta Fluidez",
        "length": 3724.0, "dir": "CW", "urban": False, "width": 13.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 30,
        "elev": [(0.0, 4.0), (0.45, 7.0), (0.80, 4.5)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Nivelles"), (0.22, "Curva Big Bend"), (0.55, "Miolo Sul"), (0.85, "Curva Final")],
    },
    "las_vegas": {
        "name": "Circuito Urbano Caesars Palace (1981–1982)",
        "cat": "Circuito Urbano Plano de Estacionamento & Curvas Repetitivas",
        "length": 3650.0, "dir": "CCW", "urban": True, "width": 11.2, "pit_side": "Left", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 36,
        "elev": [(0.0, 2.0), (0.50, 2.2)],
        "bank": [],
        "landmarks": [(0.0, "Reta Caesars Palace"), (0.25, "Hairpin Norte"), (0.55, "Hairpin Central"), (0.85, "Curva Sul")],
    },
    "okayama": {
        "name": "Circuito Internacional de Okayama (TI Aida)",
        "cat": "Autódromo Japonês Técnico de Travadas & Alta Carga Aerodinâmica",
        "length": 3703.0, "dir": "CW", "urban": False, "width": 12.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 36,
        "elev": [(0.0, 10.0), (0.28, 18.0), (0.58, 6.0), (0.84, 14.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Okayama"), (0.14, "First Corner"), (0.34, "Atwood Curve"),
                      (0.56, "Hairpin"), (0.76, "Redman / Hobbs"), (0.90, "Mike Knight")],
    },
    "pescara": {
        "name": "Circuito de Pescara (Abruzzo — 25,6 km)",
        "cat": "Estrada Histórica Italiana de 25,6 km com 120 m de Desnível & Retas de 5 km",
        "length": 25579.0, "dir": "CW", "urban": False, "width": 10.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 64,
        "elev": [(0.0, 6.0), (0.20, 62.0), (0.42, 120.0), (0.62, 54.0), (0.82, 8.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Costeira de Pescara"), (0.22, "Subida de Spoltore"),
                      (0.44, "Cappelle sul Tavo (120m)"), (0.68, "Montesilvano"), (0.86, "Reta do Adriático")],
    },
    "ain-diab": {
        "name": "Circuito de Ain-Diab (Casablanca)",
        "cat": "Clássico Marroquino Costeiro de Alta Velocidade",
        "length": 7618.0, "dir": "CW", "urban": False, "width": 11.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 38,
        "elev": [(0.0, 4.0), (0.35, 18.0), (0.70, 6.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Costeira Atlântica"), (0.30, "Sidi Abderrahman"), (0.65, "Estrada de Azemmour")],
    },
    "avus": {
        "name": "AVUS (Berlim — Curva Norte Inclinada)",
        "cat": "Autobahn Histórica de Velocidade Extrema & Nordkurve Inclinada (22°)",
        "length": 8300.0, "dir": "CCW", "urban": False, "width": 13.5, "pit_side": "Left", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 32,
        "elev": [(0.0, 2.0), (0.25, 4.0), (0.50, 2.0), (0.75, 4.0)],
        "bank": [(0.45, 0.56, 22.0)],
        "landmarks": [(0.0, "Autobahn Sul-Norte"), (0.50, "Nordkurve (Muro de Tijolos 22°)"),
                      (0.75, "Autobahn Norte-Sul"), (0.96, "Südkehre Hairpin")],
    },
    "monsanto": {
        "name": "Circuito Urbano de Monsanto (Lisboa)",
        "cat": "Circuito Urbano Histórico de Parque Florestal com 44 m de Desnível",
        "length": 5440.0, "dir": "CW", "urban": True, "width": 11.2, "pit_side": "Right", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 36,
        "elev": [(0.0, 26.0), (0.28, 44.0), (0.60, 8.0), (0.85, 22.0)],
        "bank": [],
        "landmarks": [(0.0, "Autoestrada da Costa"), (0.28, "Montes Claros"), (0.62, "Curva da Cruz das Oliveiras")],
    },
    "sebring": {
        "name": "Sebring International Raceway (Flórida)",
        "cat": "Clássico Norte-Americano de Aeródromo com Placas de Concreto",
        "length": 8360.0, "dir": "CW", "urban": False, "width": 13.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 40,
        "elev": [(0.0, 2.0), (0.50, 2.5)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Sebring"), (0.18, "Hairpin Norte"), (0.52, "Pista de Pouso Sul"),
                      (0.86, "Sunset Bend")],
    },
    "riverside": {
        "name": "Riverside International Raceway (Califórnia)",
        "cat": "Clássico Californiano Veloz de Esses & Longa Reta Oposta",
        "length": 5271.0, "dir": "CW", "urban": False, "width": 12.5, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 34,
        "elev": [(0.0, 8.0), (0.25, 22.0), (0.60, 14.0), (0.85, 6.0)],
        "bank": [(0.80, 0.90, 5.0)],
        "landmarks": [(0.0, "Reta Principal Riverside"), (0.20, "Esses"), (0.50, "Curva 6"),
                      (0.70, "Back Straight"), (0.86, "Curva 9 Inclinada")],
    },
    "zeltweg": {
        "name": "Circuito de Zeltweg (Aeródromo da Estíria)",
        "cat": "Aeródromo Histórico Austríaco em L de Concreto Ondulado",
        "length": 3186.0, "dir": "CW", "urban": False, "width": 13.0, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "SlipperyGrass", "nodes": 28,
        "elev": [(0.0, 3.0), (0.50, 4.0)],
        "bank": [],
        "landmarks": [(0.0, "Pista Principal Zeltweg"), (0.28, "Curva Leste"), (0.58, "Hairpin Sul"), (0.84, "Curva Oeste")],
    },
    "lemans": {
        "name": "Circuito Bugatti de Le Mans",
        "cat": "Clássico Francês com Curva Dunlop & Chicanes Ford",
        "length": 4185.0, "dir": "CW", "urban": False, "width": 12.8, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 36,
        "elev": [(0.0, 8.0), (0.16, 20.0), (0.38, 10.0), (0.72, 12.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Principal Le Mans"), (0.16, "Chicane Dunlop"), (0.36, "La Chapelle"),
                      (0.60, "Garage Vert"), (0.88, "Raccordement / Ford")],
    },
    "dallas": {
        "name": "Circuito Urbano de Fair Park (Dallas)",
        "cat": "Circuito Urbano de Calor Extremo, Muros & Asfalto Abrasivo",
        "length": 3901.0, "dir": "CCW", "urban": True, "width": 10.5, "pit_side": "Left", "pit_speed": 60.0,
        "runoff": "HighFrictionRunoff", "nodes": 42,
        "elev": [(0.0, 2.0), (0.45, 3.0)],
        "bank": [],
        "landmarks": [(0.0, "Reta Cotton Bowl"), (0.25, "Parry Avenue"), (0.58, "Fair Park Loop"), (0.86, "Chicane Final")],
    },
    "donington": {
        "name": "Donington Park (GP 1993)",
        "cat": "Clássico Britânico Fluido com Craner Curves em Descida (34 m)",
        "length": 4023.0, "dir": "CW", "urban": False, "width": 12.2, "pit_side": "Right", "pit_speed": 80.0,
        "runoff": "GravelTrap", "nodes": 36,
        "elev": [(0.0, 32.0), (0.14, 28.0), (0.26, 12.0), (0.34, 4.0), (0.52, 24.0), (0.74, 34.0), (0.90, 30.0)],
        "bank": [(0.20, 0.30, 3.0)],
        "landmarks": [(0.0, "Wheatcroft Straight"), (0.12, "Redgate"), (0.22, "Craner Curves (Descida)"),
                      (0.34, "Old Hairpin"), (0.56, "McLean's e Coppice"), (0.82, "Fogarty Esses"),
                      (0.92, "Melbourne Hairpin")],
    },
}


# --------------------------------------------------------------------------------------
# Pure-Python SVG path parser (M/m, L/l, H/h, V/v, C/c, S/s, Q/q, T/t, A/a, Z/z)
# --------------------------------------------------------------------------------------
_SVG_TOKEN_RE = re.compile(r"[MmLlHhVvCcSsQqTtAaZz]|[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?")


def _sample_arc(
    p0: tuple[float, float],
    rx: float,
    ry: float,
    x_axis_rot_deg: float,
    large_arc: int,
    sweep: int,
    p1: tuple[float, float],
    steps: int = 16,
) -> list[tuple[float, float]]:
    x1, y1 = p0
    x2, y2 = p1
    if rx == 0.0 or ry == 0.0 or (abs(x1 - x2) < 1e-9 and abs(y1 - y2) < 1e-9):
        return [p1]
    rx, ry = abs(rx), abs(ry)
    phi = math.radians(x_axis_rot_deg % 360.0)
    cos_p, sin_p = math.cos(phi), math.sin(phi)
    dx2, dy2 = (x1 - x2) * 0.5, (y1 - y2) * 0.5
    x1p = cos_p * dx2 + sin_p * dy2
    y1p = -sin_p * dx2 + cos_p * dy2

    lam = (x1p * x1p) / (rx * rx) + (y1p * y1p) / (ry * ry)
    if lam > 1.0:
        s = math.sqrt(lam)
        rx *= s
        ry *= s

    rx2, ry2 = rx * rx, ry * ry
    x1p2, y1p2 = x1p * x1p, y1p * y1p
    num = max(0.0, rx2 * ry2 - rx2 * y1p2 - ry2 * x1p2)
    den = max(1e-12, rx2 * y1p2 + ry2 * x1p2)
    coef = math.sqrt(num / den) * (-1.0 if large_arc == sweep else 1.0)
    cxp = coef * (rx * y1p / ry)
    cyp = coef * (-ry * x1p / rx)

    cx = cos_p * cxp - sin_p * cyp + (x1 + x2) * 0.5
    cy = sin_p * cxp + cos_p * cyp + (y1 + y2) * 0.5

    def _angle(ux: float, uy: float, vx: float, vy: float) -> float:
        dot = ux * vx + uy * vy
        mag = max(1e-12, math.hypot(ux, uy) * math.hypot(vx, vy))
        ang = math.acos(max(-1.0, min(1.0, dot / mag)))
        return -ang if (ux * vy - uy * vx) < 0.0 else ang

    ux, uy = (x1p - cxp) / rx, (y1p - cyp) / ry
    vx, vy = (-x1p - cxp) / rx, (-y1p - cyp) / ry
    theta1 = _angle(1.0, 0.0, ux, uy)
    dtheta = _angle(ux, uy, vx, vy)
    if sweep == 0 and dtheta > 0:
        dtheta -= 2.0 * math.pi
    elif sweep == 1 and dtheta < 0:
        dtheta += 2.0 * math.pi

    out: list[tuple[float, float]] = []
    for k in range(1, steps + 1):
        ang = theta1 + dtheta * (k / steps)
        ca, sa = math.cos(ang), math.sin(ang)
        px = cos_p * rx * ca - sin_p * ry * sa + cx
        py = sin_p * rx * ca + cos_p * ry * sa + cy
        out.append((px, py))
    return out


def parse_svg_path_to_polyline(d_attr: str) -> list[tuple[float, float]]:
    tokens = _SVG_TOKEN_RE.findall(d_attr)
    idx = 0
    n_tok = len(tokens)
    pts: list[tuple[float, float]] = []
    cur = (0.0, 0.0)
    start = (0.0, 0.0)
    prev_ctrl = cur
    cmd = ""
    prev_cmd = ""

    def next_f() -> float:
        nonlocal idx
        val = float(tokens[idx])
        idx += 1
        return val

    def is_num() -> bool:
        return idx < n_tok and not tokens[idx][0].isalpha()

    while idx < n_tok:
        if tokens[idx][0].isalpha():
            cmd = tokens[idx]
            idx += 1
        elif cmd == "M":
            cmd = "L"
        elif cmd == "m":
            cmd = "l"

        if cmd in ("M", "m"):
            x, y = next_f(), next_f()
            if cmd == "m":
                x += cur[0]
                y += cur[1]
            cur = (x, y)
            start = cur
            if not pts:
                pts.append(cur)
            prev_ctrl = cur
            # subsequent pairs treated as L/l
            sub_cmd = "L" if cmd == "M" else "l"
            while is_num():
                nx, ny = next_f(), next_f()
                if sub_cmd == "l":
                    nx += cur[0]
                    ny += cur[1]
                cur = (nx, ny)
                pts.append(cur)
                prev_ctrl = cur
        elif cmd in ("L", "l"):
            while is_num():
                x, y = next_f(), next_f()
                if cmd == "l":
                    x += cur[0]
                    y += cur[1]
                cur = (x, y)
                pts.append(cur)
                prev_ctrl = cur
        elif cmd in ("H", "h"):
            while is_num():
                x = next_f()
                if cmd == "h":
                    x += cur[0]
                cur = (x, cur[1])
                pts.append(cur)
                prev_ctrl = cur
        elif cmd in ("V", "v"):
            while is_num():
                y = next_f()
                if cmd == "v":
                    y += cur[1]
                cur = (cur[0], y)
                pts.append(cur)
                prev_ctrl = cur
        elif cmd in ("C", "c"):
            while is_num():
                x1, y1, x2, y2, x, y = next_f(), next_f(), next_f(), next_f(), next_f(), next_f()
                if cmd == "c":
                    x1 += cur[0]; y1 += cur[1]
                    x2 += cur[0]; y2 += cur[1]
                    x += cur[0]; y += cur[1]
                p0 = cur
                for k in range(1, 13):
                    t = k / 12.0
                    mt = 1.0 - t
                    px = mt**3 * p0[0] + 3 * mt**2 * t * x1 + 3 * mt * t**2 * x2 + t**3 * x
                    py = mt**3 * p0[1] + 3 * mt**2 * t * y1 + 3 * mt * t**2 * y2 + t**3 * y
                    pts.append((px, py))
                prev_ctrl = (x2, y2)
                cur = (x, y)
        elif cmd in ("S", "s"):
            while is_num():
                x2, y2, x, y = next_f(), next_f(), next_f(), next_f()
                if cmd == "s":
                    x2 += cur[0]; y2 += cur[1]
                    x += cur[0]; y += cur[1]
                if prev_cmd in ("C", "c", "S", "s"):
                    x1, y1 = 2 * cur[0] - prev_ctrl[0], 2 * cur[1] - prev_ctrl[1]
                else:
                    x1, y1 = cur
                p0 = cur
                for k in range(1, 13):
                    t = k / 12.0
                    mt = 1.0 - t
                    px = mt**3 * p0[0] + 3 * mt**2 * t * x1 + 3 * mt * t**2 * x2 + t**3 * x
                    py = mt**3 * p0[1] + 3 * mt**2 * t * y1 + 3 * mt * t**2 * y2 + t**3 * y
                    pts.append((px, py))
                prev_ctrl = (x2, y2)
                cur = (x, y)
        elif cmd in ("Q", "q"):
            while is_num():
                x1, y1, x, y = next_f(), next_f(), next_f(), next_f()
                if cmd == "q":
                    x1 += cur[0]; y1 += cur[1]
                    x += cur[0]; y += cur[1]
                p0 = cur
                for k in range(1, 11):
                    t = k / 10.0
                    mt = 1.0 - t
                    px = mt**2 * p0[0] + 2 * mt * t * x1 + t**2 * x
                    py = mt**2 * p0[1] + 2 * mt * t * y1 + t**2 * y
                    pts.append((px, py))
                prev_ctrl = (x1, y1)
                cur = (x, y)
        elif cmd in ("T", "t"):
            while is_num():
                x, y = next_f(), next_f()
                if cmd == "t":
                    x += cur[0]; y += cur[1]
                if prev_cmd in ("Q", "q", "T", "t"):
                    x1, y1 = 2 * cur[0] - prev_ctrl[0], 2 * cur[1] - prev_ctrl[1]
                else:
                    x1, y1 = cur
                p0 = cur
                for k in range(1, 11):
                    t = k / 10.0
                    mt = 1.0 - t
                    px = mt**2 * p0[0] + 2 * mt * t * x1 + t**2 * x
                    py = mt**2 * p0[1] + 2 * mt * t * y1 + t**2 * y
                    pts.append((px, py))
                prev_ctrl = (x1, y1)
                cur = (x, y)
        elif cmd in ("A", "a"):
            while is_num():
                rx, ry, rot = next_f(), next_f(), next_f()
                large_arc, sweep = int(next_f()), int(next_f())
                x, y = next_f(), next_f()
                if cmd == "a":
                    x += cur[0]; y += cur[1]
                pts.extend(_sample_arc(cur, rx, ry, rot, large_arc, sweep, (x, y)))
                cur = (x, y)
                prev_ctrl = cur
        elif cmd in ("Z", "z"):
            cur = start
            prev_ctrl = cur
            break
        prev_cmd = cmd

    # Convert SVG (x right, y down) -> track plane (x east, z north = -y)
    cleaned: list[tuple[float, float]] = []
    for x, y in pts:
        p = (x, -y)
        if not cleaned or math.hypot(p[0] - cleaned[-1][0], p[1] - cleaned[-1][1]) > 1e-4:
            cleaned.append(p)
    if len(cleaned) > 2 and math.hypot(cleaned[0][0] - cleaned[-1][0], cleaned[0][1] - cleaned[-1][1]) < 1e-3:
        cleaned.pop()
    return cleaned


def load_raw_2d_polyline(
    cid: str,
    geojson_dir: Path,
    tumftm_dir: Path,
    svg_dir: Path,
) -> tuple[list[tuple[float, float]], bool]:
    """Returns (closed 2D polyline [(x, z), ...], preserve_start_index)."""
    if cid in GEOJSON_MAP:
        doc = json.loads((geojson_dir / GEOJSON_MAP[cid]).read_text(encoding="utf-8"))
        coords = doc["features"][0]["geometry"]["coordinates"]
        lat0 = sum(c[1] for c in coords) / len(coords)
        lon0 = sum(c[0] for c in coords) / len(coords)
        cos_lat = math.cos(math.radians(lat0))
        pts = [((c[0] - lon0) * cos_lat * 111320.0, (c[1] - lat0) * 110574.0) for c in coords]
        if len(pts) > 2 and math.hypot(pts[0][0] - pts[-1][0], pts[0][1] - pts[-1][1]) < 1.0:
            pts.pop()
        return pts, True

    if cid in TUMFTM_MAP:
        pts = []
        with (tumftm_dir / TUMFTM_MAP[cid]).open("r", encoding="utf-8") as fp:
            for line in fp:
                line = line.strip()
                if not line or line.startswith("#"):
                    continue
                parts = line.split(",")
                pts.append((float(parts[0]), float(parts[1])))
        if len(pts) > 2 and math.hypot(pts[0][0] - pts[-1][0], pts[0][1] - pts[-1][1]) < 1.0:
            pts.pop()
        return pts, True

    svg_path = svg_dir / SVG_MAP[cid]
    root = ET.fromstring(svg_path.read_text(encoding="utf-8"))
    best_pts: list[tuple[float, float]] = []
    for elem in root.iter():
        if elem.tag.endswith("path") and "d" in elem.attrib:
            cand = parse_svg_path_to_polyline(elem.attrib["d"])
            if len(cand) > len(best_pts):
                best_pts = cand
    if len(best_pts) < 8:
        raise ValueError(f"Failed to parse SVG closed polyline for {cid} ({svg_path})")
    return best_pts, False


# --------------------------------------------------------------------------------------
# Geometry resampling, orientation, elevation/banking interpolation, and compiler check
# --------------------------------------------------------------------------------------
def signed_area_xz(pts: list[tuple[float, float]]) -> float:
    n = len(pts)
    return 0.5 * sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))


def polyline_cumlen(pts: list[tuple[float, float]]) -> list[float]:
    n = len(pts)
    cum = [0.0]
    for i in range(n):
        a, b = pts[i], pts[(i + 1) % n]
        cum.append(cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    return cum


def sample_polyline_at_s(pts: list[tuple[float, float]], cum: list[float], s: float) -> tuple[float, float]:
    total = cum[-1]
    s = s % total
    lo, hi = 0, len(pts) - 1
    while lo < hi:
        mid = (lo + hi + 1) // 2
        if cum[mid] <= s:
            lo = mid
        else:
            hi = mid - 1
    seg_len = max(1e-9, cum[lo + 1] - cum[lo])
    t = (s - cum[lo]) / seg_len
    a, b = pts[lo], pts[(lo + 1) % len(pts)]
    return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)


def resample_uniform_dense(pts: list[tuple[float, float]], count: int = 600) -> list[tuple[float, float]]:
    cum = polyline_cumlen(pts)
    total = cum[-1]
    return [sample_polyline_at_s(pts, cum, total * i / count) for i in range(count)]


def rotate_to_longest_straight(dense: list[tuple[float, float]]) -> list[tuple[float, float]]:
    """Finds the midpoint of the longest low-curvature straight segment to place Start/Finish."""
    n = len(dense)
    curvs = []
    step_k = 3
    for i in range(n):
        p0 = dense[(i - step_k) % n]
        p1 = dense[i]
        p2 = dense[(i + step_k) % n]
        v1 = (p1[0] - p0[0], p1[1] - p0[1])
        v2 = (p2[0] - p1[0], p2[1] - p1[1])
        m1, m2 = math.hypot(*v1), math.hypot(*v2)
        if m1 < 1e-9 or m2 < 1e-9:
            curvs.append(1.0)
        else:
            cos_a = max(-1.0, min(1.0, (v1[0] * v2[0] + v1[1] * v2[1]) / (m1 * m2)))
            curvs.append(math.acos(cos_a))

    # Find longest circular run where angle < 0.045 rad (~2.6 deg)
    best_len = 0
    best_mid = 0
    doubled = curvs + curvs
    run_start = -1
    for i, c in enumerate(doubled):
        if c < 0.055:
            if run_start == -1:
                run_start = i
        else:
            if run_start != -1:
                run_len = min(n, i - run_start)
                if run_len > best_len:
                    best_len = run_len
                    best_mid = (run_start + int(run_len * 0.40)) % n
                run_start = -1
    if run_start != -1:
        run_len = min(n, len(doubled) - run_start)
        if run_len > best_len:
            best_len = run_len
            best_mid = (run_start + int(run_len * 0.40)) % n
    return dense[best_mid:] + dense[:best_mid]


def catmull_rom_3d(p0: tuple[float, float, float], p1: tuple[float, float, float],
                   p2: tuple[float, float, float], p3: tuple[float, float, float], t: float) -> tuple[float, float, float]:
    t2 = t * t
    t3 = t2 * t
    return (
        0.5 * ((2.0 * p1[0]) + (-p0[0] + p2[0]) * t + (2.0 * p0[0] - 5.0 * p1[0] + 4.0 * p2[0] - p3[0]) * t2 + (-p0[0] + 3.0 * p1[0] - 3.0 * p2[0] + p3[0]) * t3),
        0.5 * ((2.0 * p1[1]) + (-p0[1] + p2[1]) * t + (2.0 * p0[1] - 5.0 * p1[1] + 4.0 * p2[1] - p3[1]) * t2 + (-p0[1] + 3.0 * p1[1] - 3.0 * p2[1] + p3[1]) * t3),
        0.5 * ((2.0 * p1[2]) + (-p0[2] + p2[2]) * t + (2.0 * p0[2] - 5.0 * p1[2] + 4.0 * p2[2] - p3[2]) * t2 + (-p0[2] + 3.0 * p1[2] - 3.0 * p2[2] + p3[2]) * t3),
    )


def compile_spline_exact(nodes_xyz: list[tuple[float, float, float]], official_length_m: float, sample_step_m: float = 1.25) -> tuple[float, list[tuple[float, float, float]]]:
    """Exact Python mirror of TrackSplineCompiler.Compile1To1 (sub=64, 2-pass XZ scale, uniform resampling)."""
    n = len(nodes_xyz)

    def measure(pts: list[tuple[float, float, float]]) -> float:
        total = 0.0
        prev = pts[0]
        for seg in range(n):
            p0, p1, p2, p3 = pts[(seg - 1) % n], pts[seg], pts[(seg + 1) % n], pts[(seg + 2) % n]
            for k in range(1, 65):
                cur = catmull_rom_3d(p0, p1, p2, p3, k / 64.0)
                total += math.dist(prev, cur)
                prev = cur
        return total

    def scale_xz(pts: list[tuple[float, float, float]], s: float) -> list[tuple[float, float, float]]:
        cx = sum(p[0] for p in pts) / n
        cz = sum(p[2] for p in pts) / n
        return [(cx + (p[0] - cx) * s, p[1], cz + (p[2] - cz) * s) for p in pts]

    raw_len = measure(nodes_xyz)
    scale = official_length_m / raw_len if official_length_m > 50.0 else 1.0
    scaled = scale_xz(nodes_xyz, scale)
    pass1 = measure(scaled)
    if official_length_m > 50.0 and abs(pass1 - official_length_m) > 0.02:
        scale *= official_length_m / pass1
        scaled = scale_xz(nodes_xyz, scale)

    raw_pts: list[tuple[float, float, float]] = []
    cum = [0.0]
    for seg in range(n):
        p0, p1, p2, p3 = scaled[(seg - 1) % n], scaled[seg], scaled[(seg + 1) % n], scaled[(seg + 2) % n]
        for k in range(64):
            cur = catmull_rom_3d(p0, p1, p2, p3, k / 64.0)
            if raw_pts:
                cum.append(cum[-1] + math.dist(raw_pts[-1], cur))
            raw_pts.append(cur)
    raw_pts.append(raw_pts[0])
    cum.append(cum[-1] + math.dist(raw_pts[-2], raw_pts[-1]))

    total_len = cum[-1]
    sample_count = max(64, int(round(total_len / sample_step_m)))
    exact_step = total_len / sample_count
    samples: list[tuple[float, float, float]] = []
    cur_i = 0
    for s_idx in range(sample_count):
        target_d = s_idx * exact_step
        while cur_i < len(cum) - 2 and cum[cur_i + 1] < target_d:
            cur_i += 1
        seg_l = max(1e-6, cum[cur_i + 1] - cum[cur_i])
        a = (target_d - cum[cur_i]) / seg_l
        pA, pB = raw_pts[cur_i], raw_pts[cur_i + 1]
        samples.append((pA[0] + (pB[0] - pA[0]) * a, pA[1] + (pB[1] - pA[1]) * a, pA[2] + (pB[2] - pA[2]) * a))
    return total_len, samples


def find_2d_crossings(samples: list[tuple[float, float, float]], cell_size: float = 20.0) -> list[tuple[int, int, float]]:
    """Full-resolution O(N) spatial-grid 2D segment intersection check returning [(i, j, abs_dy), ...]."""
    m = len(samples)
    grid: dict[tuple[int, int], list[int]] = {}
    for i in range(m):
        a = samples[i]
        b = samples[(i + 1) % m]
        x0, x1 = (a[0], b[0]) if a[0] <= b[0] else (b[0], a[0])
        z0, z1 = (a[2], b[2]) if a[2] <= b[2] else (b[2], a[2])
        gx0, gx1 = int(math.floor(x0 / cell_size)), int(math.floor(x1 / cell_size))
        gz0, gz1 = int(math.floor(z0 / cell_size)), int(math.floor(z1 / cell_size))
        for gx in range(gx0, gx1 + 1):
            for gz in range(gz0, gz1 + 1):
                grid.setdefault((gx, gz), []).append(i)

    checked: set[tuple[int, int]] = set()
    hits: list[tuple[int, int, float]] = []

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
                p_lo, p_hi = (i, j) if i < j else (j, i)
                # Skip adjacent segments (including wrap-around)
                if p_hi - p_lo <= 1 or (p_lo == 0 and p_hi == m - 1):
                    continue
                if (p_lo, p_hi) in checked:
                    continue
                checked.add((p_lo, p_hi))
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
                hits.append((p_lo, p_hi, abs(ya - yb)))
    return hits


def smooth_dense_polyline(pts: list[tuple[float, float]], passes: int = 2, alpha: float = 0.25) -> list[tuple[float, float]]:
    cur = list(pts)
    n = len(cur)
    for _ in range(passes):
        nxt = []
        for i in range(n):
            p0, p1, p2 = cur[(i - 1) % n], cur[i], cur[(i + 1) % n]
            mx = 0.5 * (p0[0] + p2[0])
            mz = 0.5 * (p0[1] + p2[1])
            nxt.append((p1[0] + (mx - p1[0]) * alpha, p1[1] + (mz - p1[1]) * alpha))
        cur = nxt
    return cur


def eval_periodic_elevation(u: float, anchors: list[tuple[float, float]]) -> float:
    """Smooth periodic cosine interpolation over sorted (u, y_m) anchors in [0, 1)."""
    u = u % 1.0
    pts = sorted(anchors, key=lambda x: x[0])
    if len(pts) == 1:
        return pts[0][1]
    ext = [(pts[-1][0] - 1.0, pts[-1][1])] + pts + [(pts[0][0] + 1.0, pts[0][1])]
    for i in range(len(ext) - 1):
        u0, y0 = ext[i]
        u1, y1 = ext[i + 1]
        if u0 <= u <= u1:
            t = (u - u0) / max(1e-9, u1 - u0)
            s = 0.5 - 0.5 * math.cos(math.pi * t)
            return y0 + (y1 - y0) * s
    return pts[0][1]


def eval_banking_deg(u: float, bank_zones: list[tuple[float, float, float]], signed_curv: float) -> float:
    u = u % 1.0
    for u0, u1, peak in bank_zones:
        if u0 <= u <= u1:
            t = (u - u0) / max(1e-6, u1 - u0)
            return round(peak * math.sin(math.pi * t), 2)
    # Subtle natural road camber / mild banking on corners
    camber = max(-2.5, min(2.5, signed_curv * 140.0))
    return round(camber, 2)


def select_control_nodes_2d(
    dense: list[tuple[float, float]],
    target_n: int,
    official_length_m: float,
    cid: str,
) -> list[tuple[float, float, float]]:
    """
    Selects curvature-adaptive closed-loop 2D control points (plus fractional u) with
    strictly bounded adjacent segment ratios so uniform Catmull-Rom NEVER loops or overshoots.
    """
    m = len(dense)
    cum = polyline_cumlen(dense)
    total = cum[-1]

    # Compute local turning curvature per dense point
    curv = [0.0] * m
    k_win = 4
    for i in range(m):
        p0, p1, p2 = dense[(i - k_win) % m], dense[i], dense[(i + k_win) % m]
        v1 = (p1[0] - p0[0], p1[1] - p0[1])
        v2 = (p2[0] - p1[0], p2[1] - p1[1])
        l1, l2 = math.hypot(*v1), math.hypot(*v2)
        if l1 > 1e-6 and l2 > 1e-6:
            ca = max(-1.0, min(1.0, (v1[0] * v2[0] + v1[1] * v2[1]) / (l1 * l2)))
            curv[i] = math.acos(ca)

    # Combine uniform arc-length weight (72%) + curvature weight (28%) so corners get extra density
    # while segment-length ratio stays bounded (~2.2x max), preventing Catmull-Rom overshoot.
    weights = [1.0 + 3.2 * min(0.8, curv[i]) for i in range(m)]
    cw = [0.0]
    for i in range(m):
        seg_l = math.hypot(dense[(i + 1) % m][0] - dense[i][0], dense[(i + 1) % m][1] - dense[i][1])
        cw.append(cw[-1] + seg_l * weights[i])
    total_w = cw[-1]

    chosen: list[tuple[float, float, float]] = []
    for k in range(target_n):
        target_w = total_w * k / target_n
        lo, hi = 0, m - 1
        while lo < hi:
            mid = (lo + hi + 1) // 2
            if cw[mid] <= target_w:
                lo = mid
            else:
                hi = mid - 1
        dw = max(1e-9, cw[lo + 1] - cw[lo])
        t = (target_w - cw[lo]) / dw
        a, b = dense[lo], dense[(lo + 1) % m]
        x = a[0] + (b[0] - a[0]) * t
        z = a[1] + (b[1] - a[1]) * t
        s_approx = cum[lo] + (cum[lo + 1] - cum[lo]) * t
        chosen.append((x, z, s_approx / total))

    # Scale XZ so raw polyline length ≈ official_length_m and shift node 0 to (0, 0)
    raw_l = polyline_cumlen([(c[0], c[1]) for c in chosen])[-1]
    sc = official_length_m / max(1e-6, raw_l)
    x0, z0 = chosen[0][0], chosen[0][1]
    return [((x - x0) * sc, (z - z0) * sc, u) for (x, z, u) in chosen]


def build_track_dto(
    cid: str,
    spec: dict,
    clim: dict,
    cal_meta: tuple[str, str, str],
    geojson_dir: Path,
    tumftm_dir: Path,
    svg_dir: Path,
) -> dict:
    raw_2d, preserve_start = load_raw_2d_polyline(cid, geojson_dir, tumftm_dir, svg_dir)
    official_len = float(spec["length"])
    target_dir = spec["dir"]

    # Orient polyline to match official direction (except figure-8 Suzuka whose GeoJSON is already verified CW-start)
    if cid != "suzuka":
        area = signed_area_xz(raw_2d)
        is_cw = area < 0.0
        if (target_dir == "CW" and not is_cw) or (target_dir == "CCW" and is_cw):
            raw_2d = [raw_2d[0]] + list(reversed(raw_2d[1:]))

    dense = resample_uniform_dense(raw_2d, 720)
    if not preserve_start:
        dense = rotate_to_longest_straight(dense)

    # Iteratively find an overshoot-free, zero-illegal-crossing control node set
    base_n = max(24, int(spec["nodes"]))
    elev_anchors = spec["elev"]
    chosen_xyz: list[tuple[float, float, float]] = []
    chosen_u: list[float] = []
    compiled_samples: list[tuple[float, float, float]] = []
    compiled_len = official_len

    # Try progressive refinement (increasing node count / gentle relaxation) until crossings == 0 (or Suzuka single overpass |dY|>=5.5m)
    attempts = [
        (base_n, 1, 0.15),
        (base_n + 8, 2, 0.20),
        (base_n + 16, 3, 0.25),
        (max(44, base_n + 20), 4, 0.30),
        (max(52, base_n + 28), 6, 0.35),
        (max(60, base_n + 36), 10, 0.40),
    ]
    success = False
    for n_nodes, sm_passes, sm_alpha in attempts:
        work_dense = smooth_dense_polyline(dense, passes=sm_passes, alpha=sm_alpha)
        # Keep start at index 0 cleanly
        pts_u = select_control_nodes_2d(work_dense, n_nodes, official_len, cid)
        xyz = [(x, eval_periodic_elevation(u, elev_anchors), z) for (x, z, u) in pts_u]
        c_len, samples = compile_spline_exact(xyz, official_len, 1.25)
        crossings = find_2d_crossings(samples)

        if cid == "suzuka":
            # Must have >=1 crossing and ALL crossings must have vertical bridge separation |dY| >= 5.5 m
            if crossings and all(dy >= 5.5 for (_, _, dy) in crossings):
                chosen_xyz, chosen_u, compiled_samples, compiled_len = xyz, [u for (_, _, u) in pts_u], samples, c_len
                success = True
                break
        else:
            if len(crossings) == 0:
                chosen_xyz, chosen_u, compiled_samples, compiled_len = xyz, [u for (_, _, u) in pts_u], samples, c_len
                success = True
                break

    if not success:
        raise RuntimeError(f"Could not produce self-intersection-free spline for {cid} (last crossings={len(crossings)})")

    # Compute curvature at every control node and at every compiled sample to drive kerbs, racing line, braking & DRS zones
    n = len(chosen_xyz)
    node_curvs: list[float] = []
    for i in range(n):
        p0 = chosen_xyz[(i - 1) % n]
        p1 = chosen_xyz[i]
        p2 = chosen_xyz[(i + 1) % n]
        v1 = (p1[0] - p0[0], p1[2] - p0[2])
        v2 = (p2[0] - p1[0], p2[2] - p1[2])
        l1 = max(1e-6, math.hypot(*v1))
        l2 = max(1e-6, math.hypot(*v2))
        t1 = (v1[0] / l1, v1[1] / l1)
        t2 = (v2[0] / l2, v2[1] / l2)
        # Positive signed curvature = RIGHT turn in (+X right, +Z forward)
        cross_y = t1[1] * t2[0] - t1[0] * t2[1]
        avg_l = 0.5 * (l1 + l2)
        node_curvs.append(cross_y / max(10.0, avg_l))

    landmarks_spec = spec.get("landmarks", [])
    used_landmarks: set[int] = set()
    control_nodes_json: list[dict] = []
    base_w = max(10.0, min(15.0, float(spec["width"])))
    is_urban = bool(spec["urban"])
    runoff_def = spec["runoff"]
    bank_zones = spec.get("bank", [])

    for i in range(n):
        x, y, z = chosen_xyz[i]
        u = chosen_u[i]
        sc = node_curvs[i]
        abs_c = abs(sc)
        is_apex = abs_c > 0.0042 and i != 0
        # Slight width tightening inside tight apexes, wider on main straight
        w = max(10.0, min(15.0, base_w + (0.6 if i == 0 else (-0.6 if abs_c > 0.009 else 0.0))))
        bank_deg = eval_banking_deg(u, bank_zones, sc)

        # Racing line hugs inside of turn at apex (+ = right, - = left)
        if abs_c > 0.0035:
            line_off = max(-0.62, min(0.62, (0.58 if sc > 0 else -0.58)))
        else:
            # Anticipate next corner by positioning on outside of next apex
            nxt_sc = node_curvs[(i + 1) % n]
            line_off = max(-0.55, min(0.55, (-0.45 if nxt_sc > 0 else 0.45) if abs(nxt_sc) > 0.004 else 0.0))

        # Kerb assignment
        lk, rk = "None", "None"
        if is_apex:
            if sc > 0:  # right turn: right is inside apex, left is exit outside
                rk = "HighSausage" if abs_c > 0.011 else "LowSawtooth"
                lk = "Flat" if not is_urban else "None"
            else:       # left turn: left is inside apex, right is exit outside
                lk = "HighSausage" if abs_c > 0.011 else "LowSawtooth"
                rk = "Flat" if not is_urban else "None"
        elif abs(node_curvs[(i - 1) % n]) > 0.0055:
            # Corner exit kerb on outside
            prev_sc = node_curvs[(i - 1) % n]
            if prev_sc > 0:
                lk = "LowSawtooth"
            else:
                rk = "LowSawtooth"

        # Nearest landmark matching
        lm_name = f"Setor {1 if u < 0.33 else (2 if u < 0.67 else 3)} — {'Curva' if is_apex else 'Reta'} {i + 1}"
        if i == 0:
            lm_name = landmarks_spec[0][1] if landmarks_spec and landmarks_spec[0][0] <= 0.03 else f"Reta Principal / Largada"
            if landmarks_spec and landmarks_spec[0][0] <= 0.03:
                used_landmarks.add(0)
        else:
            best_lm_i = -1
            best_du = 0.055
            for li, (lu, lname) in enumerate(landmarks_spec):
                if li in used_landmarks:
                    continue
                du = min(abs(u - lu), 1.0 - abs(u - lu))
                if du < best_du:
                    best_du = du
                    best_lm_i = li
            if best_lm_i >= 0:
                lm_name = landmarks_spec[best_lm_i][1]
                used_landmarks.add(best_lm_i)

        def r2(val: float) -> float:
            rv = round(val, 2)
            return 0.0 if rv == 0.0 else rv

        control_nodes_json.append({
            "x": r2(x),
            "y": r2(y),
            "z": r2(z),
            "widthM": r2(w),
            "bankingDeg": r2(bank_deg),
            "racingLineOffsetNormalized": r2(line_off),
            "leftKerb": lk,
            "rightKerb": rk,
            "runoffSurface": runoff_def,
            "landmarkName": lm_name,
            "isCornerApex": bool(is_apex),
        })

    # Compute sample-level curvature on the compiled 1.25m spline for exact Braking Zones & DRS/Mode-X Zones
    ms = len(compiled_samples)
    estep = compiled_len / ms
    s_curv = [0.0] * ms
    win = max(6, int(round(14.0 / estep)))
    for i in range(ms):
        p0 = compiled_samples[(i - win) % ms]
        p1 = compiled_samples[i]
        p2 = compiled_samples[(i + win) % ms]
        v1 = (p1[0] - p0[0], p1[2] - p0[2])
        v2 = (p2[0] - p1[0], p2[2] - p1[2])
        l1, l2 = max(1e-6, math.hypot(*v1)), max(1e-6, math.hypot(*v2))
        t1, t2 = (v1[0] / l1, v1[1] / l1), (v2[0] / l2, v2[1] / l2)
        cross_y = t1[1] * t2[0] - t1[0] * t2[1]
        s_curv[i] = cross_y / max(1e-4, 0.5 * (l1 + l2))

    # Identify top braking zones (local maxima of |curvature| preceded by lower-curvature approach)
    peaks: list[tuple[float, int, float]] = []
    min_sep_idx = max(20, int(round(240.0 / estep)))
    for i in range(ms):
        ac = abs(s_curv[i])
        if ac < 0.0055:
            continue
        # Local maximum over +-15 samples
        is_max = True
        for o in range(-15, 16):
            if abs(s_curv[(i + o) % ms]) > ac + 1e-9:
                is_max = False
                break
        if is_max:
            # Measure approach straightness over preceding 150m
            app_steps = max(10, int(round(150.0 / estep)))
            avg_app = sum(abs(s_curv[(i - k) % ms]) for k in range(12, app_steps)) / max(1, app_steps - 12)
            score = ac / (0.003 + avg_app)
            peaks.append((score, i, s_curv[i]))

    peaks.sort(key=lambda t: t[0], reverse=True)
    selected_peaks: list[tuple[int, float]] = []
    for _, idx_p, sc_val in peaks:
        if all(min(abs(idx_p - sp), ms - abs(idx_p - sp)) >= min_sep_idx for sp, _ in selected_peaks):
            selected_peaks.append((idx_p, sc_val))
        if len(selected_peaks) >= 6:
            break
    if len(selected_peaks) < 3:
        # Fallback evenly spaced corners for very open oval/triangle circuits (e.g. AVUS, Zeltweg)
        for frac in (0.18, 0.50, 0.82):
            idx_f = int(round(frac * ms)) % ms
            selected_peaks.append((idx_f, s_curv[idx_f] if abs(s_curv[idx_f]) > 1e-4 else 0.008))

    selected_peaks.sort(key=lambda t: t[0])
    braking_zones: list[dict] = []
    for zi, (idx_p, sc_val) in enumerate(selected_peaks, start=1):
        entry_m = round(((idx_p * estep) - 35.0) % compiled_len, 1)
        u_p = (idx_p / ms) % 1.0
        cname = f"Curva de Frenagem T{zi}"
        best_du = 0.08
        for lu, lname in landmarks_spec:
            du = min(abs(u_p - lu), 1.0 - abs(u_p - lu))
            if du < best_du:
                best_du = du
                cname = lname
        # Outside of turn holds distance marker boards
        board_side = "Left" if sc_val >= 0.0 else "Right"
        radius_m = 1.0 / max(0.004, abs(sc_val))
        apex_kph = round(max(55.0, min(205.0, math.sqrt(radius_m * 32.0) * 3.6)), 1)
        markers = [300, 200, 150, 100, 50] if apex_kph < 135.0 else [200, 150, 100, 50]
        braking_zones.append({
            "cornerName": cname,
            "cornerEntryDistanceM": entry_m,
            "boardSide": board_side,
            "markerDistancesM": markers,
            "recommendedApexSpeedKphModern": apex_kph,
        })

    # Identify top 2–3 longest low-curvature straights for DRS (2011–2025) & Mode X (2026)
    straights: list[tuple[int, int, int]] = []
    is_str = [abs(c) < 0.0042 for c in s_curv]
    dbl = is_str + is_str
    r_start = -1
    for i, flag in enumerate(dbl):
        if flag and r_start == -1:
            r_start = i
        elif not flag and r_start != -1:
            r_len = min(ms, i - r_start)
            if r_start < ms and r_len * estep >= 280.0:
                straights.append((r_len, r_start % ms, (r_start + r_len) % ms))
            r_start = -1
    straights.sort(key=lambda t: t[0], reverse=True)
    chosen_str: list[tuple[int, int, int]] = []
    for st in straights:
        mid_st = (st[1] + st[0] // 2) % ms
        if all(min(abs(mid_st - ((c[1] + c[0] // 2) % ms)), ms - abs(mid_st - ((c[1] + c[0] // 2) % ms))) > int(round(400.0 / estep)) for c in chosen_str):
            chosen_str.append(st)
        if len(chosen_str) >= 3:
            break
    if not chosen_str:
        chosen_str.append((int(round(min(500.0, compiled_len * 0.14) / estep)), 0, int(round(min(500.0, compiled_len * 0.14) / estep)) % ms))

    active_aero_zones: list[dict] = []
    for azi, (r_len, s_idx, e_idx) in enumerate(chosen_str):
        seg_m = r_len * estep
        pad_start = min(90.0, seg_m * 0.18)
        pad_end = min(130.0, seg_m * 0.22)
        act_start = round((s_idx * estep + pad_start) % compiled_len, 1)
        act_end = round((e_idx * estep - pad_end) % compiled_len, 1)
        det_m = round((act_start - 180.0) % compiled_len, 1)
        zname = "Reta Principal (DRS / Modo X)" if azi == 0 else (f"Reta Oposta #{azi} (DRS / Modo X)" if azi == 1 else "Zona Modo-X 2026")
        active_aero_zones.append({
            "zoneName": zname,
            "detectionDistanceM": det_m,
            "activationStartM": act_start,
            "activationEndM": act_end,
            "enableDrs2011To2025": azi < 2,
            "enableModeX2026": True,
        })

    # Pit Lane cleanly wrapping Start/Finish straight (length ~320-480m depending on circuit length)
    pit_pre = min(320.0, compiled_len * 0.075)
    pit_post = min(280.0, compiled_len * 0.065)
    pit_lane = {
        "entryDistanceM": round(compiled_len - pit_pre, 1),
        "exitDistanceM": round(pit_post, 1),
        "speedLimitKph": float(spec["pit_speed"]),
        "side": spec["pit_side"],
        "lateralOffsetM": round(11.5 if is_urban else 13.5, 1),
    }

    country_en = cal_meta[2]
    country_pt = COUNTRY_PT_BR.get(country_en, country_en)
    alt_m = float(clim.get("altitude_m", 100.0))
    amb_c = float(clim.get("ambient_c", 23.0))
    trk_c = float(clim.get("track_dry_c", 36.0))

    return {
        "trackId": f"{cid}_1_1",
        "ipSafeOfficialNamePtBr": spec["name"],
        "countryPtBr": country_pt,
        "profileCategoryPtBr": spec["cat"],
        "officialLengthMeters": official_len,
        "altitudeMeters": alt_m,
        "ambientTempC": amb_c,
        "trackTempC": trk_c,
        "controlNodes": control_nodes_json,
        "brakingZones": braking_zones,
        "activeAeroZones": active_aero_zones,
        "pitLane": pit_lane,
    }


def main() -> None:
    parser = argparse.ArgumentParser(description="Generate the 75 missing 1:1 F1 tracks in data/tracks/.")
    parser.add_argument("--geojson-dir", default="/tmp/f1_circuits_geojson/circuits")
    parser.add_argument("--tumftm-dir", default="/tmp/tumftm_tracks/tracks")
    parser.add_argument("--svg-dir", default="/tmp/f1_circuits_svg/circuits/black")
    args = parser.parse_args()

    geojson_dir = Path(args.geojson_dir)
    tumftm_dir = Path(args.tumftm_dir)
    svg_dir = Path(args.svg_dir)

    climates = json.loads(CLIMATES_PATH.read_text(encoding="utf-8"))["circuits"]
    cal_meta: dict[str, tuple[str, str, str]] = {}
    for y in range(1950, 2027):
        doc = json.loads((CALENDARS_DIR / f"{y}.json").read_text(encoding="utf-8"))
        for r in doc["rounds"]:
            cal_meta[r["circuitId"]] = (r["circuitName"], r["locality"], r["country"])

    target_cids = sorted(set(cal_meta.keys()) - EXISTING_INTACT_CIDS)
    assert len(target_cids) == 75, f"Expected 75 missing circuits, got {len(target_cids)}"
    assert set(target_cids) == set(CIRCUIT_SPECS.keys()), (
        f"Spec mismatch: missing={set(target_cids) - set(CIRCUIT_SPECS.keys())}, "
        f"extra={set(CIRCUIT_SPECS.keys()) - set(target_cids)}"
    )

    TRACKS_DIR.mkdir(parents=True, exist_ok=True)
    generated = 0
    for cid in target_cids:
        out_name = f"{cid}_1_1.json"
        if out_name in PROTECTED_FILES:
            raise RuntimeError(f"Refusing to overwrite protected file {out_name}")
        dto = build_track_dto(cid, CIRCUIT_SPECS[cid], climates.get(cid, {}), cal_meta[cid], geojson_dir, tumftm_dir, svg_dir)
        out_path = TRACKS_DIR / out_name
        out_path.write_text(json.dumps(dto, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        generated += 1

    print(f"SUCCESS: Generated {generated} 1:1 track files in {TRACKS_DIR} (3 original tracks kept 100% intact; total = {len(list(TRACKS_DIR.glob('*.json')))}).")


if __name__ == "__main__":
    main()
