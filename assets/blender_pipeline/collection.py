"""Coachwork for the four collection vehicles. Profiles are in metres from axle midpoint."""

from math import cos, pi, sin, sqrt

BODY, TRIM, STRIPE = "livery_primary", "livery_secondary", "livery_accent"
ROOT, HEAD, TAIL = "chassis_root", "headlights_emissive", "taillights_emissive"


class Coachwork:
    """Keep profiles independent of the vehicle's front weight distribution."""

    def __init__(self, b, c):
        self.b = b
        self.c = c
        self.origin = (c.front + c.rear) / 2
        self.w = c.width / 2
        self.axle = c.wb / 2
        self.mobile = b.mobile

    def point(self, p):
        return p[0], p[1], p[2] + self.origin

    def panel(self, mat, rings, power=.55, n=28, low=12, node=ROOT, zone=1):
        self.b.loft(node, mat, [(z + self.origin, *r) for z, *r in rings],
                    low if self.mobile else n, power, zone)

    def bead(self, mat, points, radius, node=ROOT, n=9):
        self.b.tube(node, mat, [self.point(p) for p in points], radius,
                    5 if self.mobile else n)

    def bar(self, mat, p, q, radius, node=ROOT, n=12):
        self.b.rod(node, mat, self.point(p), self.point(q), radius, 6 if self.mobile else n)

    def oval(self, mat, p, radii, node=ROOT):
        self.b.ellipsoid(node, mat, self.point(p), radii,
                         10 if self.mobile else 24, 5 if self.mobile else 11)

    def block(self, mat, p, size, node=ROOT, rot=(0, 0, 0), zone=1):
        self.b.box(node, mat, self.point(p), size, rot, zone)


def _haunches(a, hatch, proto, nose, tail):
    """Arch lips follow the actual tyres, with a separate shoulder bead."""
    w, wb = a.w, a.axle
    belt = .87 if hatch else .795 if not proto else .755
    sill = .15 if hatch else .105
    inner = w - max(a.c.tf, a.c.tr) - .028
    # Centre keel narrows into the venturi tunnels on the prototype.
    a.panel(BODY, [
        (nose, 0, .40, inner * .73, .125),
        (nose + .12, 0, .42, inner * .96, .235),
        (-wb, 0, .453, inner, .153 if proto else .29),
        (-.72, 0, .48, inner, .20 if proto else .32),
        (-.25, 0, .47, inner * (.68 if proto else 1), .32),
        (.52, 0, .47, inner * (.75 if proto else 1), .32),
        (wb, 0, .46, inner, .21 if proto else .30),
        (tail - .12, 0, .46, inner, .24),
        (tail, 0, .47, inner * .88, .15),
    ], power=.62 if proto else .40, zone=0)
    a.block("carbon", (0, sill, 0), (inner * 1.96, .046, wb * 2.57))
    for s in (-1, 1):
        def section(z, outside, top, bottom):
            inside = inner - .115
            return z, s * (inside + outside) / 2, (top + bottom) / 2, (outside - inside) / 2, (top - bottom) / 2

        skin = [section(nose + .012, w * .75, .525, .245),
                section(nose + .10, w * .89, .59 if not hatch else .69, sill + .04)]
        for axle, radius in ((-wb, a.c.rf), (wb, a.c.rr)):
            clearance = radius + .052
            skin.append(section(axle - clearance - .012, w - .047, belt - .056, sill))
            lip = []
            count = 8 if a.mobile else 20
            for i in range(count + 1):
                theta = i * pi / count
                z = axle - clearance * cos(theta)
                bottom = radius + clearance * sin(theta)
                top = belt - .036 + (.065 if not hatch else .033) * sin(theta)
                outside = w - .035 + .020 * sin(theta)
                skin.append(section(z, outside, top, bottom))
                lip.append((s * (outside - .011), bottom + .026, z))
            a.bead("carbon" if proto else BODY, lip, .016)
            skin.append(section(axle + clearance + .012, w - .044, belt - .05, sill))
            if axle < 0:
                skin += [section(-.61, w - .05, belt - .028, sill),
                         section(.18, w - (.23 if proto else .057), belt - (.31 if proto else .015),
                                 .34 if proto else sill),
                         section(.73, w - .045, belt, sill)]
        skin += [section(tail - .115, w - .068, belt - .018, .19),
                 section(tail, w - .159, belt - .09, .27)]
        a.panel(BODY, skin, power=.48 if hatch else .61, n=32, low=12)
        a.bead("carbon", [(s * (w - .06), sill + .03, -.91),
                          (s * (w - .038), sill + .012, -.64),
                          (s * (w - .038), sill + .012, .72),
                          (s * (w - .066), sill + .055, .91)], .036)
        a.bead(TRIM if proto else STRIPE, [(s * (w - .031), sill + .049, -.86),
                                            (s * (w - .014), sill + .044, .70),
                                            (s * (w - .042), sill + .112, .89)], .010)
        if proto:
            a.panel("carbon", [(.14, s * .69, .45, .073, .055),
                               (.49, s * .79, .48, .126, .172),
                               (.76, s * .82, .51, .119, .205)], power=.75, n=20, low=8)
            a.bead(TRIM, [(s * .58, .68, -.71), (s * .60, .56, .07),
                          (s * .82, .62, .52), (s * .93, .724, .87)], .022)
        else:
            for z in ((.045, .784) if hatch else (.37,)):
                a.block("chrome", (s * (w - .058), belt - .156, z), (.023, .027, .145))
                if not a.mobile:
                    a.bead("dark", [(s * (w - .075), belt - .08, z + .105),
                                    (s * (w - .053), belt - .26, z + .105),
                                    (s * (w - .055), .27, z + .09)], .004)


def _cabin(a, hatch, proto):
    """Glazing, pillars and contrasting roof cap share profile stations."""
    if hatch:
        stations = [(-.97, .766, .84), (-.78, .748, .981), (-.28, .668, 1.362),
                    (-.16, .664, 1.408), (.31, .665, 1.428), (.97, .665, 1.426),
                    (1.48, .665, 1.416), (1.70, .659, 1.374), (1.927, .730, .849)]
        belt, start, end = .748, 2, 7
    elif proto:
        stations = [(-1.145, .35, .682), (-.807, .467, .799), (-.386, .489, .962),
                    (-.083, .483, 1.044), (.26, .458, 1.071), (.60, .430, 1.020),
                    (1.07, .395, .872), (1.58, .275, .655)]
        belt, start, end = .574, 3, 6
    else:
        stations = [(-.968, .714, .762), (-.708, .731, .94), (-.324, .646, 1.173),
                    (-.112, .618, 1.242), (.27, .614, 1.262), (.58, .617, 1.229),
                    (.878, .617, 1.152), (1.38, .624, .952), (1.82, .673, .825)]
        belt, start, end = .701, 2, 5
    glass = [(z, 0, (belt + top) / 2, width + .055, (top - belt) / 2)
             for z, width, top in stations]
    a.panel("glass", glass, power=.55 if hatch else .77, n=48, low=20)
    roof = [(z, 0, top - .031, width * .972, .059) for z, width, top in stations[start:end + 1]]
    a.panel("carbon" if proto else BODY, roof, n=28)
    for s in (-1, 1):
        a.bead(BODY, [(s * (width + .027), belt + .074, z) for z, width, top in stations], .04)
        for strip in (stations[:start + 1], stations[end:]):
            a.bead(TRIM if proto else BODY,
                   [(s * width * .892, top - .057, z) for z, width, top in strip], .052)
        if not proto:
            z, width, top = stations[4 if hatch else 5]
            # Follow the superellipse of the side glass up to the roof seal.
            exponent = .55 if hatch else .77
            pillar = []
            for t in (-.72, -.46, .0, .42, .65, .82, .94):
                side = (1 - abs(t) ** (2 / exponent)) ** (exponent / 2)
                x = (width + .055) * side
                y = (top + belt + (top - belt) * t) / 2
                pillar.append((s * x, y, z + .063 * t - (.119 if hatch else 0)))
            a.bead("dark", pillar, .044)
            if hatch:
                a.bead(BODY, [(s * .663, 1.331, 1.665), (s * .727, 1.214, 1.668),
                              (s * .743, 1.05, 1.665), (s * .759, .851, 1.622)], .095)
                a.bead("dark", [(s * .761, .856, -.78), (s * .745, .856, .154),
                                (s * .734, .853, .95), (s * .764, .851, 1.551)], .014)
        anchor = .49 if proto else .731
        a.bar("carbon", (s * anchor, belt + .094, -.654), (s * (a.w - .101), belt + .184, -.58), .022)
        a.oval("carbon" if proto else BODY, (s * (a.w - .115), belt + .19, -.586), (.106, .056, .07))
        a.oval("chrome", (s * (a.w - .115), belt + .187, -.544), (.093, .042, .016))
    a.block("dark", (0, belt - .025, -.55), (.90 if proto else 1.23, .12, .324))
    if hatch:
        a.block(BODY, (0, 1.396, 1.699), (1.29, .05, .27), "wing_rear", rot=(.11, 0, 0), zone=3)
        a.block("taillamp", (0, 1.359, 1.808), (.56, .019, .038), TAIL)
    elif proto:
        a.panel("carbon", [(.255, 0, 1.103, .126, .049), (.397, 0, 1.102, .15, .063),
                           (1.14, 0, .926, .117, .097), (1.726, 0, .737, .066, .05)])


def _road(a, hatch, proto):
    nose = -2.14 if hatch else -2.33
    tail = 2.10 if hatch else 2.25
    _haunches(a, hatch, proto, nose, tail)
    _cabin(a, hatch, proto)
    if hatch:
        hood = [(nose, 0, .57, .664, .068), (-2.04, 0, .615, .772, .104),
                (-1.65, 0, .673, .782, .138), (-1.03, 0, .743, .781, .157),
                (-.87, 0, .764, .766, .138)]
    elif proto:
        hood = [(nose, 0, .349, .476, .093), (-2.06, 0, .434, .517, .156),
                (-1.56, 0, .531, .387, .151), (-1.102, 0, .587, .477, .169),
                (-.568, 0, .582, .589, .192)]
    else:
        hood = [(nose, 0, .473, .547, .108), (-2.077, 0, .522, .701, .125),
                (-1.741, 0, .557, .713, .134), (-1.12, 0, .609, .731, .179),
                (-.806, 0, .621, .744, .183)]
    a.panel(BODY, hood, power=.71, zone=0)
    a.panel("carbon", [(nose - .05, 0, .131, .631, .017),
                       (nose + .12, 0, .132, a.w - .028, .033),
                       (nose + .439, 0, .141, a.w - .057, .026)], .58, node="wing_front", zone=2)
    a.panel(BODY, [(nose - .016, 0, .293, .632, .154),
                   (nose + .06, 0, .298, .724, .169),
                   (nose + .21, 0, .324, .748, .175)], .47, zone=0)
    a.panel("dark", [(nose - .035, 0, .338, .494, .125),
                     (nose + .078, 0, .338, .514, .141)], .44)
    for i in range(3 if a.mobile else 7):
        a.block("carbon", (0, .248 + i * (.09 if a.mobile else .03), nose - .036), (.935, .013, .015))
    a.panel(BODY, [(1.09, 0, .65, .532, .125), (1.726, 0, .645, .731, .181),
                   (tail - .061, 0, .628, .745, .159), (tail + .013, 0, .596, .623, .142)])
    a.block("carbon", (0, .235, tail - .062), (1.354, .092, .272))
    for i in range(-3, 4):
        a.block("dark", (.129 * i, .179, tail - .085), (.016, .127, .347), rot=(-.145, 0, 0))
    for s in (-1, 1):
        x = s * (.584 if hatch else .244)
        a.bar("titanium", (x, .302, tail - .164), (x, .302, tail + .094), .064, n=28)
        a.bar("dark", (x, .302, tail + .086), (x, .302, tail + .095), .049, n=24)
        a.panel("dark", [(nose - .043, s * .59, .325, .105, .107),
                         (nose - .029, s * .605, .327, .131, .118),
                         (nose + .082, s * .627, .329, .138, .135)], power=.47, n=20, low=8)
        if hatch:
            a.panel(BODY, [(nose - .062, s * .466, .581, .189, .085),
                           (nose + .019, s * .529, .557, .241, .118),
                           (nose + .18, s * .573, .512, .238, .114)], zone=0)
            a.panel("dark", [(nose - .075, s * .46, .588, .153, .051),
                             (nose - .060, s * .49, .591, .206, .062),
                             (nose + .035, s * .538, .606, .233, .068)], power=.42, n=20, low=8)
            a.bead("headlamp", [(s * .347, .604, nose - .081), (s * .414, .563, nose - .08),
                                 (s * .617, .576, nose - .075), (s * .687, .618, nose - .059)], .012, HEAD)
            a.block("dark", (s * .173, .594, nose - .033), (.35, .104, .073))
            a.block("red", (s * .191, .635, nose - .074), (.376, .015, .019))
            for i in range(3):
                a.bar("headlamp", (s * (.548 + i * .044), .309, nose - .023),
                      (s * (.548 + i * .044), .309, nose - .055), .014, HEAD)
        elif proto:
            a.bead("carbon", [(s * .529, .489, nose - .039), (s * .736, .534, nose + .042),
                              (s * .843, .637, nose + .39)], .068)
            a.bead("headlamp", [(s * .529, .489, nose - .104), (s * .774, .563, nose + .001),
                                (s * .897, .654, nose + .389)], .019, HEAD)
        else:
            a.oval("chrome", (s * .617, .581, nose + .084), (.148, .154, .116))
            a.oval("glass", (s * .617, .587, nose + .051), (.135, .144, .108))
            for i in (-1, 1):
                for j in (-1, 1):
                    a.bar("headlamp", (s * .617 + i * .048, .582 + j * .046, nose),
                          (s * .617 + i * .048, .582 + j * .046, nose - .049), .031, HEAD, n=18)
        for dy in (0, .046):
            a.bead("taillamp", [(s * (.288 if hatch else .008), .61 + dy, tail + .032),
                                (s * .599, .61 + dy, tail + .032),
                                (s * .735, .644 + dy, tail + .006),
                                (s * (a.w - .073), .695 + dy, tail - .196)], .015, TAIL)
        if not hatch:
            a.bead("carbon", [(s * .399, .705, 1.781), (s * .399, .988, 1.963),
                              (s * .399, 1.016, 2.051)], .041, "wing_rear")
            a.block("carbon", (s * (a.w - .124), 1.023, 2.002), (.027, .161, .356),
                    "wing_rear", rot=(-.16, 0, 0), zone=3)
    if hatch:
        a.bar("chrome", (0, .591, nose - .065), (0, .591, nose - .095), .068, n=24)
        a.bar("dark", (0, .591, nose - .092), (0, .591, nose - .099), .055, n=24)
    else:
        a.panel(TRIM if proto else "carbon",
                [(1.832, 0, 1.026, a.w - .112, .014),
                 (1.889, 0, 1.014, a.w - .111, .032),
                 (2.057, 0, 1.016, a.w - .114, .023),
                 (2.153, 0, 1.043, a.w - .116, .008)], .49, node="wing_rear", zone=3)


def _milano(a):
    """Long supercharged bonnet, open cockpit, boat tail and twin exposed exhausts."""
    profile = [
        (-1.891, 0, .537, .216, .254), (-1.828, 0, .545, .285, .31),
        (-1.531, 0, .569, .329, .346), (-1.045, 0, .585, .355, .366),
        (-.445, 0, .583, .388, .367), (-.127, 0, .559, .4, .349),
        (.049, 0, .489, .415, .29), (.18, 0, .425, .412, .211),
        (.65, 0, .422, .409, .219), (.81, 0, .512, .412, .305),
        (1.038, 0, .56, .376, .341), (1.267, 0, .552, .348, .321),
        (1.546, 0, .521, .289, .271), (1.877, 0, .493, .178, .187),
        (2.052, 0, .487, .079, .092), (2.101, 0, .491, .034, .044)
    ]
    a.panel(BODY, profile[:6], .85, 56, 22, zone=0)
    a.panel(BODY, profile[5:], .85, 56, 22)
    a.panel("chrome", [(-1.946, 0, .538, .202, .24), (-1.904, 0, .538, .234, .272),
                       (-1.864, 0, .538, .233, .273)], .87, 48, 18, zone=0)
    a.panel("dark", [(-1.952, 0, .538, .188, .223), (-1.912, 0, .538, .209, .236)],
            .87, 40, 16, zone=0)
    count = 4 if a.mobile else 7
    for i in range(-count, count + 1):
        x = i * .168 / count
        h = .222 * sqrt(1 - (x / .193) ** 2)
        a.bar("chrome", (x, .538 - h, -1.957), (x, .538 + h, -1.957), .006)
    a.oval("leather", (0, .618, .432), (.322, .075, .355))
    a.oval("headlamp", (0, .814, -1.838), (.051, .029, .03), HEAD)
    a.oval("taillamp", (0, .494, 2.106), (.046, .046, .025), TAIL)
    a.panel("glass", [(-.104, 0, .905, .239, .055), (-.057, 0, .943, .273, .116),
                      (.012, 0, .951, .305, .125)], .78)
    a.bead(TRIM, [(0, .821, -1.86), (0, .922, -1.53), (0, .962, -1.05),
                  (0, .962, -.446), (0, .925, -.11)], .022)
    for s in (-1, 1):
        a.panel(BODY, [(-.125, s * .297, .584, .094, .167),
                       (.136, s * .329, .55, .103, .158),
                       (.587, s * .32, .523, .096, .165),
                       (.816, s * .272, .548, .117, .206)], .8)
        a.bead("leather", [(s * .238, .791, -.094), (s * .332, .705, .136),
                           (s * .318, .684, .586), (s * .232, .769, .821)], .029)
        a.b.rod(ROOT, "livery_accent", a.point((s * .363, .568, -.434)),
                a.point((s * .396, .568, -.434)), .123, n=16 if a.mobile else 36, zone=4)
        a.bar("chrome", (s * .296, .722, -.187), (s * .481, .85, -.121), .012)
        a.oval("gold", (s * .488, .861, -.115), (.081, .064, .046))
        a.oval("chrome", (s * .488, .861, -.084), (.069, .054, .022))
        a.bar("chrome", (s * .193, .526, -1.701), (s * .395, .571, -1.748), .018)
        a.panel("gold", [(-1.876, s * .394, .587, .095, .095),
                         (-1.85, s * .394, .587, .107, .107),
                         (-1.759, s * .394, .587, .097, .097),
                         (-1.697, s * .394, .587, .031, .031)], 1, 32, 12)
        a.oval("headlamp", (s * .394, .587, -1.884), (.084, .084, .033), HEAD)
        for axle, radius, width in ((-a.axle, a.c.rf, a.c.tf), (a.axle, a.c.rr, a.c.tr)):
            hub = s * (a.w - width / 2)
            a.bar("metal", (0, radius, axle), (hub, radius, axle), .045, n=18)
            for k in (-1, 1):
                a.bar("titanium", (s * .203, radius + .054, axle + k * .337),
                      (hub, radius + .061, axle), .022)
            a.bar("chrome", (s * .27, .582, axle + .113), (hub, radius - .064, axle), .024)
        for i in range(0, 17, 2 if a.mobile else 1):
            x = s * (.315 + .0039 * i)
            a.bar("dark", (x, .643, -1.512 + .066 * i),
                  (x - s * .045, .766, -1.478 + .066 * i), .015, n=8)
            if not a.mobile:
                a.bar("gold", (x, .643, -1.493 + .066 * i),
                      (x - s * .044, .763, -1.459 + .066 * i), .012, n=8)
        a.bead("chrome", [(s * .292, .492, -.798), (s * .438, .469, -.576),
                          (s * .475, .415, -.318), (s * .482, .389, .783),
                          (s * .475, .393, 1.522), (s * .484, .424, 1.744)], .048, n=20)
        a.bar("dark", (s * .477, .421, 1.731), (s * .485, .426, 1.755), .036, n=18)


def build_collection(b, c):
    car = Coachwork(b, c)
    if c.id == "milano_tipo_159_oro_edition":
        _milano(car)
    elif c.id in ("vw_golf_gti", "stuttgart_gt_clubsport", "hyperion_valkyrie_track_pro"):
        _road(car, c.id == "vw_golf_gti", c.id == "hyperion_valkyrie_track_pro")
    else:
        raise ValueError(f"Unknown collection model {c.id}")
