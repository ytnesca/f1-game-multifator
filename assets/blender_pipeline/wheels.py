"""Rotating wheel assemblies in metres. All profiles revolve around the axle (X)."""

from math import cos, sin, tau


def _tread(year, road, front, half, radius, rim, mobile):
    # Round shoulders inside the envelope of DynamicTires.CreateRubber.
    shoulder = [(.93 * half, rim), (half, .85 * radius), (.93 * half, .98 * radius),
                (.81 * half, radius)]
    if not mobile:
        bead = max(.72 * radius, rim + .006)
        shoulder[1:2] = [(.968 * half, bead), (half, max(.816 * radius, bead + .004)),
                         (.994 * half, .875 * radius), (.975 * half, .944 * radius)]
    profile = [(-x, r) for x, r in shoulder]
    # Road tyres and the grooved formula have circumferential channels.
    # In the first year of that formula only the rears had the fourth groove.
    count = 0
    if road or 1998 <= year <= 2008:
        count = 3 if road or (year == 1998 and front) else 4
    elif year < 1966:
        count = 2
    for i in range(count):
        x = (i - (count - 1) / 2) * .39 * half
        lip = min(.008, half * .068)
        depth = .0055 if year >= 1998 else .0035
        profile.append((x - lip, radius))
        if mobile:
            profile.append((x, radius - depth))
        else:
            profile.extend(((x - lip * .68, radius - depth), (x + lip * .68, radius - depth)))
        profile.append((x + lip, radius))
    return profile + shoulder[::-1]


def _wheel(b, c, side, front):
    year, mobile = c.year, b.mobile
    road = c.collection and year >= 1960
    wire = year < 1960
    cover = year >= 2022 and not road
    r, width, z = (c.rf, c.tf, c.front) if front else (c.rr, c.tr, c.rear)
    h = width / 2
    center = (side * (c.width / 2 - h), r, z)
    node = "wheel_" + ("f" if front else "r") + ("l" if side < 0 else "r")
    inches = 18 if cover or wire else 15 if year < 1966 else 13
    if road:
        inches = 18 if c.id == "vw_golf_gti" else 20
    rim = inches * .0254 / 2
    # Slick tyres can spend the budget saved on channels on a smoother silhouette.
    slick = not road and year >= 1966 and not 1998 <= year <= 2008
    n = (40 if mobile else 80) if slick else (32 if mobile else 64)
    if mobile and 1998 <= year <= 2008:
        n = 28
    spokes_mat = "gold" if year in (1978, 1992, 1995) else "chrome" if year < 1980 or road else "titanium"

    # Local axial offsets are positive outboard on both sides of the car.
    def point(offset, rad=0, angle=0):
        return (center[0] + side * offset, r + rad * cos(angle), z + rad * sin(angle))

    def ring(mat, profile, steps=n):
        if side < 0:
            profile = [(-x, rad) for x, rad in reversed(profile)]
        b.lathe(node, mat, center, profile, n=steps, zone=6)

    def sleeve(mat, x1, x2, inner, outer, steps=n):
        ring(mat, [(x1, inner), (x1, outer), (x2, outer), (x2, inner), (x1, inner)], steps)

    def rod(mat, a, end, thickness, steps=6):
        b.rod(node, mat, a, end, thickness, n=steps, zone=6)

    def block(mat, offset, rad, angle, size):
        b.box(node, mat, point(offset, rad, angle), size, rot=(angle, 0, 0), zone=6)

    ring("rubber", _tread(year, road, front, h, r, rim, mobile))
    sleeve("metal", -.945 * h, .945 * h, rim - .012, rim + .002)
    # Turned outer bead and recessed wheel barrel.
    if mobile and slick and not cover:
        ring("chrome", [(.935 * h, rim + .003), (.961 * h, rim + .005),
                        (.961 * h, rim - .006), (.944 * h, rim - .012)])
    if not mobile:
        ring("chrome", [(.925 * h, rim + .003), (.945 * h, rim + .008),
                        (.961 * h, rim + .006), (.961 * h, rim - .006), (.944 * h, rim - .012)])
        ring("dark", [(.913 * h, rim - .0125), (.819 * h, rim - .0125)])

        if slick and not cover:
            # Moulded sidewall detail on the high-profile racing slicks.
            for offset in (.775, .855):
                ring("rubber", [(.987 * h, (offset + .012) * r), (h, offset * r),
                                (.987 * h, (offset - .012) * r)])

    # Bell, friction surface and curved caliper. Early racing cars have finned drums.
    disc = rim * (.72 if wire else .785)
    face = h * (.18 if wire else .31)
    depth = min(.032, h * .31)
    brake_n = 16 if mobile else 48
    rod("dark", point(-.8 * h), point(face - .002), disc * .63, 12 if mobile else 28)
    sleeve("metal" if year < 1985 or road else "carbon", face - depth, face,
           disc * .59, disc, brake_n)
    if wire:
        if not mobile:
            for j in range(4):
                offset = face - depth * j / 4
                sleeve("titanium", offset - .002, offset, disc, disc + .006, 24)
    else:
        for j in (-1, 0, 1):
            block("red" if road else "gold", face - depth / 2, disc * .90,
                  (-1 if front else 1) * tau / 4 + j * .25, (depth + .017, .044, disc * .27))
        if not mobile and not cover:
            # Two staggered rows of dark drill mouths, recessed behind the spokes.
            for j in range(24):
                angle = j * tau / 24
                radius = disc * (.73 if j % 2 else .87)
                rod("dark", point(face - .001, radius, angle),
                    point(face + .0007, radius, angle), .004, 5)

    if wire:
        # Opposed cross-lacing meets two separate flanges of the centre hub.
        pairs = 12 if mobile else 23
        for j in range(pairs):
            for direction in (-1, 1):
                a = (j + .24 * direction) * tau / pairs
                outer = point(h * (.65 + .10 * direction), rim - .009, a)
                inner = point(h * (.58 - .19 * direction), .033, a + direction * .61)
                wire_mat = "gold" if c.id == "milano_tipo_159_oro_edition" else "chrome"
                rod(wire_mat, inner, outer, .0027 if mobile else .002, 3 if mobile else 5)
        for j in range(3):
            a = j * tau / 3
            rod("chrome", point(.86 * h, .017, a), point(.863 * h, .067, a + .26), .009)
    elif cover:
        # Convex aero disc inside the 18-inch rim, with an exposed centre lock.
        profile = [(.83 * h, rim - .008), (.902 * h, rim * .85), (.936 * h, rim * .54),
                   (.902 * h, .073), (.76 * h, .054), (.61 * h, .042)]
        ring("carbon", profile)
        ring("titanium", [(.912 * h, rim * .81), (.915 * h, rim * .788)])
        if not mobile:
            ring("metal", [(.922 * h, rim * .70), (.923 * h, rim * .688)])
            ring("dark", [(.908 * h, .076), (.882 * h, .068), (.775 * h, .054)])
        for j in range(12):
            block("dark", h * .928, rim * .50, j * tau / 12, (.004, .009, .026))
    else:
        # Cast stars, then swept split spokes on later forged wheels.
        split = year >= 1998 and c.id != "vw_golf_gti"
        count = 5 if road or year <= 1982 else 6 if year < 1998 else 7 if year < 2009 else 9
        if c.id == "stuttgart_gt_clubsport":
            count = 8
        for j in range(count):
            a = j * tau / count
            start = point(h * .58, .031, a)
            if split:
                junction = point(h * .68, rim * .49, a)
                rod(spokes_mat, start, junction, .013, 4 if mobile else 7)
                for d in (-1, 1):
                    tip = point(h * .80, rim - .008, a + .136 * d)
                    rod(spokes_mat, junction, tip, .008, 4 if mobile else 7)
            else:
                tip = point(h * .73, rim - .008, a + (.18 if road else 0))
                thickness = min(.019, h * .21)
                rod(spokes_mat, start, tip, thickness, 6 if mobile else 10)
                if not mobile:
                    offset = thickness * .82
                    rod("metal", point(h * .58 + offset, .039, a),
                        point(h * .73 + offset, rim - .017, a + (.18 if road else 0)), .006)
            if not mobile:
                block("metal", h * .735, rim - .016, a + (.18 if road and not split else 0),
                      (min(.04, .46 * h), .014, .054))

    # The cap, wheel nut and valve stay inside the physical half-width.
    rod("titanium", point(face - .003), point(.765 * h), .045, 12 if mobile else 32)
    rod("chrome" if wire else "gold", point(.73 * h), point(.902 * h), .029, 6)
    rod("dark", point(.90 * h), point(.933 * h), .016, 8 if mobile else 20)
    if not mobile:
        sleeve("chrome", .735 * h, .785 * h, .029, .041, 28)
        rod("metal", point(.884 * h, rim - .009), point(.896 * h, rim - .034), .0035)
        if road:
            for j in range(5):
                a = j * tau / 5
                rod("chrome", point(.767 * h, .036, a), point(.826 * h, .036, a), .006)


def build_wheels(b, c):
    for front in (True, False):
        for side in (-1, 1):
            _wheel(b, c, side, front)
