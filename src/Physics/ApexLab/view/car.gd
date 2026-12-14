extends Node3D

## Malha paramétrica em metros, origem no solo, frente local em -Z.
## Uma superfície opaca por chassi. Rodas repetidas compartilham a mesma malha.
const INK := Color("#11161c")
const CARBON := Color("#242b35")
const RUBBER := Color("#212328")
const BLACK := Color("#070a10")
const PEARL := Color("#fff9e8")
const METAL := Color("#88959d")
const GOLD := Color("#ffca27")
const GLASS := Color("#203a4d")
const STOP := Color("#ff2b1e")

static var _wheel_meshes := {}
static var _shadow_material: StandardMaterial3D
static var _finish: StandardMaterial3D
var _brush: SurfaceTool
var _paint: Color
var _simple: bool
var _wheels: Array[MeshInstance3D] = []
var _radius: float
var _spin := 0.0


func build(model: String, paint: Color, simple := false) -> void:
	for previous in get_children():
		previous.free()
	_wheels.clear()
	_spin = 0.0
	_paint = paint
	_simple = simple
	var hatch := model == "golf"
	_radius = 0.322 if hatch else 0.36
	_begin()
	if hatch:
		_hatchback()
	else:
		_single_seater()
	var body := MeshInstance3D.new()
	body.mesh = _commit()
	body.name = "Carroceria"
	add_child(body)
	for axle in 2:
		var width := 0.222 if hatch else (0.29 if axle == 0 else 0.36)
		var z := (-1.318 if axle == 0 else 1.318) if hatch else (-1.70 if axle == 0 else 1.70)
		var x := 0.784 if hatch else 0.965 - width * 0.5
		for side in [-1, 1]:
			var wheel := MeshInstance3D.new()
			wheel.mesh = _wheel_mesh(width, hatch)
			wheel.position = Vector3(side * x, _radius, z)
			add_child(wheel)
			_wheels.append(wheel)
	_shadow(4.59 if hatch else 5.6)


func animate(steer_angle: float, speed_mps: float, dt: float) -> void:
	_spin = fposmod(_spin - dt * speed_mps / _radius, TAU)
	for i in _wheels.size():
		_wheels[i].rotation = Vector3(_spin, -steer_angle if i < 2 else 0.0, 0.0)


func _begin() -> void:
	_brush = SurfaceTool.new()
	_brush.begin(Mesh.PRIMITIVE_TRIANGLES)


func _commit() -> ArrayMesh:
	if _finish == null:
		_finish = StandardMaterial3D.new()
		_finish.vertex_color_use_as_albedo = true
		_finish.vertex_color_is_srgb = true
		_finish.metallic = 0.18
		_finish.roughness = 0.43
	_brush.set_material(_finish)
	_brush.index()
	var mesh := _brush.commit()
	_brush = null
	return mesh


func _triangle(a: Vector3, b: Vector3, c: Vector3, tint: Color, outside: Vector3) -> void:
	var normal := (b - a).cross(c - a)
	if normal.length_squared() < 1e-15:
		return
	var front := normal.dot(outside) > 0.0
	_brush.set_color(tint)
	_brush.set_normal(normal.normalized() if front else -normal.normalized())
	_brush.add_vertex(a)
	_brush.add_vertex(c if front else b)
	_brush.add_vertex(b if front else c)


func _panel(a: Vector3, b: Vector3, c: Vector3, d: Vector3, tint: Color, outside: Vector3) -> void:
	_triangle(a, b, c, tint, outside)
	_triangle(a, c, d, tint, outside)


# Seções longitudinais em [z, meia largura, base, topo, centro x, largura do teto / base].
func _loft(rows: Array, color: Color, bevel := 0.13) -> void:
	var last := PackedVector3Array()
	var old_center := Vector3.ZERO
	for i in rows.size():
		var row: Array = rows[i]
		var z: float = row[0]
		var half: float = row[1]
		var bottom: float = row[2]
		var top: float = row[3]
		var x: float = row[4] if row.size() > 4 else 0.0
		var roof: float = half * (float(row[5]) if row.size() > 5 else 1.0)
		var cut := minf(top - bottom, half * 1.5) * bevel
		var center := Vector3(x, 0.5 * (bottom + top), z)
		var ring := PackedVector3Array([
			Vector3(x - half + cut, bottom, z), Vector3(x + half - cut, bottom, z),
			Vector3(x + half, bottom + cut, z), Vector3(x + roof, top - cut, z),
			Vector3(x + roof - cut, top, z), Vector3(x - roof + cut, top, z),
			Vector3(x - roof, top - cut, z), Vector3(x - half, bottom + cut, z)])
		for j in 8:
			var k := (j + 1) % 8
			if i == 0:
				_triangle(center, ring[j], ring[k], color, Vector3.FORWARD)
			else:
				var out := ring[j] + ring[k] + last[j] + last[k] - 2.0 * (center + old_center)
				out.z = 0.0
				_panel(last[j], last[k], ring[k], ring[j], color, out)
			if i == rows.size() - 1:
				_triangle(center, ring[j], ring[k], color, Vector3.BACK)
		old_center = center
		last = ring


func _box(center: Vector3, size: Vector3, color: Color) -> void:
	var r := 0.5 * size
	_loft([[center.z - r.z, r.x, center.y - r.y, center.y + r.y, center.x],
			[center.z + r.z, r.x, center.y - r.y, center.y + r.y, center.x]], color, 0.0)


func _rod(a: Vector3, b: Vector3, radius: float, color: Color, steps := 6) -> void:
	var axis := (b - a).normalized()
	var u := axis.cross(Vector3.UP if absf(axis.y) < 0.9 else Vector3.RIGHT).normalized()
	var v := axis.cross(u)
	var prev := u * radius
	for j in range(1, steps + 1):
		var theta := TAU * j / steps
		var offset := (u * cos(theta) + v * sin(theta)) * radius
		_panel(a + prev, a + offset, b + offset, b + prev, color, prev + offset)
		_triangle(a, a + prev, a + offset, color, -axis)
		_triangle(b, b + prev, b + offset, color, axis)
		prev = offset


# Numeração própria da equipe. As duas faixas formam um 7 inclinado no plano da lateral.
func _race_number(origin: Vector3, side: float, width: float, height: float) -> void:
	var outward := Vector3.RIGHT * side
	var across := Vector3.FORWARD * side * width
	var down := Vector3.DOWN * height
	for n in 2:
		var a := origin + across * (n * 1.13 - 1.06)
		_panel(a, a + across, a + across + down * .22, a + down * .22, PEARL, outward)
		_panel(a + across * .67 + down * .22, a + across + down * .22,
				a + across * .55 + down, a + across * .23 + down, PEARL, outward)


func _single_seater() -> void:
	var paint := _paint
	# Fundo plano, bico afilado, estrutura de impacto e faixa branca contínua.
	_loft([[-1.38, .32, .095, .17], [-.74, .88, .07, .145],
			[1.22, .88, .07, .15], [2.28, .56, .13, .26]], INK)
	_loft([[-2.59, .106, .145, .244], [-2.38, .154, .174, .315],
			[-1.68, .212, .279, .463], [-.77, .338, .205, .655],
			[-.41, .379, .142, .693], [.40, .366, .158, .64],
			[1.62, .275, .168, .494], [2.21, .118, .197, .366]], paint, .23)
	_loft([[-2.594, .03, .226, .247], [-2.38, .045, .302, .319],
			[-1.68, .06, .44, .468], [-.77, .093, .63, .66], [-.43, .1, .67, .697]], PEARL)
	# Três perfis da asa dianteira e asa traseira em dois níveis.
	_loft([[-2.67, .934, .072, .109], [-2.41, .939, .084, .153],
			[-2.22, .904, .11, .186]], INK)
	_loft([[-2.49, .906, .128, .152], [-2.25, .90, .2, .237]], paint)
	_loft([[-2.34, .87, .215, .235], [-2.13, .857, .273, .305]], PEARL)
	_loft([[1.895, .565, .766, .808], [2.375, .566, .835, .93]], CARBON)
	_loft([[2.204, .563, .951, .996],[2.48, .562, 1.036, 1.09]], paint)
	_box(Vector3(0, .967, 2.4), Vector3(.101, .158, .067), INK)
	# Cabine aberta, encosto de cabeça e entrada de ar atrás do piloto.
	_loft([[-.469,.217,.60,.69],[-.24,.267,.623,.69],[.219,.231,.605,.695]], BLACK, .22)
	_loft([[.16,.29,.524,.79],[.326,.268,.52,.976],[.535,.26,.38,.964],
			[1.28,.198,.31,.678],[1.94,.118,.227,.512]], paint, .27)
	_loft([[.290,.166,.797,1.068],[.42,.16,.796,1.116],[.572,.142,.773,1.032]], INK, .33)
	_loft([[.286,.11,.841,1.016],[.3,.11,.841,1.016]], BLACK, .32)
	_box(Vector3(0,1.135,.393),Vector3(.354,.046,.065),GOLD)
	_loft([[.516,.021,.812,1.005],[1.22,.019,.536,.902],[1.712,.018,.508,.682]], paint)
	_loft([[-.204,.126,.635,.773],[-.158,.143,.63,.893],[-.044,.15,.627,.926],
			[.081,.134,.65,.88],[.103,.108,.677,.786]], PEARL, .39)
	_loft([[-.213,.13,.736,.804],[-.17,.152,.725,.83],[-.064,.159,.73,.817]],GLASS,.21)
	_box(Vector3(0,.918,-.046),Vector3(.107,.02,.12),GOLD)
	_rod(Vector3(0,.649,-.59),Vector3(0,.891,-.407),.029,INK)
	for sign_x in [-1.0,1.0]:
		var s := float(sign_x)
		# Halo e bordas do cockpit.
		_rod(Vector3(0,.891,-.407),Vector3(s*.199,.90,-.327),.029,INK)
		_rod(Vector3(s*.199,.90,-.327),Vector3(s*.246,.878,-.162),.029,INK)
		_rod(Vector3(s*.246,.878,-.162),Vector3(s*.22,.748,.198),.034,INK)
		_loft([[-.661,.166,.285,.525,s*.498],[-.431,.235,.231,.618,s*.526],
				[.085,.26,.153,.618,s*.528],[.617,.22,.144,.505,s*.488],
				[1.228,.123,.151,.347,s*.353],[1.60,.069,.147,.269,s*.273]],paint,.28)
		_loft([[-.672,.133,.331,.495,s*.51],[-.66,.133,.331,.495,s*.51]], BLACK,.25)
		_loft([[-.432,.075,.586,.619,s*.55],[.084,.086,.592,.622,s*.558],
				[.616,.059,.482,.511,s*.516],[1.232,.029,.326,.351,s*.373]], PEARL)
		_loft([[-2.657,.021,.074,.229,s*.928],[-2.238,.028,.06,.363,s*.923],
				[-2.112,.018,.065,.303,s*.91]],paint)
		_loft([[1.876,.026,.677,.86,s*.552],[2.195,.027,.498,1.072,s*.552],
				[2.497,.028,.497,1.122,s*.552]],paint,.10)
		_rod(Vector3(s*.116,.308,1.989),Vector3(s*.113,.892,2.156),.047,INK)
		for z in [-1.7,1.7]:
			for mount in [-.473,.41]:
				_rod(Vector3(s*.17,.287,z+mount),Vector3(s*.751,.268,z),.031,INK)
				_rod(Vector3(s*.185,.397,z+mount*.72),Vector3(s*.747,.457,z),.025,CARBON)
			if not _simple:
				_rod(Vector3(s*.218,.472,z+.12),Vector3(s*.718,.18,z),.016,METAL)
		if not _simple:
			_rod(Vector3(s*.285,.556,-.51),Vector3(s*.527,.685,-.476),.017,INK)
			_box(Vector3(s*.546,.706,-.457),Vector3(.173,.078,.107),paint)
			_box(Vector3(s*.546,.706,-.402),Vector3(.139,.052,.012),METAL)
			_box(Vector3(s*.555,.912,2.505),Vector3(.055,.203,.014),PEARL)
			_box(Vector3(s*.85,.134,.106), Vector3(.028,.064,1.85),CARBON)
			_box(Vector3(s*.312,.461,2.34),Vector3(.048,.103,.055),STOP)
			_race_number(Vector3(s*.582,.972,2.345),s,.111,.179)
			_race_number(Vector3(s*.954,.203,-2.413),s,.10,.091)
			# Venezianas laterais seguem o declive do capô junto ao radiador.
			for i in 6:
				var z := .13 + .058 * i
				var h := .62 - .211 * (z - .085)
				var x := s * (.417 - .075*(z - .085))
				_panel(Vector3(x-.077,h+.006,z), Vector3(x+.077,h+.006,z),
						Vector3(x+.059,h+.002,z+.029), Vector3(x-.097,h+.002,z+.029), INK, Vector3.UP)
			# Pequenas aletas de fibra de carbono externas à asa da frente.
			for j in 3:
				var center := s * (.741 + .055 * j)
				_loft([[-2.50,.006,.146,.185,center],[-2.34,.006,.216,.267,center],
						[-2.17,.006,.27,.324,center]],CARBON,.0)
	# Difusor, luz de chuva e bocal de escape.
	_loft([[1.94,.478,.077,.17],[2.427,.555,.074,.317]],CARBON)
	for fin in range(-3,4):
		_box(Vector3(fin*.159,.188,2.364),Vector3(.022,.25,.166),BLACK)
	_box(Vector3(0,.314,2.459),Vector3(.104,.182,.061),STOP)
	_rod(Vector3(0,.485,1.89),Vector3(0,.497,2.342),.083,METAL,12)
	_rod(Vector3(0,.497,2.34),Vector3(0,.497,2.35),.067,BLACK,12)
	if not _simple:
		for x in [-.325,-.245,.244,.324]:
			# Marcação 77 inclinada nas duas metades do plano superior da asa.
			_box(Vector3(x,1.092,2.482),Vector3(.065,.02,.013),PEARL)
			_panel(Vector3(x+.014,1.09,2.489),Vector3(x+.036,1.09,2.489),
					Vector3(x-.012,1.036,2.489),Vector3(x-.036,1.036,2.489),PEARL,Vector3.BACK)
		for z in [-1.348,-1.182]:
			var h: float = .467 + (z + 1.68) * .211
			_panel(Vector3(-.036,h+.008,z),Vector3(.036,h+.008,z),
				Vector3(.036,h+.02,z+.062),Vector3(-.036,h+.02,z+.062),INK,Vector3.UP)


func _hatchback() -> void:
	var paint := _paint
	# Soleiras e arcos deixam livres os quatro pneus do hatch.
	_loft([[-2.144,.754,.134,.579],[-1.943,.85,.141,.746],[-1.684,.876,.162,.777],
			[1.743,.87,.16,.894],[2.143,.807,.172,.85]],paint,.115)
	_loft([[-1.927,.819,.592,.748],[-.97,.837,.692,.816],[1.38,.849,.723,.962],
			[2.086,.81,.778,.884]],paint)
	_loft([[-1.025,.822,.745,.815],[-.246,.79,.777,1.402,0,.84],
			[.305,.802,.787,1.432,0,.835],[1.275,.793,.86,1.403,0,.844],
			[1.779,.795,.86,1.27,0,.871],[2.007,.757,.85,.966]],GLASS,.089)
	_loft([[-.29,.682,1.37,1.417],[.27,.684,1.40,1.457],
			[1.359,.674,1.362,1.437],[1.794,.681,1.247,1.335]], paint)
	_box(Vector3(0,1.333,1.77),Vector3(1.461,.056,.29),INK)
	_box(Vector3(0,1.304,1.91),Vector3(.589,.024,.016),STOP)
	_box(Vector3(0,.483,-2.151),Vector3(1.45,.139,.025),BLACK)
	_box(Vector3(0,.531,-2.168),Vector3(1.449,.024,.015),STOP)
	_box(Vector3(0,.261,-2.153),Vector3(1.254,.194,.019),INK)
	if not _simple:
		for bar in 3:
			_box(Vector3(0,.2+.048*bar,-2.167),Vector3(1.212,.009,.014),CARBON)
		for frame in [-1.0,1.0]:
			_box(Vector3(frame*.705,.265,-2.147),Vector3(.117,.168,.023),CARBON)
			_box(Vector3(frame*.705,.271,-2.163),Vector3(.073,.035,.008),PEARL)
		_rod(Vector3(0,.485,-2.165),Vector3(0,.485,-2.187),.067,METAL,16)
		_rod(Vector3(0,.485,-2.185),Vector3(0,.485,-2.19),.048,INK,16)
	_box(Vector3(0,.135,-2.113),Vector3(1.635,.074,.155),CARBON)
	_box(Vector3(0,.209,2.135),Vector3(1.59,.126,.057),INK)
	_box(Vector3(0,.525,2.163),Vector3(.555,.144,.019),PEARL)
	_box(Vector3(0,.685,2.151),Vector3(1.583,.049,.021),INK)
	for side in [-1.0, 1.0]:
		var s := float(side)
		_rod(Vector3(s*.806,.773,-.999),Vector3(s*.65,1.392,-.242),.043,paint)
		_rod(Vector3(s*.817,.797,.354),Vector3(s*.66,1.402,.352),.049,INK)
		_rod(Vector3(s*.787,.903,1.291),Vector3(s*.67,1.385,1.302),.026,INK)
		_loft([[1.377,.031,.87,1.36,s*.71], [1.703,.06,.842,1.284,s*.714],
				[1.936,.052,.823,1.032,s*.737]],paint)
		_box(Vector3(s*.516,.536,-2.168),Vector3(.441,.098,.026),PEARL)
		_box(Vector3(s*.506,.652,2.162),Vector3(.478,.103,.028),STOP)
		_box(Vector3(s*.701,.594,2.163),Vector3(.131,.08,.029),STOP)
		_box(Vector3(s*.872,.195,0),Vector3(.049,.108,1.90),INK)
		_box(Vector3(s*.866,.89,-.652),Vector3(.201,.083,.125),INK)
		_rod(Vector3(s*.551,.167,2.142),Vector3(s*.551,.167,2.22),.064,METAL,12)
		_rod(Vector3(s*.551,.167,2.217),Vector3(s*.551,.167,2.223),.05,BLACK,12)
		if not _simple:
			_box(Vector3(s*.893,.252,0),Vector3(.007,.021,1.869),STOP)
			_rod(Vector3(s*.876,.263,.342),Vector3(s*.878,.807,.342),.006,INK)
			_box(Vector3(s*.58,.643,2.18),Vector3(.245,.026,.006),PEARL)
			for z in [-1.318,1.318]:
				var prev := Vector3(s*.88,.249,z-.35)
				for i in 13:
					var p := Vector3(s*.878,.322+.35*sin(i*PI/12.0),z-.35*cos(i*PI/12.0))
					_rod(prev,p,.022,INK,5)
					prev=p
			for z in [.22,1.154]:
				_box(Vector3(s*.871,.733,z),Vector3(.056,.034,.171),CARBON)


func _wheel_mesh(width: float, hatch: bool) -> Mesh:
	var key := Vector3(width, _radius, int(_simple))
	if _wheel_meshes.has(key):
		return _wheel_meshes[key]
	_begin()
	var radius := _radius
	var half := width * .5
	var steps := 16 if _simple else 36
	var rim := radius * (.71 if hatch else .615)
	var profile := [
		[-half,rim],[-half,radius*.865],[-half*.92,radius*.98],[-half*.79,radius],
		[half*.79,radius],[half*.92,radius*.98],[half,radius*.865],[half,rim]]
	for j in range(1, profile.size()):
		_band(profile[j-1][0],profile[j-1][1],profile[j][0],profile[j][1],
				INK if j in [1,7] else RUBBER,steps)
	_rod(Vector3(-half,0,0),Vector3(half,0,0),rim,BLACK,steps)
	for side in [-1, 1]:
		var x: float = half * side
		var f: float = side * .003
		if not hatch:
			_band(x+f,radius*.839,x+f,radius*.806,GOLD,steps)
		_band(x+f,rim,x+f,rim-.019,METAL,steps)
		_rod(Vector3(x,0,0),Vector3(x+f*6,0,0),rim*.259, METAL if hatch else GOLD,10)
		if not _simple:
			for i in (5 if hatch else 12):
				var angle := TAU*i/(5 if hatch else 12)
				var spoke := Vector3(0,cos(angle),sin(angle))
				_rod(Vector3(x+2*f,0,0)+spoke*.04,Vector3(x+2*f,0,0)+spoke*(rim-.012),
						.021 if hatch else .011,METAL if hatch else CARBON,5)
			_rod(Vector3(x+f*6,0,0),Vector3(x+f*9,0,0),.032,INK,8)
	var mesh := _commit()
	_wheel_meshes[key] = mesh
	return mesh


func _band(x1: float, r1: float, x2: float, r2: float, color: Color, steps: int) -> void:
	for j in steps:
		var a := Vector3(0,cos(TAU*j/steps),sin(TAU*j/steps))
		var b := Vector3(0,cos(TAU*(j+1)/steps),sin(TAU*(j+1)/steps))
		var outward := Vector3.RIGHT * (x1+x2) if x1 == x2 else a+b
		_panel(Vector3.RIGHT*x1+a*r1,Vector3.RIGHT*x1+b*r1,
				Vector3.RIGHT*x2+b*r2,Vector3.RIGHT*x2+a*r2,color,outward)


func _shadow(length: float) -> void:
	if _shadow_material == null:
		var image := Image.create(48,96,false,Image.FORMAT_RGBA8)
		for y in 96:
			for x in 48:
				var u := absf((x+.5)/24.0-1.0)
				var v := absf((y+.5)/48.0-1.0)
				var alpha := (1.0 - smoothstep(.52,1.0,pow(pow(u,4)+pow(v,4),.25))) * .77
				image.set_pixel(x,y,Color(0.012,.015,.021,alpha))
		_shadow_material = StandardMaterial3D.new()
		_shadow_material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		_shadow_material.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		_shadow_material.albedo_texture = ImageTexture.create_from_image(image)
	var shadow := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(2.79,length*1.13)
	plane.material = _shadow_material
	shadow.mesh = plane
	shadow.position.y = .023
	shadow.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(shadow)
