"""Parametric solids, in road coordinates (+Y up, -Z forward). No Blender globals."""
from dataclasses import dataclass
from math import cos, sin, tau, dist, hypot, copysign
from itertools import accumulate


def sub(a, b):
    return tuple(x-y for x, y in zip(a, b))


def cross(a, b):
    x, y, z = a
    u, v, w = b
    return (y*w-z*v, z*u-x*w, x*v-y*u)


def unit(v):
    d = hypot(*v)
    return tuple(x/d for x in v)


def rotation(point, rot):
    x, y, z = point
    a, b, c = rot
    y, z = y*cos(a)-z*sin(a), y*sin(a)+z*cos(a)
    x, z = x*cos(b)+z*sin(b), z*cos(b)-x*sin(b)
    return x*cos(c)-y*sin(c), x*sin(c)+y*cos(c), z


@dataclass
class Island:
    node: str
    mat: str
    zone: int
    vertices: list
    faces: list
    corners: list
    weight: float
    smooth: bool
    rect: tuple = ()
    ao: tuple = ()


def partition(parts, x, y, w, h):
    """Weighted binary atlas. Every island, including closures, gets its own gutter."""
    if len(parts) == 1:
        pad = min(.0015, .065*w, .065*h)
        parts[0].rect = (x+pad, y+pad, w-2*pad, h-2*pad)
        return
    weights = list(accumulate(p.weight for p in parts))
    cut = min(range(len(parts)-1), key=lambda i: abs(weights[i] - weights[-1]*.5))
    split = weights[cut]/weights[-1]
    if w >= h:
        partition(parts[:cut+1], x, y, w*split, h)
        partition(parts[cut+1:], x+w*split, y, w*(1-split), h)
    else:
        partition(parts[:cut+1], x, y, w, h*split)
        partition(parts[cut+1:], x, y+h*split, w, h*(1-split))


class Builder:
    def __init__(self, mobile):
        self.mobile = mobile
        self.pivots = {}
        self.parts = []

    def pivot(self, name, parent, xyz):
        if name in self.pivots or (parent and parent not in self.pivots):
            raise ValueError(f'Invalid joint {parent} / {name}')
        self.pivots[name] = parent, xyz

    def pack(self):
        # UV1 uses the full atlas in surface-area order, independent of paint boundaries.
        partition(sorted(self.parts, key=lambda p: -p.weight), 0, 0, 1, 1)
        for p in self.parts:
            p.ao = p.rect
        for zone in range(7):
            patches = [p for p in self.parts if p.zone == zone]
            if patches:
                box = ((zone % 3)/3, (zone//3)*.375, 1/3, .375) if zone < 6 else (0, .75, 1, .25)
                partition(sorted(patches, key=lambda p: -p.weight), *box)

    def _patch(self, parent, mat, zone, points, faces, uv, weight, smooth=True):
        if not mat.startswith('livery_') and zone not in (4, 5):
            zone = 6
        self.parts.append(Island(parent, mat, zone, points, faces, uv, max(.003, weight)**.75, smooth))

    def box(self, parent, mat, center, size, rot=(0, 0, 0), zone=1):
        for axis in range(3):
            a, b = (axis+1)%3, (axis+2)%3
            for side in (-1, 1):
                pts = []
                for u, v in ((-1,-1), (1,-1), (1,1), (-1,1)):
                    p = [0.]*3
                    p[axis], p[a], p[b] = side*size[axis]/2, side*u*size[a]/2, v*size[b]/2
                    pts.append(tuple(i+j for i, j in zip(center, rotation(p, rot))))
                self._patch(parent, mat, zone, pts, [(0,1,2), (0,2,3)],
                            [(0,0),(1,0),(1,1),(0,0),(1,1),(0,1)], size[a]*size[b], False)

    def _sweep(self, parent, mat, zone, rings, ends=()):
        # Circular seam shares spatial vertices, but not loop UVs. Map v by ring spacing.
        n = len(rings[0])
        lines = [sum(map(dist, a, b))/n for a, b in zip(rings, rings[1:])]
        travel = [0, *accumulate(lines)]
        length = travel[-1]
        perimeter = sum(dist(row[i-1], p) for row in rings for i, p in enumerate(row))/len(rings)
        faces, uv = [], []
        for row in range(len(rings)-1):
            v, t = travel[row]/length, travel[row+1]/length
            for i in range(n):
                j, k = row*n+i, row*n+(i+1)%n
                faces.extend(((j,k,k+n), (j,k+n,j+n)))
                u, s = i/n, (i+1)/n
                uv.extend(((u,v),(s,v),(s,t),(u,v),(s,t),(u,t)))
        self._patch(parent, mat, zone, [p for ring in rings for p in ring],
                    faces, uv, perimeter*length)
        for end, pole in enumerate(ends):
            row = rings[-1 if end else 0]
            hub = pole or tuple(sum(a)/n for a in zip(*row))
            pts = [(0.5+.5*cos(tau*i/n), .5+.5*sin(tau*i/n)) for i in range(n)]
            faces, uv = [], []
            for i in range(n):
                j, k = (i, (i+1)%n) if end else ((i+1)%n, i)
                faces.append((n, j, k))
                uv.extend(((.5,.5), pts[j], pts[k]))
            area = sum(hypot(*cross(sub(p,hub), sub(row[i-1],hub)))/2 for i,p in enumerate(row))
            self._patch(parent, mat, zone, row+[hub], faces, uv, area, bool(pole))

    def loft(self, parent, mat, rings, n=16, power=1., zone=1, axis='z', tilt=0.):
        def signed(x):
            return copysign(abs(x)**power, x) if abs(x) > 1e-12 else 0.
        circle = [(signed(cos(tau*i/n)), signed(sin(tau*i/n))) for i in range(n)]
        def point(z, u, v):
            if axis == 'z':
                return u,v,z
            return (z,u,v) if axis == 'x' else (v,z,u)
        rows = [[point(z, a+rx*u+tilt*ry*v, b+ry*v) for u,v in circle] for z,a,b,rx,ry in rings]
        self._sweep(parent, mat, zone, rows, (None, None))

    def lathe(self, parent, mat, center, profile, n=48, zone=6):
        x, y, z = center
        circle = [(cos(tau*i/n), sin(tau*i/n)) for i in range(n)]
        rows = [[(x+dx,y+r*u,z+r*v) for u,v in circle] for dx,r in profile]
        self._sweep(parent, mat, zone, rows)

    def ellipsoid(self, parent, mat, center, radii, n=16, steps=8, zone=1):
        x, y, z = center
        a, b, c = radii
        rows = []
        for j in range(1, steps):
            t = tau*j/(2*steps)
            rows.append([(x+a*sin(t)*cos(tau*i/n), y+b*sin(t)*sin(tau*i/n), z-c*cos(t))
                         for i in range(n)])
        self._sweep(parent, mat, zone, rows, ((x,y,z-c), (x,y,z+c)))

    def rod(self, parent, mat, p1, p2, radius, n=8, zone=1):
        self.tube(parent, mat, [p1, p2], radius, n, zone)

    def tube(self, parent, mat, points, radius, n=8, zone=1):
        # Transport the cross-section along the centreline without rolling at bends.
        circle = [(radius*cos(tau*i/n),radius*sin(tau*i/n)) for i in range(n)]
        rows, a = [], None
        for i, p in enumerate(points):
            t = unit(sub(points[min(i+1, len(points)-1)], points[max(0,i-1)]))
            if a is None or hypot(*cross(t,a)) < .0001:
                a = (1,0,0) if abs(t[0]) < .9 else (0,1,0)
            b = unit(cross(t,a))
            a = cross(b,t)
            rows.append([tuple(p[k]+u*a[k]+v*b[k] for k in range(3)) for u,v in circle])
        self._sweep(parent, mat, zone, rows, (None,None))
