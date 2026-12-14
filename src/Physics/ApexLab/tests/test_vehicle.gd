extends RefCounted

const Vehicle = preload("res://sim/vehicle.gd")
const Profiles = preload("res://sim/profiles.gd")
const Circuit = preload("res://sim/circuit.gd")
const DT := 1.0 / 120.0

static func _car(speed_kmh: float, model := "formula"):
	var car := Vehicle.new()
	car.setup(Profiles.spec(2025, model, 1, 0.0, {}))
	car.velocity.y = speed_kmh / 3.6
	return car

static func _monza() -> Dictionary:
	var car = _car(0.0)
	var repeat = _car(0.0)
	var track := Circuit.new("monza")
	var nearest := roundi(300.0 / track.spacing)
	var offset := 0.0
	var peak := 0.0
	var matched := true
	for tick in 960:
		var input := {"throttle": tick / 959.0}
		nearest = track.nearest(car.pos, nearest)
		var lateral: float = track.right(nearest).dot(car.pos - track.at(nearest))
		offset = maxf(offset, absf(lateral))
		var edge: float = track.half_width - car.spec.track_width * 0.5
		var surface := {"grass_left": lateral < -edge, "grass_right": lateral > edge}
		car.step(DT, input, surface, {})
		repeat.step(DT, input, surface, {})
		peak = maxf(peak, absf(rad_to_deg(car.heading)))
		matched = matched and car.pos == repeat.pos and car.velocity == repeat.velocity and car.heading == repeat.heading
	return {"pass": peak < 1.5 and matched and offset < 0.2 and car.speed_kmh > 140.0 and car.pos.y > 100.0,
		"detail": "8 s, 0–100%%, %.1f km/h, %.1f m, pico %.4f°, repetição idêntica: %s" % [
			car.speed_kmh, car.pos.y, peak, matched]}

static func _braking(with_abs: bool) -> Dictionary:
	var car = _car(320.0)
	# Avoid a vacuous symmetry check: introduce small yaw rate and sideslip.
	car.yaw_rate = 0.002
	car.velocity.x = 0.05
	var peak := 0.0
	var time := 0.0
	var lock_ticks := 0
	for i in 720:
		car.step(DT, {"brake": minf(1.0, i / 180.0)}, {}, {"abs": with_abs})
		peak = maxf(peak, absf(rad_to_deg(car.heading)))
		time += DT
		if car.locked:
			lock_ticks += 1
		if car.speed_kmh <= 80.0:
			break
	var valid_lock := (lock_ticks == 0) if with_abs else (lock_ticks > 0)
	return {"pass": peak < 1.5 and car.speed_kmh <= 80.0 and absf(car.pos.x) < 1.5 and valid_lock,
		"detail": "320 → %.1f km/h, %.2f s, pico %.3f°, desvio %.3f m, travamento %d ticks" % [
			car.speed_kmh, time, peak, car.pos.x, lock_ticks]}

static func _grass() -> Dictionary:
	var left = _car(220.0)
	var right = _car(220.0)
	var reference = _car(220.0)
	var controls := {"throttle": 0.8}
	for i in 80:
		left.step(DT, controls, {"grass_left": true}, {"tc": 0})
		right.step(DT, controls, {"grass_right": true}, {"tc": 0})
		reference.step(DT, controls, {}, {"tc": 0})
	var difference := absf(left.heading + right.heading)
	return {"pass": left.heading < -0.005 and right.heading > 0.005 and difference < 0.0001 and absf(reference.heading) < 0.001,
		"detail": "220 km/h sem TC, grama à esquerda %.2f°, à direita %.2f°, seco %.2f°" % [
			rad_to_deg(left.heading), rad_to_deg(right.heading), rad_to_deg(reference.heading)]}

static func _rain() -> Dictionary:
	var losses: Array[float] = []
	var lateral_changes: Array[float] = []
	for depth in [0.0, 3.0, 6.0, 12.0]:
		var car = _car(220.0)
		for tick in 12:
			car.step(DT, {"steer": 0.25}, {"water_mm": depth}, {})
		losses.append(car.aquaplaning)
		lateral_changes.append(absf(car.velocity.x))
	var slow = _car(20.0)
	slow.step(DT, {}, {"water_mm": 12.0}, {})
	var monotonic := true
	for i in range(1, 4):
		monotonic = monotonic and losses[i] > losses[i - 1] and lateral_changes[i] < lateral_changes[i - 1]
	return {"pass": monotonic and losses[0] == 0.0 and losses[3] > 0.7 and slow.aquaplaning < 0.05,
		"detail": "0/3/6/12 mm a 220 km/h: %.0f/%.0f/%.0f/%.0f%% de sustentação, Δv lateral %.3f → %.3f m/s" % [
			losses[0] * 100, losses[1] * 100, losses[2] * 100, losses[3] * 100, lateral_changes[0], lateral_changes[3]]}

static func _traction() -> Dictionary:
	var angles: Array[float] = []
	for mode in [0, 2]:
		var car = _car(50.0)
		for i in 120:
			car.step(DT, {"throttle": 1.0, "steer": 0.55}, {}, {"tc": mode})
		var slip := wrapf(car.heading - atan2(car.velocity.x, car.velocity.y), -PI, PI)
		angles.append(absf(rad_to_deg(slip)))
	return {"pass": angles[0] > 8.0 and angles[1] < angles[0] * 0.65,
		"detail": "Ângulo de deriva em saída de curva com acelerador pleno, TC desligado %.1f°, completo %.1f°" % angles}

static func _golf() -> Dictionary:
	var golf = _car(0.0, "golf")
	var formula = _car(0.0)
	var front_only := true
	var front_peak := 0.0
	for i in 600:
		golf.step(DT, {"throttle": 1.0}, {}, {"tc": 2})
		formula.step(DT, {"throttle": 1.0}, {}, {"tc": 2})
		front_only = front_only and golf.rear_drive_n == 0.0 and formula.front_drive_n == 0.0
		front_peak = maxf(front_peak, golf.front_drive_n)
	return {"pass": front_only and front_peak > 1000.0 and golf.mass > 1200.0 and golf.spec.grip < formula.spec.grip
			and golf.speed_kmh > 45.0 and golf.speed_kmh < 115.0 and golf.speed_kmh < formula.speed_kmh,
		"detail": "Golf %.0f kg, força dianteira máx. %.0f N, após 5 s %.1f km/h, fórmula %.1f km/h" % [
			golf.mass, front_peak, golf.speed_kmh, formula.speed_kmh]}

static func _seasons() -> Dictionary:
	var slowest := INF
	var fastest := 0.0
	var peak := 0.0
	for year in range(1950, 2027):
		var car := Vehicle.new()
		car.setup(Profiles.spec(year))
		for tick in 960:
			car.step(DT, {"throttle": tick / 959.0}, {}, {})
			peak = maxf(peak, absf(rad_to_deg(car.heading)))
		slowest = minf(slowest, car.speed_kmh)
		fastest = maxf(fastest, car.speed_kmh)
		for tick in 600:
			car.step(DT, {"brake": minf(1.0, tick / 180.0)}, {}, {})
			peak = maxf(peak, absf(rad_to_deg(car.heading)))
		if not car.velocity.is_finite() or car.speed_kmh > 1.0 or not car.pos.is_finite() or peak >= 1.5:
			return {"pass": false, "detail": "Falha de estabilidade ou de parada em %s" % year}
	return {"pass": slowest > 50.0 and fastest > slowest,
		"detail": "77 perfis, 8 s de aceleração + 5 s de frenagem. Após 8 s: %.1f a %.1f km/h, guinada máx. %.3f°." % [
			slowest, fastest, peak]}

static func run() -> Dictionary:
	return {
		"Monza • aceleração progressiva": _monza(),
		"Frenagem progressiva • ABS desligado": _braking(false),
		"Frenagem progressiva • ABS ligado": _braking(true),
		"Grama • assimetria dos dois lados": _grass(),
		"Aquaplanagem • profundidade e velocidade": _rain(),
		"Sobresterço por potência • TC": _traction(),
		"Golf GTI • eixo tracionado e aceleração": _golf(),
		"1950–2026 • arrancada e parada em reta": _seasons(),
	}
