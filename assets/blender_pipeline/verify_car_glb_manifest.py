"""Audita os GLB de carros no disco. Python 3.10+, sem Blender ou bibliotecas externas.

    python assets/blender_pipeline/verify_car_glb_manifest.py [--json relatorio.json]
"""
import argparse
import json
import math
from pathlib import Path
import struct
import zlib

from car_catalog import CARS, MANIFEST, ROOT

STANDARD = MANIFEST['glb_hierarchy_standard']
ZONES = MANIFEST['livery_uv_mod_templates']['standardized_zones']
EXAMPLES = (
    ('classic', '1955', 'Clássico', 'eras/era_01_1950_1959.glb'),
    ('grooved', '2008', 'Pneus ranhurados', '2008/f1_2008_aero_peak.glb'),
    ('modern', '2025', 'Efeito solo', '2025/f1_2025_venturi_final.glb'),
    ('2026', '2026', 'Aero ativa X/Z', '2026/f1_2026_active_aero_xz.glb'),
)
BUDGET = {'LOD0': (35_000, 75_000), 'LOD_mobile': (10_000, 18_000)}
IDENTITY = ((1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1))


def check(ok, message):
    if not ok:
        raise ValueError(message)


def read_glb(path):
    data = memoryview(path.read_bytes())
    check(data[:7] != b'version', 'ponteiro Git LFS sem conteúdo. Execute git lfs pull')
    magic, version, length = struct.unpack_from('<4sII', data)
    check((magic, version, length) == (b'glTF', 2, len(data)), 'cabeçalho GLB inválido')
    size, kind = struct.unpack_from('<I4s', data, 12)
    check(kind == b'JSON' and size % 4 == 0, 'bloco JSON inválido')
    doc = json.loads(bytes(data[20:20 + size]))
    check(doc['asset']['version'] == '2.0', 'glTF diferente de 2.0')
    count, kind = struct.unpack_from('<I4s', data, 20 + size)
    buf = data[28 + size:]
    check(kind == b'BIN\0' and count == len(buf) and count % 4 == 0, 'bloco BIN inválido')
    buffer, = doc['buffers']
    check('uri' not in buffer and 0 <= count - buffer['byteLength'] <= 3, 'buffer externo ou truncado')
    return doc, buf[:buffer['byteLength']]


def read_values(doc, buf, index, kind):
    """Perfil do exportador glTF do Blender. Inclui atributos intercalados."""
    check(index >= 0, f'índice de accessor inválido {index}')
    a = doc['accessors'][index]
    check(a['type'] == kind and 'sparse' not in a, f'accessor {index} incompatível com {kind}')
    fmt = {'VEC3': {5126: 'fff'}, 'VEC2': {5126: 'ff'},
           'SCALAR': {5121: 'B', 5123: 'H', 5125: 'I'}}[kind]
    check(a['componentType'] in fmt, f'tipo de componente inválido no accessor {index}')
    decoder = struct.Struct('<' + fmt[a['componentType']])
    view = doc['bufferViews'][a['bufferView']]
    start, offset = view.get('byteOffset', 0), a.get('byteOffset', 0)
    stride, count = view.get('byteStride', decoder.size), a['count']
    size = (count - 1) * stride + decoder.size
    check(view['buffer'] == 0 and min(start, offset) >= 0 and count > 0 and stride >= decoder.size
          and offset + size <= view['byteLength'] <= len(buf) - start, f'accessor {index} fora do BIN')
    data = buf[start + offset:start + offset + size]
    if stride == decoder.size:
        return list(decoder.iter_unpack(data))
    return [decoder.unpack_from(data, i * stride) for i in range(count)]


def world_matrix(parent, node):
    if 'matrix' in node:
        # glTF armazena matrizes por coluna.
        check(len(node['matrix']) == 16, 'matriz de transformação inválida')
        columns = [node['matrix'][i:i + 4] for i in range(0, 16, 4)]
    else:
        x, y, z, w = node.get('rotation', (0, 0, 0, 1))
        sx, sy, sz = node.get('scale', (1, 1, 1))
        columns = [
            ((1 - 2*(y*y + z*z))*sx, 2*(x*y + z*w)*sx, 2*(x*z - y*w)*sx, 0),
            (2*(x*y - z*w)*sy, (1 - 2*(x*x + z*z))*sy, 2*(y*z + x*w)*sy, 0),
            (2*(x*z + y*w)*sz, 2*(y*z - x*w)*sz, (1 - 2*(x*x + y*y))*sz, 0),
            (*node.get('translation', (0, 0, 0)), 1),
        ]
    return tuple(tuple(sum(a*b for a, b in zip(row, col)) for col in columns) for row in parent)


def signed_area(a, b, c):
    return (b[0] - a[0])*(c[1] - a[1]) - (b[1] - a[1])*(c[0] - a[0])


def separated(t, other):
    """Eixo separador de uma aresta de t. Permite arestas e vértices compartilhados."""
    for i in range(3):
        a, b = t[i - 1], t[i]
        if (signed_area(a, b, other[0]) <= 1e-13 and signed_area(a, b, other[1]) <= 1e-13
                and signed_area(a, b, other[2]) <= 1e-13):
            return True
    return False


def zone_index(u, v):
    if v >= .75:
        return 6
    return min(2, int(3 * u)) + (3 if v >= .375 else 0)


def add_uv(grid, a, b, c, name, channel, counts):
    # Grade global por GLB. Compara também ilhas de malhas e materiais diferentes.
    area = signed_area(a, b, c)
    if abs(area) <= 1e-13:
        raise ValueError(f'{name} com triângulo UV{channel} degenerado')
    t = (a, b, c) if area > 0 else (a, c, b)
    x0, y0 = min(a[0], b[0], c[0]), min(a[1], b[1], c[1])
    x1, y1 = max(a[0], b[0], c[0]), max(a[1], b[1], c[1])
    if channel == 0:
        zone = zone_index(x0, y0)
        if zone != zone_index(x1, y1):
            raise ValueError(f'{name} cruza os limites entre zonas de pintura')
        counts[zone] += 1
    item = x0, y0, x1, y1, t, name
    for x in range(int(x0 * 256), math.ceil(x1 * 256)):
        for y in range(int(y0 * 256), math.ceil(y1 * 256)):
            cell = grid.setdefault((x, y), [])
            for l, d, r, u, other, owner in cell:
                if x0 >= r or y0 >= u or x1 <= l or y1 <= d:
                    continue
                # Compare apenas na primeira célula comum ao par.
                if x > int(max(x0, l)*256) or y > int(max(y0, d)*256):
                    continue
                if not separated(t, other) and not separated(other, t):
                    raise ValueError(f'sobreposição UV{channel} entre {name} e {owner} perto de {a}')
            cell.append(item)


def primitive_bounds(doc, buf, prim, world, grids, counts, name):
    attr = prim['attributes']
    for semantic in ('POSITION', 'TEXCOORD_0', 'TEXCOORD_1'):
        check(semantic in attr, f'{name} sem {semantic}')
    check(prim.get('mode', 4) == 4, f'{name} não triangulado')
    vertices = read_values(doc, buf, attr['POSITION'], 'VEC3')
    uv = read_values(doc, buf, attr['TEXCOORD_0'], 'VEC2')
    ao = read_values(doc, buf, attr['TEXCOORD_1'], 'VEC2')
    check(len(vertices) == len(uv) == len(ao), f'{name} com canais UV incompletos')
    for channel in (uv, ao):
        check(all(0 <= u <= 1 and 0 <= v <= 1 for u, v in channel), f'{name} com UV fora de 0..1')
    indices = (read_values(doc, buf, prim['indices'], 'SCALAR') if 'indices' in prim
               else [(i,) for i in range(len(vertices))])
    check(len(indices) % 3 == 0 and max(indices)[0] < len(vertices), f'{name} com índices inválidos')
    for off in range(0, len(indices), 3):
        i, j, k = indices[off][0], indices[off+1][0], indices[off+2][0]
        add_uv(grids[0], uv[i], uv[j], uv[k], name, 0, counts)
        add_uv(grids[1], ao[i], ao[j], ao[k], name, 1, counts)
    # Os min/max declarados no accessor não bastam para provar a escala em metros.
    used = [vertices[i] for (i,) in set(indices)]
    bounds = []
    for a, b, c, d in world[:3]:
        axis = [a*x + b*y + c*z + d for x, y, z in used]
        check(all(map(math.isfinite, axis)), f'{name} com coordenada inválida')
        bounds.append((min(axis), max(axis)))
    return bounds, len(indices) // 3


def audit(path, car, lod):
    doc, buf = read_glb(path)
    grids = ({}, {})
    counts = [0] * 7
    nodes, parents, pivots = {}, {}, {}
    triangles = 0
    clearcoat = False
    emissive = set()

    def visit(index, parent, chain):
        nonlocal triangles, clearcoat
        node = doc['nodes'][index]
        name = node.get('name', f'#{index}')
        check(name not in parents, f'nó repetido ou ciclo na hierarquia de {name}')
        parents[name] = chain
        world = world_matrix(parent, node)
        pivots[name] = tuple(row[3] for row in world[:3])
        boxes = []
        if 'mesh' in node:
            for prim in doc['meshes'][node['mesh']]['primitives']:
                material = doc['materials'][prim['material']]
                check('pbrMetallicRoughness' in material, f'{name} sem PBR')
                coat = material.get('extensions', {}).get('KHR_materials_clearcoat', {})
                clearcoat |= coat.get('clearcoatFactor', 0) > 0
                if max(material.get('emissiveFactor', [0])) > 0:
                    emissive.update((*chain, name))
                box, n = primitive_bounds(doc, buf, prim, world, grids, counts, name)
                boxes.append(box)
                triangles += n
        for child in node.get('children', []):
            box = visit(child, world, (*chain, name))
            if box:
                boxes.append(box)
        nodes[name] = [(min(v[0] for v in axis), max(v[1] for v in axis)) for axis in zip(*boxes)]
        return nodes[name]

    scene = doc['scenes'][doc.get('scene', 0)]
    for root in scene['nodes']:
        visit(root, IDENTITY, ())
    # A função recursiva retém os buffers e as duas grades até o próximo ciclo de GC.
    del visit
    required = set(STANDARD['required_monoposto_nodes'])
    if car.collection:
        required.update(STANDARD['required_road_and_collection_car_nodes'])
        check({'headlights_emissive', 'taillights_emissive'} <= emissive, 'faróis ou lanternas sem emissão')
    missing = required - nodes.keys()
    check(not missing, f'nós ausentes na cena ativa {sorted(missing)}')
    for name in required - {'chassis_root'}:
        check('chassis_root' in parents[name], f'{name} fora de chassis_root')
    for name in required - {'halo', 'wing_front', 'wing_rear'}:
        check(nodes[name], f'{name} sem geometria')
    if not car.collection:
        for i, since in enumerate((1950, 1950, 1968, 1968, 1950, 2018)):
            if car.year >= since:
                check(counts[i], f'zona UV0 vazia {ZONES[i]}')
        for name, since in [('halo', 2018), ('wing_front', 1968), ('wing_rear', 1968)]:
            check(bool(nodes[name]) == (car.year >= since), f'{name} incompatível com {car.year}')
        for name, wing, since in [('rear_wing_flap', 'wing_rear', 2011), ('front_wing_flap', 'wing_front', 2026)]:
            if car.year >= since:
                check(nodes.get(name) and wing in parents[name], f'{name} ausente ou fora de {wing}')
    check(clearcoat, 'clearcoat automotivo ausente')
    lo, hi = BUDGET[lod]
    check(lo <= triangles <= hi, f'{triangles} triângulos fora de {lo}–{hi} ({lod})')

    wheel_names = ('wheel_fl', 'wheel_fr', 'wheel_rl', 'wheel_rr')
    wheels = [nodes[name] for name in wheel_names]
    centers = [[(l + h)/2 for l, h in box] for box in wheels]
    for name, center in zip(wheel_names, centers):
        check(math.dist(center, pivots[name]) <= .015, f'pivô de {name} a mais de 15 mm do centro da roda')
    fl, fr, rl, rr = centers
    check(fl[0] < fr[0] and rl[0] < rr[0] and max(fl[2], fr[2]) < min(rl[2], rr[2]),
          'eixos FL/FR/RL/RR incompatíveis com frente -Z')
    boxes = [box for box in nodes.values() if box]
    width = max(b[0][1] for b in boxes) - min(b[0][0] for b in boxes)
    check(min(b[1][0] for b in boxes) >= min(w[1][0] for w in wheels) - 0.08
          and max(b[1][1] for b in boxes) > max(w[1][1] for w in wheels), 'vertical incompatível com +Y')
    left, right = rl[2] - fl[2], rr[2] - fr[2]
    check(max(abs(left - car.wb), abs(right - car.wb)) <= car.wb * .04,
          f'wheelbaseM {left:.3f}/{right:.3f}, esperado {car.wb:.3f} ±4%')
    check(abs(width - car.width) <= car.width * .04,
          f'chassisWidthM {width:.3f}, esperado {car.width:.3f} ±4%')
    return dict(lod=lod, triangles=triangles, wheelbaseM=round((left+right)/2, 5),
                chassisWidthM=round(width, 5), nodes=len(nodes), bytes=path.stat().st_size,
                uv0Triangles=dict(zip(ZONES, counts)))


def check_template(path, model, result):
    data = path.read_bytes()
    check(data.startswith(b'\x89PNG\r\n\x1a\n'), 'assinatura PNG ausente. Verifique o Git LFS')
    offset, tag = 8, None
    chunks, metadata = [], {}
    while offset < len(data):
        length, tag = struct.unpack_from('>I4s', data, offset)
        end = offset + length + 8
        crc, = struct.unpack_from('>I', data, end)
        check(crc == zlib.crc32(data[offset+4:end]), 'CRC de PNG inválido')
        if tag == b'tEXt':
            key, value = data[offset+8:end].split(b'\0', 1)
            metadata[key] = value.decode('latin1')
        if tag == b'IDAT':
            chunks.append(data[offset+8:end])
        offset = end + 4
    check(tag == b'IEND' and data[12:16] == b'IHDR', 'PNG incompleto')
    size = struct.unpack_from('>II', data, 16)
    check(size == (4096, 4096), 'resolução esperada de 4096 × 4096')
    check(data[24:29] == bytes([8, 2, 0, 0, 0]), 'esperado PNG RGB 8 bits sem entrelaçamento')
    # Uma linha RGB com um byte de filtro, inclusive para linhas preenchidas por uma cor sólida.
    raw_size = size[1] * (1 + 3 * size[0])
    stream = zlib.decompressobj()
    raw = stream.decompress(b''.join(chunks), raw_size + 1)
    check(stream.eof and len(raw) == raw_size, 'pixels PNG incompletos')
    check(metadata.get(b'Source') == Path(model).name, f'fonte UV diferente de {model}')
    counts = {item['id']: item['triangles'] for item in json.loads(metadata.get(b'UV0', '[]'))}
    if result:
        check(counts == result['uv0Triangles'], 'guia com contagem de faces diferente do GLB')
    return dict(size=size, model=model, bytes=len(data))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--json', type=Path, help='arquivo do relatório de auditoria')
    args = parser.parse_args()
    errors, cars, templates = [], {}, {}

    expected = {entry['asset_path'] for group in MANIFEST['collection_and_exclusive_vehicles'].values()
                for entry in group}
    expected.update({
        'assets/models_3d/f1/2008/f1_2008_aero_peak.glb',
        'assets/models_3d/f1/2022/f1_2022_venturi_gen1.glb',
        'assets/models_3d/f1/2025/f1_2025_venturi_final.glb',
        'assets/models_3d/f1/2026/f1_2026_active_aero_xz.glb',
    })
    paths = {car.path for car in CARS}
    for i in range(1, 13):
        prefix = f'assets/models_3d/f1/eras/era_{i:02d}_'
        if not any(path.startswith(prefix) for path in paths):
            errors.append(f'Base ausente no catálogo {prefix}*.glb')
    if len(paths) != 30 or len(CARS) != 30 or not expected <= paths:
        errors.append(f'Catálogo incompleto ({len(paths)}/30). Ausentes do manifesto {sorted(expected - paths)}')
    for car in CARS:
        for lod, suffix in [('LOD0', '.glb'), ('LOD_mobile', '_mobile.glb')]:
            rel = car.path.removesuffix('.glb') + suffix
            try:
                result = cars[rel] = audit(ROOT / rel, car, lod)
                print(f"OK  {rel}  {result['triangles']} tri  "
                      f"entre-eixos {result['wheelbaseM']:.3f} m  largura {result['chassisWidthM']:.3f} m")
            except (OSError, ValueError, KeyError, IndexError, TypeError, struct.error) as exc:
                errors.append(f'{rel} — {exc}')
    for era, _, _, filename in EXAMPLES:
        model = 'assets/models_3d/f1/' + filename
        rel = MANIFEST['livery_uv_mod_templates']['template_directory'] + f'uv_{era}.png'
        try:
            templates[rel] = check_template(ROOT / rel, model, cars.get(model))
        except (OSError, ValueError, KeyError, TypeError, struct.error, zlib.error) as exc:
            errors.append(f'{rel} — {exc}')
    total = sum(r['bytes'] for r in [*cars.values(), *templates.values()])
    if total > MANIFEST['storage_and_variant_targets']['mobile_modular']['max_total_disk_bytes']:
        errors.append('Pacote de carros excede o teto modular de 30 GB')
    if args.json:
        report = dict(cars=cars, templates=templates, bytes=total, failures=errors)
        args.json.write_text(json.dumps(report, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
    for msg in errors:
        print('FALHA', msg)
    print(f'{len(cars)}/60 GLB, {len(templates)}/4 templates, {total} bytes, {len(errors)} falhas')
    return int(bool(errors))


if __name__ == '__main__':
    raise SystemExit(main())
