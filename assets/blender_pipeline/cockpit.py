"""Cockpit furniture and movable joints shared by single seaters and collection cars."""
from math import cos, sin, pi, tau

ROOT = 'chassis_root'
PRIMARY, SECONDARY, ACCENT = 'livery_primary', 'livery_secondary', 'livery_accent'


def rig(b, c):
    # Model origin at the simulated centre of gravity. Modelling coordinates start at road level.
    b.pivot(ROOT, None, (0,c.cg,0))
    center = (c.front+c.rear)*.5
    saloon = c.collection and c.year >= 1960
    classic = c.year < 1960
    seat = center + (.44 if classic else .21 if saloon else -.14 if c.year < 1978 else -.19)
    h = .85 if saloon else .75 if classic else .52 if c.year < 1978 else .615
    for prefix, z, radius, width in [('f',c.front,c.rf,c.tf), ('r',c.rear,c.rr,c.tr)]:
        for s, side in [(-1,'l'), (1,'r')]:
            b.pivot('wheel_'+prefix+side, ROOT, (s*(c.width-width)/2, radius,z))
    b.pivot('steering_wheel', ROOT, (0,h,seat-.32))
    b.pivot('driver_seat', ROOT, (0,h-.15,seat))
    b.pivot('wing_front', ROOT, (0,.16,c.front-.54))
    b.pivot('wing_rear', ROOT, (0,.77,c.rear+.33))
    b.pivot('halo', ROOT, (0,.86,seat))
    if c.collection:
        for name, z in (('headlights_emissive', c.front), ('taillights_emissive', c.rear)):
            b.pivot(name, ROOT, (0,.5,z))
    return seat, h


def interior(b, c, seat, h):
    n = 8 if b.mobile else 24
    old = c.year < 1990
    trim = 'leather' if old else 'carbon'
    shell = 'driver_seat'
    b.loft(shell, trim, [(seat-.31,0,h-.22,.13,.053),(seat-.12,0,h-.21,.17,.08),
                         (seat+.078,0,h-.15,.176,.122),(seat+.134,0,h-.078,.16,.167),
                         (seat+.213,0,h-.018,.135,.132)], n, .60)
    for s in (-1,1):
        b.rod(shell, 'leather' if old else 'red', (s*.084,h+.05,seat+.095),
              (s*.055,h-.19,seat-.119),.019, n//2)
    wheel = 'steering_wheel'
    z = seat-.32
    b.rod(wheel,'metal',(0,h-.045,z-.218),(0,h,z),.022,n)
    if old or c.collection:
        count = n*2
        b.tube(wheel,'leather',[(.165*cos(i*tau/count),h+.165*sin(i*tau/count),z)
                                 for i in range(count+1)],.015, n//2+2)
        for k in range(3):
            t = -pi/2+k*tau/3
            b.rod(wheel,'chrome',(0,h,z),(.165*cos(t),h+.165*sin(t),z),.01,n//2+1)
        b.rod(wheel,'metal',(0,h,z-.012),(0,h,z+.019),.036,n)
    else:
        b.box(wheel,'carbon',(0,h,z),(.25,.137,.047))
        b.box(wheel,'glass',(0,h+.011,z+.025),(.122,.081,.008))
        for s in (-1,1):
            b.tube(wheel,'rubber',[(s*x,h+y,z) for x,y in
                   ((.086,-.051),(.134,-.076),(.143,0),(.135,.071),(.078,.052))],.022,n)
            for i in range(3):
                b.rod(wheel, ('gold','red','chrome')[i], (s*.096,h+i*.031-.03,z+.02),
                      (s*.096,h+i*.031-.03,z+.038),.011,n//2+1)


def safety(b, c, z, h):
    # Separate side pads allow the 1989–97 base to switch to the 1996 cockpit in the client.
    if c.year >= 1989:
        node = 'cockpit_protection_1996' if c.year <= 1997 else ROOT
        if node != ROOT:
            b.pivot(node, ROOT, (0,h,z))
        for s in (-1,1):
            b.loft(node, PRIMARY, [(z+dz,s*x,h+dy,w,r) for dz,x,dy,w,r in (
                (-.31,.242,-.067,.032,.025),(-.12,.239,-.002,.048,.076),
                (.123,.228,.036,.053,.089),(.284,.156,.045,.036,.099))],
                8 if b.mobile else 24, .63)
    if c.year < 2018:
        return
    # Titanium horseshoe and centre blade, with a separately paintable brow.
    n = 8 if b.mobile else 22
    stations = 14 if b.mobile else 42
    hoop = [(.30*cos(t), .882+.041*sin(t), z-.065-.404*sin(t))
            for t in (k*pi/stations for k in range(stations+1))]
    b.tube('halo','titanium',[(.232,.643,z+.218),(.302,.825,z+.068), *hoop,
                              (-.302,.825,z+.068),(-.232,.643,z+.218)],.026,n,5)
    b.tube('halo',ACCENT,[(x,y+.012,t) for x,y,t in hoop],.022,n,5)
    b.loft('halo','titanium',[(.582,z-.523,0,.064,.044),(.706,z-.497,0,.036,.016),
                              (.875,z-.455,0,.031,.018),(.925,z-.463,0,.026,.039)],
           n,.76,5,axis='y')
