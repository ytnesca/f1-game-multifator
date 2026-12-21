"""Desenha os UV0 exportados sem espelhar V. Requer Pillow 10+.

    python assets/blender_pipeline/generate_uv_templates.py
    python assets/blender_pipeline/generate_uv_templates.py --glb modelo.glb --output guia.png
"""
import argparse
from collections import Counter
from functools import lru_cache
import json
from math import sqrt
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont, PngImagePlugin

from verify_car_glb_manifest import (EXAMPLES, IDENTITY, MANIFEST, ROOT, ZONES, read_glb,
                                     read_values, world_matrix, zone_index)


SIZE = 4096
PAINT = 3072
COLUMN = SIZE / 3
ROW = PAINT // 2
SCALE = 2
OUTPUT = ROOT / MANIFEST['livery_uv_mod_templates']['template_directory']
LABELS = ('BICO', 'CAPÔ E LATERAIS', 'ASA DIANTEIRA', 'ASA TRASEIRA', 'NÚMERO', 'HALO')
COLORS = ((66, 209, 252), (78, 233, 178), (255, 171, 74),
          (255, 103, 113), (250, 223, 95), (188, 156, 255))
PAPER, WHITE, MUTED = (12, 19, 31), (237, 246, 255), (159, 182, 204)


def mix(a, b, weight):
    return tuple(round(x + (y - x) * weight) for x, y in zip(a, b))


@lru_cache(maxsize=30)
def face(style, size):
    file = ROOT / f'src/F1Sim.GodotClient/ui/themes/Barlow-{style}.ttf'
    return ImageFont.truetype(str(file), size) if file.exists() else ImageFont.load_default(size)


def label(draw, x, y, text, style, size, width, color=WHITE, anchor='lm'):
    font = face(style, size)
    length = draw.textlength(text, font)
    if length > width:
        font = face(style, max(10, int(size * width / length)))
    draw.text((x, y), text, fill=color, font=font, anchor=anchor)


def triangles(path):
    doc, buf = read_glb(path)

    def visit(index, parent):
        node = doc['nodes'][index]
        world = world_matrix(parent, node)
        if 'mesh' in node:
            for prim in doc['meshes'][node['mesh']]['primitives']:
                if prim.get('mode', 4) != 4:
                    raise ValueError('O guia requer malhas trianguladas')
                attributes = prim['attributes']
                uv = read_values(doc, buf, attributes['TEXCOORD_0'], 'VEC2')
                pos = read_values(doc, buf, attributes['POSITION'], 'VEC3')
                points = [tuple(a*x + b*y + c*z + d for a, b, c, d in world[:3]) for x, y, z in pos]
                indices = ([i for i, in read_values(doc, buf, prim['indices'], 'SCALAR')]
                           if 'indices' in prim else list(range(len(points))))
                material = doc['materials'][prim['material']].get('name', '').lower()
                for i in range(0, len(indices), 3):
                    ids = indices[i:i + 3]
                    yield [uv[j] for j in ids], [points[j] for j in ids], material
        for child in node.get('children', []):
            yield from visit(child, world)

    for root in doc['scenes'][doc.get('scene', 0)]['nodes']:
        yield from visit(root, IDENTITY)


def section(draw, index, uv_faces):
    x0 = round((index % 3) * COLUMN * SCALE)
    x1 = round((index % 3 + 1) * COLUMN * SCALE)
    y0 = (index // 3) * ROW * SCALE
    y1 = y0 + ROW * SCALE
    color = COLORS[index]
    if not uv_faces:
        color = mix(PAPER, color, .45)
    background = mix(PAPER, color, .055)
    draw.rectangle((x0, y0, x1, y1), fill=background)
    for step in range(1, 16):
        line = mix(PAPER, color, .19 if step % 4 == 0 else .10)
        x = x0 + (x1-x0)*step/16
        y = y0 + (y1-y0)*step/16
        draw.line((x, y0, x, y1), fill=line, width=SCALE)
        draw.line((x0, y, x1, y), fill=line, width=SCALE)
    if not uv_faces:
        center = (x0 + x1) // 2
        label(draw, center, (y0 + y1)//2 - 54*SCALE, LABELS[index], 'Bold',
              60*SCALE, x1-x0, color, 'mm')
        label(draw, center, (y0 + y1)//2 + 25*SCALE, 'Sem malha nesta versão', 'Medium',
              44*SCALE, x1-x0, MUTED, 'mm')
        return

    # Conta arestas no plano UV, inclusive quando uma costura subdivide os índices do GLB.
    edges = Counter()
    fill = mix(PAPER, color, .34)
    for face in uv_faces:
        points = [(u * SIZE * SCALE, v * SIZE * SCALE) for u, v in face]
        draw.polygon(points, fill=fill)
        for a, b in zip(points, points[1:] + points[:1]):
            edges[(a, b) if a < b else (b, a)] += 1
    wire = mix(PAPER, color, .56)
    for segment, count in edges.items():
        if count > 1:
            draw.line(segment, fill=wire, width=SCALE)
    for segment, count in edges.items():
        if count == 1:
            draw.line(segment, fill=color, width=2*SCALE)


def shaded(points, zone, material):
    if zone == 6:
        color = (56, 69, 87) if 'rubber' in material else (122, 144, 169)
        if any(name in material for name in ('metal', 'titanium', 'chrome')):
            color = (194, 213, 228)
    else:
        color = COLORS[zone]
    a, b, c = points
    x, y, z = (t - s for s, t in zip(a, b))
    u, v, w = (t - s for s, t in zip(a, c))
    nx, ny, nz = y*w - z*v, z*u - x*w, x*v - y*u
    length = sqrt(nx*nx + ny*ny + nz*nz) or 1
    light = abs(.53*nx + .76*ny - .36*nz) / length
    return mix(PAPER, color, .40 + .60*light)


def profile(image, polygons):
    # Vista lateral (+X), com o bico à esquerda e as cores das áreas pintáveis.
    w, h = 1536 * SCALE, 485 * SCALE
    side = Image.new('RGB', (w, h), PAPER)
    draw = ImageDraw.Draw(side)
    z0 = min(z for _, points, _ in polygons for x, y, z in points)
    z1 = max(z for _, points, _ in polygons for x, y, z in points)
    y0 = min(y for _, points, _ in polygons for x, y, z in points)
    y1 = max(y for _, points, _ in polygons for x, y, z in points)
    scale = min((w-2)/(z1-z0), (h-2)/(y1-y0))
    for _, points, color in sorted(polygons, key=lambda p: p[0]):
        coords = [(w/2 + (z-(z0+z1)/2)*scale, h/2 - (y-(y0+y1)/2)*scale) for x, y, z in points]
        draw.polygon(coords, fill=color)
    image.paste(side.resize((w//SCALE, h//SCALE), Image.Resampling.LANCZOS), (108, PAINT + 325))


def legend(image, title, subtitle, faces):
    draw = ImageDraw.Draw(image)
    draw.line((1750, 3170, 1750, 4000), fill=(46, 64, 88), width=4)
    label(draw, 100, 3286, title, 'BlackItalic', 174, 410)
    label(draw, 560, 3240, subtitle, 'Bold', 73, 1070)
    label(draw, 560, 3330, 'UV0    /    4096 × 4096 PX', 'Medium', 48, 1070, MUTED)
    draw.line((110, 3910, 1640, 3910), fill=(46, 64, 88), width=4)
    draw.polygon(((110, 3980), (150, 3960), (150, 4000)), fill=MUTED)
    label(draw, 183, 3978, 'FRENTE', 'Bold', 41, 500, MUTED)
    label(draw, 1640, 3978, 'F1 SIM   /   PERFIL LATERAL', 'Bold', 41, 900, MUTED, 'rm')
    label(draw, 1860, 3230, 'ZONAS DE PINTURA', 'BlackItalic', 81, 1930)
    for i, name in enumerate(LABELS):
        x, y = 1860 + 723*(i%3), 3398 + 238*(i//3)
        color = COLORS[i] if faces[i] else MUTED
        draw.polygon(((x+18, y), (x+124, y), (x+106, y+86), (x, y+86)), fill=color)
        label(draw, x+61, y+42, f'{i+1:02d}', 'BlackItalic', 54, 78, PAPER, 'mm')
        label(draw, x+156, y+42, name, 'Bold', 54, 514, WHITE if faces[i] else MUTED)
        label(draw, x+2, y+142, ZONES[i] if faces[i] else 'Sem malha nesta versão',
              'Medium', 42, 666, MUTED)
    draw.line((1860, 3910, 3980, 3910), fill=(46, 64, 88), width=4)
    label(draw, 1860, 3978, 'Pinte em outra camada e oculte este guia antes de exportar a textura.',
          'Medium', 51, 2110)


def render(path, output, title, subtitle):
    faces = [[] for _ in ZONES]
    polygons = []
    for uv, points, material in triangles(path):
        zone = zone_index(*uv[0])
        if zone < 6:
            faces[zone].append(uv)
        depth = sum(p[0] for p in points) / 3
        polygons.append((depth, points, shaded(points, zone, material)))
    paint = Image.new('RGB', (SIZE*SCALE, PAINT*SCALE), PAPER)
    draw = ImageDraw.Draw(paint)
    for index, group in enumerate(faces):
        section(draw, index, group)
    image = Image.new('RGB', (SIZE, SIZE), PAPER)
    image.paste(paint.resize((SIZE, PAINT), Image.Resampling.LANCZOS))
    profile(image, polygons)
    legend(image, title, subtitle, faces)

    info = PngImagePlugin.PngInfo()
    info.add_text('Source', path.name)
    info.add_text('UV0', json.dumps([
        dict(id=name, triangles=len(faces[i]), u=[(i%3)/3, (i%3 + 1)/3],
             v=[(i//3)*.375, (i//3 + 1)*.375]) for i, name in enumerate(ZONES)
    ]))
    output.parent.mkdir(parents=True, exist_ok=True)
    image.save(output, 'PNG', pnginfo=info)
    print(f'{output}  {path.name}  {[len(group) for group in faces]}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--glb', type=Path, help='modelo da coleção com atlas UV0 de seis zonas')
    parser.add_argument('--output', type=Path, help='destino PNG do modelo selecionado')
    parser.add_argument('--title', help='ano ou versão a exibir na legenda')
    args = parser.parse_args()
    if args.glb:
        target = args.output or args.glb.with_name(f'uv_{args.glb.stem}.png')
        if target.suffix.lower() != '.png':
            parser.error('O arquivo de saída deve ter extensão .png')
        render(args.glb, target, args.title or 'UV0', args.glb.stem)
    elif args.output or args.title:
        parser.error('--output e --title requerem --glb')
    else:
        for key, year, subtitle, filename in EXAMPLES:
            render(ROOT / 'assets/models_3d/f1' / filename, OUTPUT / f'uv_{key}.png', year, subtitle)


if __name__ == '__main__':
    main()
