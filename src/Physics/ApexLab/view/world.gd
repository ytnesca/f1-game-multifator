extends Node3D

const Car = preload("res://view/car.gd")
const Scenery = preload("res://view/scenery.gd")
const PAINT := ["ff4d17","27bdd4","915aff","1eb371","fcb833","447afc","eb416a","e5e7e6","278385","df442e"]
var camera := Camera3D.new()
var env := Environment.new()
var lights := DirectionalLight3D.new()
var cars := []
var course
var stage:Node3D
var preview
var orbit := 0.0
var cockpit := false
var spray: CPUParticles3D

func _ready():
	var background := WorldEnvironment.new()
	background.environment = env
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color("#edf6ff")
	env.ambient_light_energy = 0.57
	env.background_mode = Environment.BG_COLOR
	add_child(background)
	lights.rotation_degrees = Vector3(-43,-42,0)
	lights.light_energy = 1.34
	lights.shadow_enabled = not OS.has_feature("mobile")
	lights.directional_shadow_max_distance=42.0
	lights.shadow_bias=0.035
	add_child(lights)
	add_child(camera)
	camera.near=0.09
	camera.far=1300.0

func _empty():
	if stage: stage.free()
	cars.clear()
	preview = null
	course = null
	spray = null
	stage=Node3D.new()
	add_child(stage)

func studio(model:String):
	_empty()
	env.fog_enabled=false
	env.background_mode=Environment.BG_COLOR
	env.background_color=Color("#0b1822")
	var ground := MeshInstance3D.new()
	var floor_mesh := PlaneMesh.new()
	floor_mesh.size=Vector2(110,110)
	var mat := ShaderMaterial.new()
	mat.shader=preload("res://view/garage.gdshader")
	floor_mesh.material=mat
	ground.mesh=floor_mesh
	ground.position.y=-0.014
	stage.add_child(ground)
	preview=Car.new()
	stage.add_child(preview)
	preview.build(model,Color(PAINT[0]))
	camera.fov=32.0
	camera.position=Vector3(-5.5,2.02,-5.4)
	camera.look_at(Vector3(1.50,0.60,-0.58))
	var rim := DirectionalLight3D.new()
	rim.rotation_degrees=Vector3(-27,145.0,0)
	rim.light_color=Color("#a9e7ff")
	rim.light_energy=0.54
	stage.add_child(rim)
	lights.rotation_degrees=Vector3(-43,62,0)
	orbit = 0.0

func showroom(dt:float):
	orbit += dt
	if preview: preview.rotation.y = -0.03+0.078*sin(orbit*0.32)

func launch(race):
	_empty()
	var wet:bool = race.cfg.rain>0
	env.background_mode=Environment.BG_SKY
	var sky := Sky.new()
	var atmosphere := ProceduralSkyMaterial.new()
	atmosphere.sky_top_color = Color("#2b70bd") if not wet else Color("#546878")
	atmosphere.sky_horizon_color = Color("#d2e6ee") if not wet else Color("#99acb1")
	atmosphere.ground_horizon_color=atmosphere.sky_horizon_color
	sky.sky_material=atmosphere
	env.sky=sky
	env.fog_enabled=true
	env.fog_density=0.0032 if wet else 0.0013
	env.fog_light_color=atmosphere.sky_horizon_color
	lights.rotation_degrees=Vector3(-48,145,0)
	course=Scenery.new()
	stage.add_child(course)
	course.build(race.track,race.cfg.rain)
	for i in race.cars.size():
		var car := Car.new()
		stage.add_child(car)
		car.build(race.cfg.model, Color(PAINT[i%10]),i!=0)
		var v = race.cars[i]
		if race.cfg.model!="golf":
			car.scale = Vector3(v.width_m/1.9,1.0,v.length_m/5.34)
		cars.append(car)
	if wet:
		spray=CPUParticles3D.new()
		spray.amount=700
		spray.lifetime=0.56
		spray.emission_shape=CPUParticles3D.EMISSION_SHAPE_BOX
		spray.emission_box_extents=Vector3(9,1,11)
		spray.direction=Vector3(0,-1,0)
		spray.spread=4.0
		spray.initial_velocity_min=14
		spray.initial_velocity_max=17
		spray.local_coords=true
		var drop:=BoxMesh.new()
		drop.size=Vector3(0.007,0.21,0.007)
		spray.mesh=drop
		stage.add_child(spray)
	sync(race,0.0)

func sync(race,dt:float):
	for i in cars.size():
		var v = race.cars[i]
		var car = cars[i]
		car.position=race.track.v3(v.pos)
		car.rotation.y=-v.heading
		car.animate(v.steering_angle,v.velocity.length(),dt)
	var player = race.cars[0]
	var ahead:=Vector3(sin(player.heading),0,-cos(player.heading))
	var car_pos:Vector3=cars[0].position
	var desired := car_pos-ahead*7.8+Vector3.UP*3.30
	if cockpit: desired = car_pos + ahead * 0.48 + Vector3.UP * (1.62 if race.cfg.model=="golf" else 1.13)
	camera.position=desired
	camera.fov=(74.0 if cockpit else 61.0)+minf(6,player.speed_kmh/55.0)
	camera.look_at(car_pos+ahead*12.0+Vector3.UP*0.40)
	course.line_aid(race.sectors[0],player.velocity.length(),race.assists.line)
	if spray: spray.position=camera.position+ahead*7.0+Vector3.UP*4.0
