"""Render archetypes and measured dimensions in metres. Read-only simulation data."""
from dataclasses import dataclass
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def read(path):
    return json.loads((ROOT / path).read_text(encoding='utf-8-sig'))


MANIFEST = read('schemas/art_manifest.json')
ERAS = read('data/eras/eras_1950_2026.json')['eras']
# Visual boundaries are independent of physics era IDs.
BASES = [
    ('01_1950_1959', 1955), ('02_1960_1967', 1965), ('03_1968_1977', 1974),
    ('04_1978_1982', 1981), ('05_1983_1988', 1986), ('06_1989_1997', 1994),
    ('07_1998_2008', 2003), ('08_2009_2013', 2012), ('09_2014_2017', 2016),
    ('10_2018_2021', 2019), ('11_2022_2025', 2024), ('12_2026_active_aero', 2026),
]
GATES = {2008: 'aero_peak', 2022: 'venturi_gen1', 2025: 'venturi_final', 2026: 'active_aero_xz'}
ROAD = {'vw_golf_gti': (1.8, .225, .61), 'stuttgart_gt_clubsport': (1.86, .275, .39),
        'hyperion_valkyrie_track_pro': (2., .30, .39)}


@dataclass(frozen=True)
class Car:
    path: str
    year: int
    width: float
    wb: float
    cg: float
    distribution: float
    rf: float
    rr: float
    tf: float
    tr: float
    collection: bool

    @property
    def id(self):
        return Path(self.path).stem

    @property
    def front(self):
        return -(1 - self.distribution) * self.wb

    @property
    def rear(self):
        return self.distribution * self.wb

    def output(self, mobile):
        return ROOT / self.path.replace('.glb', '_mobile.glb' if mobile else '.glb')


def spec(path, year, collection=False):
    if Path(path).stem in ROAD:
        width, tyre, dist = ROAD[Path(path).stem]
        return Car(path, year, width, 2.636, .52, dist, .322, .322, tyre, tyre, True)
    rules = read(f'data/seasons/{year}.json')['annualRegulationSpec']
    era = ERAS[rules['baseEraIndex']]
    tf, tr = next((tf, tr) for start, tf, tr in (
        (2026, .280, .375), (2017, .305, .405), (1998, .270, .325), (1993, .285, .380),
        (1977, .295, .440), (1968, .245, .405), (1960, .165, .220), (1950, .145, .175)
    ) if year >= start)
    return Car(path, year, rules['chassisWidthM'], rules['wheelbaseM'], era['cgHeightM'],
               era['frontWeightDistribution'], era['wheelRadiusFrontM'], era['wheelRadiusRearM'],
               tf, tr, collection)


CARS = [spec(f'assets/models_3d/f1/eras/era_{name}.glb', y) for name, y in BASES]
CARS += [spec(f'assets/models_3d/f1/{y}/f1_{y}_{name}.glb', y) for y, name in GATES.items()]
for group, entries in MANIFEST['collection_and_exclusive_vehicles'].items():
    for item in entries:
        origin = 1951 if item['vehicle_id'] == 'milano_tipo_159_oro_edition' else 2026
        CARS.append(spec(item['asset_path'], item.get('model_origin_year', origin),
                         group != 'team_merit_reward_vehicles'))
