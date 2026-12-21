"""Season-dependent wing and flow-control assemblies. Distances in metres.

The front and rear assemblies inherit the damage nodes. The bargeboards are
attached to the survival cell, so losing the nose does not hide them.
"""
from math import sin, pi


FRONT, REAR = 'wing_front', 'wing_rear'
PRIMARY, SECONDARY, ACCENT = 'livery_primary', 'livery_secondary', 'livery_accent'
CARBON = 'carbon'


def _blade(b, node, mat, span, y, z, chord, slope, zone, *,
           sweep=0., lift=0., arch=0., taper=0., start=0., side=0, thick=.012):
    """Swept inverted airfoil, either full span or one half outboard of start."""
    steps = 4 if b.mobile else (8 if side else 10)
    rings = []
    stations = range(steps + 1) if side else range(-steps, steps + 1)
    for i in stations:
        u = abs(i / steps)
        x = side * (start + u * (span - start)) if side else span * i / steps
        height = y + lift * u**3 + arch * sin(pi * u)**2
        rings.append((x, height, z + sweep * u*u,
                      thick * (1 - .28 * u*u), .5 * chord * (1 - taper*u*u)))
    if side == -1:
        rings.reverse()
    b.loft(node, mat, rings, n=8 if b.mobile else 16, power=.79,
           zone=zone, axis='x', tilt=slope)


def _front_wing(b, c):
    y = c.year
    early = y < 1983
    venturi = y >= 2022
    active = y >= 2026
    # Max half-span excludes space for footplates and the rolled edge.
    if y < 1978:
        half = .715
    elif early:
        half = .683 if y == 1978 else .655
    elif y < 2009:
        half = .703
    elif 2014 <= y <= 2016:
        half = .773
    elif 2017 <= y <= 2018:
        half = .875
    else:
        half = .84 if active else .96
    half = min(c.width * .5 - .041, half)
    z = c.front - (.545 if early else .742 if y >= 2009 else .672)
    h = .201 if y < 1978 else .141 if early else .105
    raised = 2005 <= y <= 2008
    if raised:
        h += .049
    sweep = .022 if y < 1990 else .038 if y < 2017 else .104
    rise = .072 if venturi else .026 if y >= 1990 else 0.
    arch = -.025 if raised else .018 if y >= 2009 else 0.
    # Central spoon, outwash and later Venturi-era rolled wingtips.
    if y == 2004:
        sweep, rise, arch = .045, .058, .023
    elif y == 2020:
        sweep, rise, arch = .086, .002, .046
    elif y == 2022:
        sweep, rise, arch = .097, .102, -.009
    elif y == 2023:
        sweep, rise, arch = .112, .078, -.022
    elif active:
        sweep, rise, arch = .057, .044, -.011
    elif venturi:
        arch = -.032
    chord = .225 if early else .174 if y >= 2009 else .202
    _blade(b, FRONT, PRIMARY, half, h, z, chord, .19, 2, sweep=sweep, lift=rise,
           arch=arch, taper=.15, thick=.018)

    # Central nose pylons and outboard adjustment points.
    for s in (-1, 1):
        x = s * (.102 if y >= 1990 else .087)
        tip = c.front - (.38 if early else .586)
        top = .39 if 1990 <= y < 2014 else .231
        b.loft(FRONT, CARBON if y >= 1983 else PRIMARY,
               [(h, z + .033, x, .048, .012),
                (h + (top - h)*.40, (z+tip)*.5, x, .042, .01),
                (top, tip, .74*x, .063, .016)],
               n=6 if b.mobile else 12, power=.57, zone=2, axis='y')
    flaps = (1 if y < 1994 else 2 if y <= 2008 else 3 if y <= 2013
             else 4 if y <= 2021 else 2 if active else 3)
    flap_chord = .119 if flaps == 1 else .085 if flaps == 2 else .069 if flaps == 3 else .055
    start = .128 if y < 2009 else .247 if y <= 2021 else .121
    z0 = z + .465 * chord + .46 * flap_chord
    h0 = h + .044
    pitch = .38 if y < 2009 else .58
    if active:
        b.pivot('front_wing_flap', FRONT, (0., h0, z0))
    for s in (-1, 1):
        for j in range(flaps):
            mat = ACCENT if j == flaps-1 else SECONDARY if j == 0 else CARBON
            _blade(b, 'front_wing_flap' if active else FRONT, mat,
                   half, h0 + j*.033, z0 + j*.80*flap_chord, flap_chord, pitch, 2,
                   sweep=sweep*.58, lift=rise*.58, arch=arch-.007,
                   taper=.16, start=start+.012*j, side=s, thick=.009)
        # Outboard hinges and inboard actuator bearings for X/Z.
        if active:
            b.rod(FRONT, 'titanium', (s*(start-.012), h0, z0),
                  (s*(half+.017), h0, z0), .009, n=8 if b.mobile else 14, zone=2)
        # A pair of metal tie bars under the unsupported inboard tips.
        x = s * (start + .048)
        b.rod('front_wing_flap' if active else FRONT, 'titanium',
              (x, h0, z0) if active else (x, h + .008, z+.066),
              (x, h0 + (flaps-1)*.033, z0 + (flaps-1)*.80*flap_chord),
              .007, n=6 if b.mobile else 10, zone=2)
        leading = z + sweep - .50 * chord
        trailing = z0 + (flaps-.25)*flap_chord*.80 + .58*sweep
        bottom = .052 if y >= 1983 else h-.073
        upper = h0 + .033*(flaps-1) + .58*rise + (.056 if early else .082)
        edge = half * s
        # Tapered upright with a cut-back trailing corner and carbon skid shoe.
        rings = []
        for t, r in ((0., .21), (.12, .40), (.45, .76), (.79, 1.), (.95, .96), (1., .61)):
            a = .5 * (upper-bottom) * r
            rings.append((leading+(trailing-leading)*t, edge, bottom+a, .009, a))
        b.loft(FRONT, SECONDARY, rings, n=8 if b.mobile else 16, power=.43, zone=2)
        b.box(FRONT, CARBON, (edge, bottom, .5*(leading+trailing)),
              (.066, .012, trailing-leading), zone=2)
        if not b.mobile:
            b.tube(FRONT, ACCENT, [(x_, y_+a, z_) for z_, x_, y_, _, a in rings],
                   .006, n=8, zone=2)
            for i in (1, 3, 4):
                length, _, height, _, _ = rings[i]
                b.rod(FRONT, 'titanium', (edge, height, length),
                      (edge+s*.013, height, length), .009, n=10, zone=2)

        # Cascades ahead of the front tyre wake.
        if 2001 <= y <= 2018:
            for j in range(2 if y == 2008 or y >= 2011 else 1):
                _blade(b, FRONT, PRIMARY if not j else ACCENT, half,
                       upper - .080 + j*.052, leading+.088, .109, .38, 2,
                       start=half - (.193 if y == 2008 else .121), side=s,
                       lift=.021, sweep=.033, thick=.009)
        if y >= 2022:
            # Upturned lip at the leading corner, transitioning into the endplate.
            b.tube(FRONT, ACCENT, [(s*(half-.103), h+rise*.65, z+sweep-.068),
                                   (s*(half-.041), h+rise-.006, z+sweep-.076),
                                   (edge, h+rise+.019, z+sweep-.045),
                                   (edge, upper-.048, trailing-.085)],
                   .012, n=6 if b.mobile else 12, zone=2)
    if y == 2008:
        # The bridge wing crosses above the nose to feed the outer cascades.
        _blade(b, FRONT, SECONDARY, half, .482, z-.006, .096, .27, 2,
               sweep=.083, lift=-.176, arch=-.047, taper=.19)


def _rear_wing(b, c):
    y = c.year
    early = y < 1978
    drs = y >= 2011
    ground_effect = 2022 <= y <= 2025
    active = y >= 2026
    # Wing span and reference plane reflect successive technical regulations.
    if early:
        half, h, overhang = .611, 1.062, .34
    elif y < 1983:
        half, h, overhang = .541, .839, .402
    elif y == 1988:
        half, h, overhang = .487, .838, .371
    elif y < 1998:
        half, h, overhang = .487, .884 if y < 1995 else .808, .40
    elif y < 2009:
        half, h, overhang = .475, .805, .309 if y >= 2005 else .369
    elif y <= 2016:
        half, h, overhang = .365, .852, .332
    elif y <= 2018:
        half, h, overhang = .465, .737, .316
    elif y < 2022:
        half, h, overhang = .512, .803, .319
    else:
        half, h, overhang = (.458, .759, .327) if active else (.507, .785, .346)
    z = c.rear + overhang
    curve = .097 if y == 2022 else .069 if ground_effect else .041 if drs else 0.
    bow = -.031 if y == 2023 else -.022 if y == 2025 else -.012 if drs else .0
    blade_chord = .312 if early else .246 if not drs else .214
    _blade(b, REAR, PRIMARY, half, h, z, blade_chord, .33, 3,
           lift=curve, arch=bow, taper=.29 if ground_effect else .06, thick=.023)
    # DRS rotates about the upper trailing edge, keeping the actuator stationary.
    flap_z, flap_h = z + .167, h + .102
    flap = 'rear_wing_flap' if drs else REAR
    hinge_y = flap_h + (.124 if active else .041)
    hinge_z = flap_z + (.164 if active else .071)
    if drs:
        b.pivot(flap, REAR, (0., hinge_y, hinge_z))
    _blade(b, flap, SECONDARY, half-.004, flap_h, flap_z, .151, .59, 3,
           lift=.015 if ground_effect else 0., taper=.06, thick=.017)
    _blade(b, flap, ACCENT, half-.004, flap_h+.044, flap_z+.074, .023, .59, 3,
           lift=.015 if ground_effect else 0., thick=.008)
    if 1983 <= y <= 1994 or active:
        # Multi-plane rear stack, with a second moving slot for X/Z in 2026.
        _blade(b, flap, PRIMARY, half-.006, flap_h+.094, flap_z+.124,
               .087, .74, 3, thick=.012)
    if not early:
        _blade(b, REAR, CARBON, half-.003, .44, z+.051, .150, .37, 3,
               arch=-.036, taper=.13, thick=.019)
    for s in (-1, 1):
        if early:
            b.rod(REAR, 'chrome', (s*.236, .32, c.rear),
                  (s*.393, h, z), .018, n=8 if b.mobile else 16, zone=3)
            b.rod(REAR, 'metal', (s*.113, .293, c.rear+.212),
                  (s*.393, h, z), .011, n=6 if b.mobile else 12, zone=3)
        else:
            x = s * (.073 if y < 2014 else .104)
            b.loft(REAR, CARBON,
                   [(.24, c.rear+.072, x, .132, .022), (.37, z-.088, x, .109, .018),
                    (.45, z+.021, x, .077, .012), (h-.096, z+.048, x, .048, .009),
                    (h, z+.013, x, .069, .014)],
                   n=6 if b.mobile else 14, power=.62, zone=3, axis='y')
        # Profile the endplate around each flap, keeping a clear slot gap.
        x = s * half
        top = flap_h + (.16 if active or 1983 <= y <= 1994 else .076)
        base = h-.083 if early else .405
        lip = z + (.20 if active or 1983 <= y <= 1994 else .12)
        rings = [(base, z+.076, x*.984, .066, .009),
                 (base+.039, z+.056, x*.988, .099, .011)]
        if not early:
            rings.append((.548, z+.068, x*.994, .132, .009))
        rings.extend([(h-.023, z+.019, x, .173, .011),
                      (h+.041, z+.037, x, .211, .012),
                      (top-.035, lip-.029, x, .182, .011),
                      (top, lip, x, .107, .009)])
        b.loft(REAR, PRIMARY, rings, n=6 if b.mobile else 14,
               power=.52 if ground_effect else .38, zone=3, axis='y')
        if drs:
            b.rod(REAR, 'metal', (x-s*.038, hinge_y, hinge_z),
                  (x+s*.016, hinge_y, hinge_z), .014, n=8 if b.mobile else 16, zone=3)
        if not b.mobile:
            b.tube(REAR, ACCENT, [(x_, y_, z_-r) for y_, z_, x_, r, _ in rings],
                   .007, n=8, zone=3)
            if 1998 <= y < 2022:
                for j in range(3 if y < 2014 else 5):
                    b.box(REAR, CARBON, (x+s*.011, h+.089-.019*j, z+.006),
                          (.005, .008, .177), rot=(-.15, 0., 0.), zone=3)
        if y >= 2019:
            b.box(REAR, 'taillamp', (x, base+.121, z+.191),
                  (.019, .127, .016), rot=(.36, 0., 0.), zone=3)
    if drs:
        b.pivot("drs_actuator", REAR, (0., h, z))
        # Small hydraulic pod and polished pushrod over the centreline.
        b.loft("drs_actuator", CARBON, [(z-.11, 0., h+.018, .011, .023),
                              (z-.04, 0., h+.053, .038, .081),
                              (z+.028, 0., h+.091, .027, .069),
                              (z+.095, 0., h+.127, .018, .022)],
               n=8 if b.mobile else 16, zone=3)
        b.rod("drs_actuator", 'chrome', (0., h+.127, z+.089), (0., hinge_y, hinge_z),
              .01, n=8 if b.mobile else 16, zone=3)


def _bargeboards(b, c):
    """Curved turning vanes downstream of the front axle, before the intakes."""
    y = c.year
    count = 1 if y < 2005 else 3 if y == 2008 or y >= 2017 else 2
    end = -.131 if y < 2009 else -.086
    start = c.front + .477
    for s in (-1, 1):
        for i in range(count):
            sections = []
            length = (end - start) * (1 - .145*i)
            for u in (0., .15, .43, .70, .90, 1.):
                height = (.286 if y == 2008 else .248) * (.52 + .48*sin(pi*u)) / (1+.41*i)
                x = .255 + (.35 + .044*i) * u**1.62 + i*.037
                sections.append((end-length*(1-u), s*x, .077+height*.5,
                                 .009, height*.5))
            b.loft('chassis_root', CARBON if i else SECONDARY, sections,
                   n=6 if b.mobile else 12, power=.39, zone=1)
            if not b.mobile:
                b.tube('chassis_root', ACCENT if i == 0 else CARBON,
                       [(x, h+r, z) for z, x, h, _, r in sections], .007, n=8, zone=1)
        b.loft('chassis_root', CARBON, [(start, .265*s, .079, .041, .009),
                                        (start+.164, .334*s, .076, .104, .011),
                                        (end-.196, .449*s, .069, .203, .012),
                                        (end, .541*s, .069, .257, .012)],
               n=6 if b.mobile else 12, power=.46, zone=1)
        if y == 2008:
            # Twin horns above the sidepod shoulders.
            _blade(b, 'chassis_root', PRIMARY, .694, .326, -.018, .171, .56, 1,
                   start=.342, side=s, lift=.134, sweep=.154, taper=.52)


def build_aero(b, c):
    """Leave both damage locators empty on the pre-wing generations."""
    if c.year < 1968:
        return
    _front_wing(b, c)
    _rear_wing(b, c)
    if 1998 <= c.year <= 2021:
        _bargeboards(b, c)
