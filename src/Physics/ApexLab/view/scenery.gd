extends Node3D

const GRASS := Color("#698845")
const TARMAC := Color("#464b52")
const WHITE := Color("#ecede1")
const RED := Color("#eb422d")
const STEEL := Color("#7c8c90")
const DARK := Color("#152737")
const LIME := Color("#d2fa3c")
const GLASS := Color("#405970")
var rng := RandomNumberGenerator.new()
var mesh := SurfaceTool.new()
var road
var wet: bool
var center: int
var guide: MeshInstance3D
var pending := 0

func _begin():
	mesh.clear()
	mesh.begin(Mesh.PRIMITIVE_TRIANGLES)
	pending = 0

func _commit():
	if pending == 0: return
	var material := StandardMaterial3D.new()
	material.vertex_color_use_as_albedo = true
	material.cull_mode = BaseMaterial3D.CULL_DISABLED
	material.roughness = 0.94
	var part := MeshInstance3D.new()
	part.mesh = mesh.commit()
	part.material_override = material
	part.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(part)
	_begin()

func tri(a:Vector3,b:Vector3,c:Vector3,color:Color):
	var normal := (c-a).cross(b-a).normalized()
	if normal.y < 0: normal *= -1.0
	mesh.set_normal(normal)
	mesh.set_color(color)
	mesh.add_vertex(a)
	mesh.add_vertex(b)
	mesh.add_vertex(c)
	pending+=1

func quad(a:Vector3,b:Vector3,c:Vector3,d:Vector3,color:Color):
	tri(a,b,c,color)
	tri(a,c,d,color)

func box(p:Vector3, size:Vector3,color:Color):
	var x := Vector3.RIGHT*size.x*0.5
	var z := Vector3.BACK*size.z*0.5
	var y := Vector3.UP*size.y
	var a := p-x-z
	var b := p+x-z
	var c := p+x+z
	var d := p-x+z
	quad(a+y,b+y,c+y,d+y,color.lightened(0.07))
	quad(a,b,b+y,a+y,color.darkened(0.09))
	quad(b,c,c+y,b+y,color)
	quad(c,d,d+y,c+y,color)
	quad(d,a,a+y,d+y,color.darkened(0.09))

func edge(i: int, offset:float, y:float=0.0) -> Vector3:
	return road.v3(road.at(i)+road.right(i)*offset,y)

func strip(i:int,l:float,r:float,h:float,c:Color):
	quad(edge(i,l,h),edge(i,r,h),edge(i+1,r,h),edge(i+1,l,h),c)

func _tree(p:Vector3,height:float):
	var base := p+Vector3.UP*height*0.16
	var r := rng.randf_range(0.13,0.26)*height
	var green := Color("#19463b").lerp(Color("#679242"),rng.randf())
	box(p,Vector3(0.34,height*0.49,0.34),Color("#584134"))
	for layer in 2:
		for side in 6:
			var a := base + Vector3.RIGHT.rotated(Vector3.UP,side*TAU/6.0)*r
			var b := base + Vector3.RIGHT.rotated(Vector3.UP,(side+1)*TAU/6.0)*r
			tri(a,b,base+Vector3.UP*height*0.65,green.darkened(0.055*(side%4)))
		base += Vector3.UP*height*0.27
		r *= 0.76
		green = green.lightened(0.04)

func _building(p:Vector3):
	var levels := rng.randi_range(3,12)
	var width := rng.randf_range(7.8,15.0)
	var tone := Color("#d9b485").lerp(Color("#f5efe1"),rng.randf())
	box(p,Vector3(width,3.1*levels,width),tone)
	for j in levels:
		var floor_pos := p+Vector3.UP*(j*3.1+0.7)
		box(floor_pos, Vector3(width+0.1,1.65,width+0.1),GLASS)
		box(floor_pos+Vector3.UP*1.8, Vector3(width+0.6,0.24,width+0.6),WHITE)

func _stands():
	# Pit lane and a tiered grandstand at the start/finish.
	var w: float = road.half_width+road.runoff
	for side in [-1,1]:
		for index in 26:
			var z := index*9.0-110.0
			var x:float = side*(w+7.0)
			if side>0:
				box(Vector3(x,0,z),Vector3(10,6.6,8.96),WHITE)
				box(Vector3(x-5.05,0,z),Vector3(0.1,3.0,8.1),DARK)
				box(Vector3(x-5.24,3.84,z),Vector3(0.7,1.85,8.9),GLASS)
				box(Vector3(x-4.9,6,z),Vector3(3.2,0.24,9),RED)
				if index%3==0:
					box(Vector3(x-5.46,0,z+3.7),Vector3(0.25,3.5,0.36),LIME)
			else:
				for row in 7:
					var base := Vector3(x+4.0-row*1.1,row*0.67,z)
					box(base,Vector3(1.14,0.8,9),STEEL)
					for spectator in 11:
						var person := base+Vector3(0,0.8,spectator*0.80-4)
						box(person,Vector3(0.36,rng.randf_range(0.39,0.83),0.42),[DARK,RED,WHITE,GLASS,Color("#217fc2")][rng.randi()%5])
				box(Vector3(x-3.2,0,z),Vector3(0.18,8.5,0.18),DARK)
				box(Vector3(x,8.3,z),Vector3(11,0.4,9),WHITE)
				box(Vector3(x+5.52,7.95,z),Vector3(0.18,0.65,9),DARK)
				if index%4==0:
					box(Vector3(x+2,8.7,z),Vector3(0.08,3,0.08),DARK)
					for band in 3:
						box(Vector3(x+2.52+band*0.8,10.4,z),Vector3(0.8,1.2,0.08),[Color("#19a06a"),WHITE,RED][band])
	# Track gantry with illuminated panels.
	for z in [-60,85]:
		for side in [-1,1]:
			box(Vector3((w+0.30)*side,0,z),Vector3(0.55,7,0.75),DARK)
		box(Vector3(0,5.6,z),Vector3(2*w+1.2,2,0.9),DARK)
		box(Vector3(0,5.6,z),Vector3(2*w+1.25,0.09,1.0),LIME)
		for side in [-1,1]:
			var label := Label3D.new()
			label.font = preload("res://assets/Display.ttf")
			label.text = "APEX     77      /      " + ("MONZA" if road.name=="monza" else "MONACO")
			label.font_size = 86
			label.pixel_size = 0.019
			label.outline_size = 0
			label.position = Vector3(0,6.69,z+0.46*side)
			if side<0: label.rotation.y = PI
			add_child(label)
		for i in 5:
			box(Vector3((i-2)*0.58,4.88,z),Vector3(0.52,0.82,0.4),DARK)
			box(Vector3((i-2)*0.58,5.12,z+0.22),Vector3(0.27,0.27,0.08),LIME)

func build(circuit, rain:float):
	road = circuit
	wet = rain>0.0
	center = roundi((300 if road.name=="monza" else 135)/road.spacing)
	rng.seed = 77
	_begin()
	var w:float = road.half_width
	var wall:float = w+road.runoff
	var tone := Color("#374c54") if wet else TARMAC
	box(Vector3(0,-0.35,0),Vector3(4500,0.25,4500),GRASS if road.name=="monza" else Color("#a49c91"))
	for i in road.points.size():
		strip(i,-w,w,0.0,tone)
		if wet: strip(i,-1.7,1.7,0.005,TARMAC)
		for side in [-1,1]:
			strip(i,(w-0.2)*side,w*side,0.012,WHITE)
			strip(i,w*side,(w+0.9)*side,0.006,RED if i%2==0 else WHITE)
			strip(i,(w+0.9)*side,wall*side,0.0,GRASS if road.name=="monza" else STEEL)
			var d:float = wall*side
			var paint:Color = [WHITE,RED,WHITE,DARK][(i/7)%4] if road.name=="monaco" else STEEL
			quad(edge(i,d),edge(i+1,d),edge(i+1,d,1.0),edge(i,d,1.0),paint)
			strip(i,d,d+side*0.28,1.0,WHITE)
			if i%3==0:
				box(edge(i,d+side*0.22),Vector3(0.1,2.3,0.1),DARK)
				quad(edge(i,d,2.2),edge(i+3,d,2.2),edge(i+3,d,2.26),edge(i,d,2.26),DARK)
			if abs(i-center)>36:
				if road.name=="monza" and i%2==0:
					_tree(edge(i,d+side*rng.randf_range(5,29)),rng.randf_range(7.0,18.0))
				elif road.name=="monaco" and i%5==0:
					_building(edge(i,d+side*rng.randf_range(10,18)))
			if absf(road.corners[i])>0.005 and i%7==0:
				strip(i,(w+0.94)*side,(w+1.12)*side,0.01,LIME)
		if i>=center-20 and i<=center+35:
			if i%2==0: strip(i,w-3.25,w-3.11,0.009,WHITE)
			strip(i,w-1.2,w-0.98,0.009,LIME)
		if i%80 == 79: _commit()
	_stands()
	for i in 20:
		var offset := center-roundi(i*6.3/road.spacing)
		var x := -2.25 if i%2==0 else 2.25
		for side in [-1,1]:
			box(edge(offset,x+side*1.35,0.012),Vector3(0.12,0.008,3.2),WHITE)
		box(edge(offset,x,0.012)+Vector3.FORWARD*1.58,Vector3(2.78,0.008,0.12),WHITE)
	for i in 38:
		for j in 2:
			box(edge(center,-w+(i+0.5)*2.0*w/38.0,0.012)+Vector3.FORWARD*(3.4+j*0.4),Vector3(2*w/38.0,0.012,0.4),WHITE if (i+j)%2==0 else DARK)
	_commit()
	guide = MeshInstance3D.new()
	var trail := ImmediateMesh.new()
	guide.mesh = trail
	guide.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var mat := StandardMaterial3D.new()
	mat.vertex_color_use_as_albedo = true
	mat.shading_mode=BaseMaterial3D.SHADING_MODE_UNSHADED
	guide.material_override = mat
	add_child(guide)

func line_aid(index:int,velocity:float,mode:int):
	guide.visible = mode!=0
	if mode==0: return
	var trail := guide.mesh as ImmediateMesh
	trail.clear_surfaces()
	var drawing := false
	for j in range(1,32):
		var i:int = (index+j)%road.points.size()
		if mode==1 and absf(road.corners[i])<0.002 and road.speed[i]>velocity: continue
		if not drawing:
			trail.surface_begin(Mesh.PRIMITIVE_TRIANGLES)
			drawing=true
		var tone := LIME if velocity<road.speed[i] else RED
		if absf(velocity-road.speed[i])<1.5: tone = Color("#ffbc36")
		var p:Vector2 = road.line(i)
		var r:Vector2 = road.right(i)*0.30
		var f:Vector2 = road.forward(i)*1.55
		trail.surface_set_color(tone)
		for v in [p-r,p+f,p+r]:
			trail.surface_add_vertex(road.v3(v,0.045))
	if drawing: trail.surface_end()
