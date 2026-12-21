"""Envelope, survival cell, sprung suspension members and cooling architecture."""
from math import cos, sin, pi, tau, sqrt
from cockpit import ROOT, PRIMARY, SECONDARY, ACCENT


def suspension(b, c):
    classic = c.year < 1968
    finish = 'chrome' if classic else 'metal' if c.year < 1989 else 'carbon'
    n = 6 if b.mobile else 16
    for front in (True, False):
        z, r, tyre = (c.front,c.rf,c.tf) if front else (c.rear,c.rr,c.tr)
        for s in (-1,1):
            hub = s*(c.width/2-tyre+.018)
            for level in (-1,1):
                outer = (hub,r+.088*level,z)
                height = r+level*.117 + (.055 if front and 1990 <= c.year < 2014 else 0)
                for direction in (-1,1):
                    # Mount the wishbone in the narrow nose / gearbox, including low-nose hybrids.
                    mount = height
                    if front and direction < 0:
                        if c.year >= 2014:
                            mount = .334+level*.056
                        elif 1968 <= c.year < 1989:
                            mount = .253+level*.060
                    b.rod(ROOT,finish,(s*.091,mount,z+direction*(.212 if front else .158)),
                          outer,.016 if classic else .021,n)
                if not b.mobile:
                    b.ellipsoid(ROOT,'metal',outer,(.032,.024,.03),14,7)
            b.rod(ROOT,finish,(s*.094,r+.084,z+.061),(hub,r-.072,z),.018,n)
            b.rod(ROOT,finish,(s*.103,r,z-.124),(hub,r,z-.021),.012,n)
            if not front or classic:
                b.rod(ROOT,'metal',(0,r,z),(hub,r,z),.028,n)
            if classic:
                # Exposed coil, damper and steering knuckle.
                x = s*.47
                b.rod(ROOT,'metal',(x,r-.11,z),(x,r+.106,z),.026,n)
                if not b.mobile:
                    b.tube(ROOT,'dark',[(x+.04*cos(k*pi/6),r-.1+k*.0027,z+.04*sin(k*pi/6))
                                        for k in range(76)],.007,7)


def badge(b, x, y, z):
    b.pivot('driver_number_badge',ROOT,(-x-.004,y,z))
    for side in (-1,1):
        b.loft(ROOT,SECONDARY,[(side*x-.003,y,z,.087,.123),(side*x+.003,y,z,.087,.123)],
               16 if b.mobile else 40, .80, 4, axis='x')


def classic(b, c, seat, h):
    n = 20 if b.mobile else 56
    early = c.year < 1960
    if early:
        # Long bonnet and a narrow, boat-tailed fuel tank behind the driver.
        tip = c.front-(.571 if c.year == 1950 else .513)
        radius = .252 if c.year == 1950 else .278
        shape = [(tip,0,.431,.202,.203),(tip+.08,0,.444,.252,.241),
                 (c.front-.184,0,.454,radius,.278),(c.front+.261,0,.464,.277,.292),
                 (seat-.778,0,.467,.31,.312),(seat-.474,0,.472,.329,.314),
                 (seat-.39,0,.47,.328,.298)]
        b.loft(ROOT,PRIMARY,shape,n,.87,0)
        b.loft(ROOT,'chrome',[(tip-.021,0,.431,.196,.197),(tip+.014,0,.431,.217,.217)],n)
        b.loft(ROOT,'dark',[(tip-.027,0,.431,.18,.18),(tip-.02,0,.431,.18,.18)],n)
        for i in range(-7,8):
            x = i*.022
            a = sqrt(.18**2-x*x)
            b.rod(ROOT,'chrome',(x,.431-a,tip-.029),(x,.431+a,tip-.029),.0038,5 if b.mobile else 12)
        b.loft(ROOT,SECONDARY,[(z,0,y+ry-.008,.041,.012) for z,_,y,_,ry in shape],n//2,.6,0)
        b.loft(ROOT,PRIMARY,[(seat-.43,0,.366,.327,.205),(seat,0,.386,.342,.225),
                (seat+.243,0,.409,.327,.24),(c.rear,0,.456,.295,.233),
                (c.rear+.323,0,.494,.216,.168),(c.rear+.548,0,.517,.067,.058),
                (c.rear+.573,0,.517,.018,.014)],n)
        b.loft(ROOT,PRIMARY,[(seat+.15,0,.582,.196,.082),(seat+.244,0,.605,.285,.148),
                (c.rear,0,.578,.252,.131),(c.rear+.406,0,.517,.151,.082)],n)
        for s in (-1,1):
            b.loft(ROOT,PRIMARY,[(seat+dz,s*x,.547,.065,ry) for dz,x,ry in
                    ((-.449,.247,.121),(-.28,.263,.092),(.054,.266,.093),(.235,.22,.141))],n//2)
            for i in range(13):
                x = s*(.269+i*.0034)
                z = c.front+.262+i*.043
                b.tube(ROOT,'metal',[(x,.55,z),(x+s*.004,.505,z+.016),(x,.465,z+.018)],.009,5 if b.mobile else 12)
            b.tube(ROOT,'chrome',[(s*.216,.524,c.front+.35),(s*.357,.391,c.front+.579),
                   (s*.395,.304,seat-.324),(s*.391,.32,seat+.159),(s*.36,.337,c.rear+.274)],.045,n//2)
            b.rod(ROOT,'dark',(s*.36,.337,c.rear+.269),(s*.36,.337,c.rear+.281),.036,n//2)
        badge(b,.34,.451,seat-.05)
    else:
        # Low monocoque with a small radiator mouth and an exposed rear V engine.
        tip = c.front-.527
        b.loft(ROOT,PRIMARY,[(tip,0,.31,.161,.079),(tip+.094,0,.318,.218,.142),
                (c.front,0,.319,.258,.184),(seat-.57,0,.345,.291,.231),
                (seat-.37,0,.357,.293,.216)],n, .92,0)
        b.loft(ROOT,'dark',[(tip-.004,0,.31,.147,.066),(tip+.016,0,.31,.16,.079)],n)
        b.loft(ROOT,PRIMARY,[(seat-.387,0,.295,.29,.171),(seat+.037,0,.279,.308,.183),
                (seat+.34,0,.316,.291,.198),(c.rear,0,.27,.143,.134),
                (c.rear+.313,0,.277,.083,.072)],n)
        for s in (-1,1):
            b.loft(ROOT,SECONDARY,[(z,s*x,y,.033,.019) for z,x,y in
                   ((tip+.034,.179,.312),(c.front,.253,.303),(seat-.322,.269,.319),
                    (seat+.03,.281,.333),(seat+.417,.256,.32))],n//2,zone=0)
            b.loft(ROOT,'metal',[(seat+.282,s*.147,.393,.084,.133),(c.rear-.081,s*.151,.396,.084,.119),
                                  (c.rear+.05,s*.121,.352,.061,.081)],n//2,.45)
            for i in range(4):
                z = seat+.381+i*.119
                b.loft(ROOT,'chrome',[(.472,z,s*.142,.023,.023),(.601,z,s*.18,.032,.032),
                       (.618,z,s*.19,.045,.045)],n//2,axis='y')
                b.rod(ROOT,'dark',(s*.19,.617,z),(s*.19,.619,z),.036,n//2)
                b.tube(ROOT,'chrome',[(s*.153,.366,z),(s*.304,.281,z+.06),
                       (s*.302,.352,z+.144),(s*.186,.463,c.rear+.198)],.018,n//2)
            b.rod(ROOT,'metal',(s*.184,.45,c.rear+.125),(s*.174,.493,c.rear+.589),.043,n)
            b.rod(ROOT,'dark',(s*.174,.493,c.rear+.583),(s*.174,.493,c.rear+.594),.035,n)
        b.tube(ROOT,'chrome',[(-.201,.312,seat+.24),(-.154,.757,seat+.27),(0,.814,seat+.27),
                (.154,.757,seat+.27),(.201,.312,seat+.24)],.022,n//2)
        badge(b,.308,.304,seat-.029)
    # Perspex flyscreen with rolled rim.
    for r,mat in ((.052,'glass'),(.011,'chrome')):
        b.tube(ROOT,mat,[(.21*cos(i*pi/16),h+.013+.079*sin(i*pi/16)+(.045 if mat=='chrome' else 0),
                          seat-.345-.109*sin(i*pi/16)) for i in range(17)],r,6 if b.mobile else 14)


def build_formula(b,c,seat,h):
    suspension(b,c)
    if c.year < 1968:
        classic(b,c,seat,h)
    else:
        survival_cell(b,c,seat,h)
        floor_and_pods(b,c,seat)
        power_unit(b,c,seat)
    for s in (-1,1):
        vintage = c.year < 1968
        z = seat-.278
        x = .399 if vintage else .536
        b.rod(ROOT,'chrome' if vintage else 'carbon',(s*.232,h-.091,z-.047),(s*x,h+.072,z),
              .012,6 if b.mobile else 12)
        b.ellipsoid(ROOT,ACCENT,(s*x,h+.086,z),(.092,.042,.057),
                    10 if b.mobile else 26,5 if b.mobile else 12)
        b.ellipsoid(ROOT,'chrome',(s*x,h+.086,z+.044),(.069,.03,.012),
                    8 if b.mobile else 20,4 if b.mobile else 9)


def survival_cell(b,c,seat,h):
    y = c.year
    n = 12 if b.mobile else 40
    start = c.front
    high = 1989 <= y <= 2013
    height = (.365 if y == 2004 else .301 if y == 1992 else .357 if y < 1995 else .408 if y <= 2008 else .462) if high else .218
    if y < 1983:
        sections = [(-.47,.222,.252,.044),(-.324,.238,.271,.088),(0,.272,.286,.147),
                    (.361,.283,.311,.174)]
    elif y < 1989:
        sections = [(-.602,.206,.16,.074),(-.492,.217,.202,.091),(0,.272,.244,.167),
                    (.328,.30,.261,.195)]
    elif high:
        stepped = y == 2012
        sections = [(-.694,height,.08,.032),(-.573,height+.006,.12,.065),
                    (-.275,height+.019,.134,.087),(-.098,height+.026,.162,.095),
                    (-.052,.51 if stepped else height+.03,.169,.105),
                    (.337,.469 if stepped else .424,.196,.163)]
    elif y < 2022:
        w = .052 if y == 2020 else .089 if y == 2016 else .077
        sections = [(-.817,.204,w*.8,.042),(-.696,.235,w,.067),(-.562,.266,w+.059,.068),
                    (-.287,.349,.139,.093),(.006,.387,.159,.131),(.293,.397,.184,.155)]
    else:
        # Wide first-generation snout, progressively tighter inlets and integrated 2026 mainplane.
        w = {2022:.146,2023:.122,2024:.112,2025:.096,2026:.104}[y]
        if c.id.startswith('era_12'):
            w += .019
        sections = [(-.819,.153,w*.59,.032),(-.751,.189,w*.91,.058),
                    (-.555,.247,w,.08),(-.233,.342,.144,.107),
                    (.071,.409,.166,.134),(.314,.408,.188,.161)]
    shape = [(start+z,0,a,x,r) for z,a,x,r in sections]
    shape.extend([(seat-.555,0,h-.208,.258,.207),(seat-.388,0,h-.207,.296,.221)])
    b.loft(ROOT,PRIMARY,shape,n,.71 if y >= 1990 else .43,0)
    b.loft(ROOT,ACCENT,[(z,0,a+r-.003,x*(.29 if y < 1990 else .18),.008)
                        for z,_,a,x,r in shape],n//2,.54,0)
    # Underside keel. The top stays open around the seat and steering wheel.
    b.loft(ROOT,PRIMARY,[(seat-.59,0,.241,.208,.102),(seat-.397,0,.228,.295,.145),
           (seat+.062,0,.21,.306,.156),(seat+.302,0,.263,.287,.206),
           (c.rear-.161,0,.201,.201,.129),(c.rear+.195,0,.228,.108,.086)],n,.42)
    for s in (-1,1):
        b.loft(ROOT,PRIMARY,[(seat+dz,s*x,h+dh,w,r) for dz,x,dh,w,r in (
            (-.442,.241,-.179,.049,.176),(-.321,.242,-.182,.059,.156),
            (.058,.246,-.178,.067,.148),(.248,.211,-.119,.086,.191))],n,.52)
        b.tube(ROOT,'rubber',[(s*.197,h-.015,seat-.407),(s*.199,h-.045,seat-.237),
               (s*.19,h-.044,seat+.032),(s*.162,h+.02,seat+.177)],.016,6 if b.mobile else 16)
    if y <= 1988:
        b.tube(ROOT,'chrome',[(-.177,.346,seat+.198),(-.149,.688,seat+.224),
               (-.07,.833,seat+.24),(.066,.833,seat+.24),(.152,.688,seat+.224),
               (.18,.346,seat+.198)],.021,n//2)
    else:
        b.rod(ROOT,'carbon',(0,h,seat-.467),(0,h+.159,seat-.446),.005,n//2)


def floor_and_pods(b,c,seat):
    y = c.year
    n = 12 if b.mobile else 36
    early = y <= 1977
    skirt = 1978 <= y <= 1982
    turbo = 1983 <= y <= 1988
    venturi = 2022 <= y <= 2025
    active = y >= 2026
    leading = c.front+(.451 if skirt or early else .741 if y < 2014 else .914)
    # Wheel clearance at the aft fence also sets the effective tunnel length.
    if y == 1978:
        leading += .119
    if y in (1992,2004,2020):
        leading += {1992:.052,2004:.093,2020:.079}[y]
    end = c.rear-.387
    half = c.width/2-(.088 if skirt else .164 if active else .116 if y >= 2017 else .143)
    front = leading-.047 if y < 1998 else c.front+.493
    rear = c.rear+.235
    floor_mat = 'metal' if y <= 1977 else 'carbon'
    b.loft(ROOT,floor_mat,[(front-.022,0,.081,.322,.014),(front+.112,0,.079,half,.019),
           (end-.084,0,.078,half,.018),(end+.012,0,.081,half-.056,.017),
           (c.rear-.26,0,.093,.481,.017),(rear,0,.184 if venturi else .122,.487,.018)],
           n,.22)
    if y >= 1994:
        b.box(ROOT,'leather',(0,.057,seat+.113),(.285,.012,c.wb*.67))
    # Separate channels on each side. The 1983 flat floor omits the bellmouth and sliding skirts.
    for s in (-1,1):
        if venturi or skirt:
            x = s*(half-.283)
            for i in range(4):
                xx = x+s*(i-1.5)*.115
                b.loft(ROOT,'carbon',[(front-.054,xx,.144,.006,.079),
                       (front+.123,xx+s*.035,.128,.007,.061),
                       (front+.484,xx+s*.019,.103,.006,.026)],6 if b.mobile else 12,.53)
            b.loft(ROOT,'carbon',[(front-.061,x,.212,.252,.013),(front+.086,x,.184,.263,.016),
                   (front+.495,x,.113,.261,.012),(end-.413,x,.118,.244,.013),
                   (end-.056,x*.86,.154,.194,.014),(rear,x*.59,.268,.131,.012)],n,.38)
        if y >= 1978:
            for i in range(3 if venturi else 2):
                x = s*(.118+i*.159)
                b.loft(ROOT,'carbon',[(end,x*.83,.093,.006,.017),(c.rear,x,.135,.007,.075),
                       (rear,x*1.07,.155,.007,.117 if venturi else .073)],6 if b.mobile else 12,.42)
        if skirt:
            b.box(ROOT,'dark',(s*(half-.014),.067,(leading+end)/2),(.025,.114,end-leading))
            for j in range(5):
                b.box(ROOT,'metal',(s*half,.095,leading+.125+j*.31),(.009,.09,.041))
        # Side envelope given by outer edge, top and undercut. Different throat and exit laws per era.
        if early:
            sections = [(0,.543,.312,.114),(.157,.67,.373,.123),(.58,.643,.386,.122),
                        (.772,.571,.371,.109),(1,.421,.318,.136)]
        elif skirt:
            shoulder = .41 if y == 1978 else .473
            sections = [(0,half-.071,shoulder-.062,.191),(.081,half,shoulder,.152),
                        (.558,half,.474,.108),(.941,half-.028,.439,.11),(1,half-.042,.402,.139)]
        elif turbo:
            top = .412 if y == 1988 else .511
            sections = [(0,.702,top-.032,.121),(.095,.791,top,.108),(.499,.788,top-.016,.097),
                        (.725,.681,top-.051,.108),(1,.421,top-.113,.122)]
        elif y <= 2013:
            width = half-(.073 if y <= 1997 else .031)
            top = {1992:.488,1995:.559,2004:.609,2005:.626}.get(y, .528 if y < 1998 else .584 if y < 2009 else .618)
            sections = [(0,width-.052,top-.051,.23),(.118,width,top,.132),
                        (.31,width-.008,top-.021,.117),(.605,width-.051,top-.086,.114),
                        (.817,width-.176,top-.149,.107),(1,.348,top-.21,.135)]
        elif y < 2022:
            width = half-.081
            sections = [(0,width-.08,.60,.364),(.063,width,.639,.272),
                        (.28,width-.015,.621,.153),(.45,width-.049,.542,.117),
                        (.769,width-.205,.382,.104),(1,.308,.258,.117)]
        else:
            # 2022 upright shoulder -> 2025 deep undercut with a short, steep downwash ramp.
            convergence = (y-2022)/3 if venturi else .62
            width = half-(.126 if active else .057)
            sections = [(0,width-.044,.607,.303+.131*convergence),
                        (.074,width,.637,.252+.079*convergence),
                        (.232,width-.008,.633,.182+.07*convergence),
                        (.423,width-.014,.602-.109*convergence,.163),
                        (.61,width-.092,.529-.179*convergence,.128),
                        (.83,width-.194,.41-.143*convergence,.119),(1,.321,.25,.128)]
        def station(row):
            u,x,top,bottom = row
            inside = .201 if u < .83 else .144
            return leading+u*(end-leading),s*(x+inside)*.5,(top+bottom)*.5,(x-inside)*.5,(top-bottom)*.5
        rings = [station(r) for r in sections]
        b.loft(ROOT,PRIMARY,rings,n,.35 if y < 1990 else .62)
        z,x,a,w,r = rings[0]
        b.loft(ROOT,'dark',[(z-.007,x,a,w*.817,r*.763),(z+.018,x,a,w*.87,r*.83)],n,.57)
        for j in range(-3,4):
            b.rod(ROOT,'metal' if y < 1989 else 'carbon',
                  (x+j*w*.19,a-r*.63,z-.008),(x+j*w*.19,a+r*.63,z-.008),.004,5 if b.mobile else 10)
        b.loft(ROOT,SECONDARY,[(z,x+s*(w-.014),a-.035,.025,min(.047,r*.42))
                               for z,x,a,w,r in rings],n//2,.58)
        b.tube(ROOT,ACCENT,[(z0[1]+s*z0[3]*.653,z0[2]+z0[4]*.92,z0[0]) for z0 in rings],
               .009,6 if b.mobile else 14)
        if y in (2004,2005,2008,2020):
            # Cooling chimneys and the later narrow horizontal radiator inlet eyebrow.
            if y == 2020:
                b.loft(ROOT,SECONDARY,[(leading-.083,s*.5,.573,.234,.016),
                       (leading+.104,s*.515,.627,.229,.018)],n//2,.44)
            else:
                x = s*.519
                z = leading+.376
                b.loft(ROOT,PRIMARY,[(.46,z,x,.111,.076),(.623,z+.059,x,.073,.052),
                       (.695,z+.143,x,.057,.042)],n,.71,axis='y')
                b.rod(ROOT,'dark',(x,.694,z+.143),(x,.696,z+.143),.035,n)
        if y >= 2022:
            for j in range(3 if active else 6):
                k = .13+j*.035
                t = (k-.074)/.158 if k <= .232 else (k-.232)/.191
                a,d = (1,2) if k <= .232 else (2,3)
                height = (1-t)*sections[a][2]+t*sections[d][2]
                b.box(ROOT,'carbon',(s*.468,height,leading+k*(end-leading)),
                      (.194,.012,.016),rot=(.12,.197*s,0))
        if y >= 1998:
            b.tube(ROOT,'carbon',[(s*(half-.027),.081,front+.117),
                   (s*(half-.005),.095,leading+.103),(s*half,.092,end-.198),
                   (s*(half-.025),.144,end-.104)],.015,6 if b.mobile else 14)
    # Keep the number plaque within the shoulder, clear of the turning vanes.
    _, x, a, rx, _ = rings[2]
    badge(b,x+rx+.016,a,rings[2][0])


def power_unit(b,c,seat):
    y, r = c.year, c.rear
    n = 12 if b.mobile else 36
    start = seat+.183
    if y < 1978:
        roof = 1.261
    elif y < 1989:
        roof = .692 if y == 1988 else .746
    elif y < 1998:
        roof = .979
    else:
        roof = .946 if y < 2014 else 1.014
    # Tapered spine and intake. The turbo cars breathe through lateral ducts.
    b.loft(ROOT,PRIMARY,[(start,0,.413,.217,.21),(start+.094,0,.493,.251,.286),
           (start+.35,0,.492,.236,.269),(r-.553,0,.414,.187,.221),
           (r-.161,0,.355,.153,.166),(r+.126,0,.321,.108,.098)],n,.71)
    if y < 1978 or y >= 1989:
        intake = start+.057
        top = roof-.089
        w = .165 if y < 1978 else .134 if y >= 2014 else .11
        if y < 1978:
            b.loft(ROOT,SECONDARY,[(.649,intake+.23,0,.166,.149),(.905,intake+.16,0,.122,.129),
                   (1.121,intake+.128,0,.131,.161),(1.212,intake+.132,0,.125,.158)],n,.41,axis='y')
        else:
            b.loft(ROOT,PRIMARY,[(start+.084,0,.692,.139,roof-.709),
                   (start+.248,0,.692,.162,roof-.708),(start+.489,0,.616,.134,roof-.746),
                   (r-.411,0,.465,.085,.174),(r+.009,0,.398,.048,.052)],n,.85)
        b.loft(ROOT,SECONDARY,[(intake,0,top,w,.085),(intake+.06,0,top,w+.01,.092),
               (intake+.255,0,top-.024,w*.81,.075),(intake+.356,0,top-.099,w*.53,.048)],n,.72)
        b.loft(ROOT,'dark',[(intake-.005,0,top,w*.883,.069),(intake+.014,0,top,w*.887,.069)],n,.75)
        if y >= 2014:
            for s in (-1,1):
                b.rod(ROOT,'carbon',(s*.044,top-.068,intake-.006),(s*.044,top+.069,intake-.006),.007,n//2)
    if y == 2008 or y >= 2014:
        full = y == 2008
        exit_z = r+.055 if full else r-.239
        end_h = .856 if full else .627 if y >= 2022 else .571
        b.loft(ROOT,SECONDARY,[(start+.19,0,roof-.099,.012,.067),
            (start+.549,0,.777,.012,.136),(exit_z-.149,0,(end_h+.394)/2,.009,(end_h-.394)/2+.021),
            (exit_z,0,(end_h+.452)/2,.006,(end_h-.452)/2)],n//2,.39)
    if y >= 2014:
        b.rod(ROOT,'titanium',(0,.387,r-.193),(0,.441,r+.21),.069,n)
        b.rod(ROOT,'dark',(0,.441,r+.206),(0,.441,r+.214),.059,n)
    else:
        for s in (-1,1):
            for i in range(2 if b.mobile else 4):
                z = start+.272+.103*i
                b.tube(ROOT,'metal',[(s*.164,.389,z),(s*.236,.329,z+.102),
                       (s*.23,.296,r-.134),(s*.147,.323,r+.167)],.026,n//2)
            b.rod(ROOT,'titanium',(s*.147,.323,r+.142),(s*.154,.341,r+.379),.051,n)
            b.rod(ROOT,'dark',(s*.154,.341,r+.375),(s*.154,.341,r+.383),.041,n)
    b.box(ROOT,'taillamp',(0,.266,r+.201),(.128,.106,.027))
