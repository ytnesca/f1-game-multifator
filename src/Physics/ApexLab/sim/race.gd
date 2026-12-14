extends RefCounted

const Circuit = preload("res://sim/circuit.gd")
const Profiles = preload("res://sim/profiles.gd")
const Vehicle = preload("res://sim/vehicle.gd")
const Driver = preload("res://sim/driver.gd")
const Contacts = preload("res://sim/contacts.gd")
const DT := 1.0/120.0
const AI_AIDS := {"tc":2, "abs":true, "stability":true, "recovery":true, "gearbox":0}
var track
var cars: Array = []
var sectors: Array[int] = []
var distance: Array[int] = []
var cfg: Dictionary
var assists: Dictionary
var weather: Dictionary
var elapsed := 0.0
var finished := false
var invalid := false
var impacts := 0
var water := 0.0
var applied := {}
var pit := false
var grid_start: int
var race_winner := -1

func _init(config: Dictionary, aids: Dictionary):
	cfg = config.duplicate(true)
	assists = aids
	track = Circuit.new(cfg.track)
	weather = Profiles.weather(cfg.track,cfg.rain)
	# Start on the long straight, with space for ten staggered rows behind pole.
	var count := 20 if cfg.mode == "race" else 1
	var offset := roundi((300 if cfg.track=="monza" else 135)/track.spacing)
	grid_start = offset
	for i in count:
		var car := Vehicle.new()
		var team: int = cfg.team if i == 0 else clampi((i+1)/2,1,10)
		var upgrades: float = cfg.rd if i == 0 else 0.0
		car.setup(Profiles.spec(cfg.year,cfg.model,team,upgrades,cfg.setup if i==0 else {}))
		var back := roundi(i*6.3/track.spacing)
		var sector := posmod(offset-back,track.points.size())
		var lane := 0.0 if count==1 else (-2.25 if i%2==0 else 2.25)
		car.pos = track.at(sector)+track.right(sector)*lane
		var facing: Vector2 = track.forward(sector)
		car.heading = atan2(facing.x,facing.y)
		cars.append(car)
		sectors.append(sector)
		distance.append(-back)

func position() -> int:
	var rank := 1
	for d in distance:
		if d>distance[0]: rank+=1
	return rank

func recover():
	# Return the player to the most recent valid segment, only if the slot is clear.
	var p: Vector2 = track.at(sectors[0])
	for j in range(1,cars.size()):
		if p.distance_to(cars[j].pos) < 8.0: return false
	var f: Vector2 = track.forward(sectors[0])
	cars[0].heading = atan2(f.x,f.y)
	cars[0].pos = p
	cars[0].velocity = Vector2.ZERO
	cars[0].yaw_rate = 0.0
	if cfg.mode != "race": invalid = true
	return true

func tick(input: Dictionary, autopilot := false):
	if finished: return
	elapsed += DT
	Profiles.advance_weather(weather,DT,cfg.rain,0.22 if cars.size()==1 else 1.0)
	var commands := []
	var surfaces := []
	for i in cars.size():
		var car = cars[i]
		var s := sectors[i]
		var n: int = track.points.size()
		var speed: float = car.velocity.length()
		var lateral: float = (car.pos-track.at(s)).dot(track.right(s))
		var left: float = lateral-car.spec.track_width*0.5
		var right: float = lateral+car.spec.track_width*0.5
		var pond := 1.0 if s>grid_start+45 and s<grid_start+50 and lateral>1.0 else 0.0
		var wet := Profiles.water_mm(weather, absf(lateral)<2.0,pond)
		var zone := absf(track.corners[s]) < 0.0016
		var pit_area: bool = s > grid_start-20 and s < grid_start+35 and lateral > track.half_width-3.25
		var context := {"year":cfg.year,"straight":zone,"drs_zone":zone,"in_pit":pit_area,
			"launch":elapsed<5.0,"traffic":cars}
		var look := maxi(3,roundi((5.0+speed*0.28)/track.spacing))
		var target: Vector2 = track.line(s+look)
		var limit: float = track.speed[(s+3)%n] * clampf(sqrt(float(car.spec.grip)/1.63),0.61,1.0)
		if cfg.model=="golf": limit*=0.88
		elif cfg.year<1970: limit*=0.80
		limit *= clampf(1.0-wet*0.105,0.50,1.0)
		var ctrl: Dictionary
		if i == 0 and not autopilot:
			ctrl = Driver.assist(car,input,assists,target,limit,context)
		else:
			var lane := 0.0 if cars.size()==1 else (-1.75 if i%2==0 else 1.75)
			ctrl = Driver.ai(car,track.at(s+look)+track.right(s+look)*lane,limit,context)
		if i==0:
			water = wet
			applied = ctrl
			pit = pit_area
		commands.append(ctrl)
		surfaces.append({"grass_left":absf(left)>track.half_width,
			"grass_right":absf(right)>track.half_width,"water_mm":wet})
	for i in cars.size():
		cars[i].step(DT,commands[i],surfaces[i],assists if i==0 and not autopilot else AI_AIDS)
	impacts += Contacts.grid(cars)
	for i in cars.size():
		var car = cars[i]
		var s:int = track.nearest(car.pos,sectors[i])
		var gap := s-sectors[i]
		var n: int = track.points.size()
		distance[i] += wrapi(gap,-n/2,n/2)
		sectors[i] = s
		var normal: Vector2 = track.right(s)
		var side: float = (car.pos-track.at(s)).dot(normal)
		var wall: float = track.half_width+track.runoff-car.width_m*0.5
		if absf(side)>wall:
			normal *= signf(side)
			var out: float = car.velocity.dot(normal)
			car.pos -= normal*(absf(side)-wall)
			if out>0:
				car.velocity -= normal*out*1.25
				car.damage = minf(1.0,car.damage+maxf(0,out-3.0)*0.004)
		if distance[i] >= n:
			if race_winner<0: race_winner=i
			if i==0: finished=true
