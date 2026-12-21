"""Blender 5.3 headless exporter. See README.md for regeneration and audit commands."""
import argparse
from array import array
from collections import defaultdict
from math import pi
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from car_catalog import CARS
from mesh_builder import Builder, sub
from wheels import build_wheels
from cockpit import rig, interior, safety, ROOT
from collection import build_collection
from aero import build_aero


def build(c, mobile):
    b = Builder(mobile)
    seat, height = rig(b,c)
    build_wheels(b,c)
    interior(b,c,seat,height)
    if c.collection:
        build_collection(b,c)
    else:
        from monocoque import build_formula
        build_formula(b,c,seat,height)
        safety(b,c,seat,height)
        build_aero(b,c)
    b.pack()
    return b


# Standalone studio finishes. In-game, named livery materials take the season's constructor paint.
PAINTS = {
    1950: 'ac1428 f5e5bb 242324', 1951: 'bd8435 542929 e0bb62', 1955: 'a8b4b9 90212e ffffff',
    1965: '024831 f6ca36 f5ebce', 1974: 'ef711f 181f2c ffffff', 1978: '18191c 9b7428 e7c173',
    1981: 'f3f2de 127959 d92639', 1986: 'ffe038 134c9a f8fafa', 1988: 'f6f4eb f33825 e32420',
    1992: '183295 ffcf13 faf7ee', 1994: 'ec5029 172343 dee5f2', 1995: '1672bf 50cba7 f5f7ee',
    2003: '234478 c5dffa fd9828', 2004: 'd71526 f7f7f3 202128', 2005: '3596d3 ffd324 153276',
    2008: 'cb1937 fafafa 12191e', 2009: 'fffdf9 282932 ceff22', 2012: '20282d d09231 e94729',
    2016: 'babfbd 202128 35baa3', 2019: 'ea591b 1c293f 71a1f8', 2020: '172727 393c42 25dec1',
    2022: '268476 163432 dbff43', 2023: '152249 e82c39 ffb624', 2024: '143881 0484c7 84ddf8',
    2025: 'e12734 371927 ffd157', 2026: 'ff681b 152438 41f5d6',
    'vw_golf_gti': 'c61431 272831 f73743', 'stuttgart_gt_clubsport': '99bf40 151c24 191916',
    'hyperion_valkyrie_track_pro': '134741 152321 c9eb4d',
}
FINISHES = {
    'metal': ('78818d', .81, .34), 'carbon': ('252931', .25, .39), 'glass': ('152635', .54, .115),
    'rubber': ('272629', .02, .75), 'dark': ('0e1116', .19, .52), 'red': ('b4101e', .29, .36),
    'chrome': ('e1ebf2', .94, .155), 'titanium': ('494d56', .73, .28), 'gold': ('e6a742', .78, .31),
    'headlamp': ('ddf6ff', .16, .13), 'taillamp': ('ff1020', .13, .18), 'leather': ('452824', .04, .56)
}


def material(c, name):
    import bpy
    paint = name.startswith('livery_')
    if paint:
        palette = PAINTS.get(c.id, PAINTS[c.year]).split()
        color = palette[['livery_primary', 'livery_secondary', 'livery_accent'].index(name)]
        metal, rough = .34, .25
    else:
        color, metal, rough = FINISHES[name]
    rgba = [((v/255+.055)/1.055)**2.4 if v>10 else v/3294.6 for v in bytes.fromhex(color)] + [1.]
    m = bpy.data.materials.new(name)
    m.diffuse_color = rgba
    inputs = m.node_tree.nodes.get('Principled BSDF').inputs
    inputs['Base Color'].default_value = rgba
    inputs['Roughness'].default_value = rough
    inputs['Metallic'].default_value = metal
    if paint or name == 'carbon':
        inputs['Coat Weight'].default_value = .88 if paint else .17
        inputs['Coat Roughness'].default_value = .13 if paint else .37
    if name in ('headlamp','taillamp'):
        inputs['Emission Color'].default_value = rgba
        inputs['Emission Strength'].default_value = 2.
    return m


def blender(p):
    # Blender uses +Z up, glTF exporter rotates back to +Y.
    return p[0], -p[2], p[1]


def make_mesh(name, parts, pivot, mats):
    import bpy
    mesh = bpy.data.meshes.new(name)
    slots = {}
    vertices, faces = [], []
    indices, smooth = array('i'), array('b')
    uv, ao = array('f'), array('f')
    for p in parts:
        if p.mat not in slots:
            slots[p.mat] = len(slots)
            mesh.materials.append(mats[p.mat])
        offset = len(vertices)
        vertices.extend(blender(sub(v,pivot)) for v in p.vertices)
        faces.extend((a+offset,b+offset,c+offset) for a,b,c in p.faces)
        indices.extend([slots[p.mat]]*len(p.faces))
        smooth.extend([p.smooth]*len(p.faces))
        x,y,w,h = p.rect
        ax,ay,aw,ah = p.ao
        for u,v in p.corners:
            uv.extend((x+w*u, 1-y-h*v))
            ao.extend((ax+aw*u, 1-ay-ah*v))
    mesh.from_pydata(vertices, [], faces)
    mesh.polygons.foreach_set('material_index', indices)
    mesh.polygons.foreach_set('use_smooth', smooth)
    for channel, data in [('UV0',uv), ('UV1',ao)]:
        mesh.uv_layers.new(name=channel, do_init=False).uv.foreach_set('vector',data)
    mesh.update()
    return mesh


def export(c, mobile):
    import bpy
    bpy.data.batch_remove(list(bpy.data.objects)+list(bpy.data.meshes)+list(bpy.data.materials))
    b = build(c, mobile)
    nodes = {}
    for name, (parent, pos) in b.pivots.items():
        ob = bpy.data.objects.new(name, None)
        bpy.context.scene.collection.objects.link(ob)
        nodes[name] = ob
        if parent:
            ob.parent = nodes[parent]
            ob.location = blender(sub(pos, b.pivots[parent][1]))
        if name == 'driver_number_badge':
            ob.rotation_euler[2] = -pi/2
    root = nodes[ROOT]
    for key, value in dict(chassisWidthM=c.width, wheelbaseM=c.wb, seasonYear=c.year,
                           cgHeightM=c.cg, frontWeightDistribution=c.distribution,
                           lod='LOD_mobile' if mobile else 'LOD0').items():
        root[key] = value
    mats = {s:material(c,s) for s in sorted({p.mat for p in b.parts})}
    groups = defaultdict(list)
    for p in b.parts:
        name = 'geometry_'+p.node
        if p.node.startswith('wheel_') and p.mat == 'rubber':
            name = 'tire_'+p.node
        if p.node == 'halo' and p.mat == 'titanium' and max(abs(v[0]) for v in p.vertices)<.065:
            name = 'halo_center'
        groups[p.node, name].append(p)
    for (parent,name), parts in groups.items():
        mesh = make_mesh(name,parts,b.pivots[parent][1],mats)
        ob = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(ob)
        ob.parent = nodes[parent]
    path = c.output(mobile)
    path.parent.mkdir(parents=True, exist_ok=True)
    result = bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', export_yup=True,
        export_animations=False, export_extras=True, export_texcoords=True, export_materials='EXPORT',
        export_cameras=False, export_lights=False)
    if 'FINISHED' not in result:
        raise RuntimeError(str(path))
    print(f'OK {path.name} {sum(len(p.faces) for p in b.parts)} tris {path.stat().st_size} B',flush=True)


if __name__ == '__main__':
    import bpy
    if bpy.app.version[:2] != (5,3):
        raise RuntimeError('Use Blender 5.3.x')
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--only', choices=[c.id for c in CARS])
    cli.add_argument('--lod', choices=['pc','mobile','both'], default='both')
    args = cli.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    for car in CARS:
        if args.only and args.only != car.id:
            continue
        for mobile in (False,True):
            if args.lod in ('both', 'mobile' if mobile else 'pc'):
                export(car,mobile)
