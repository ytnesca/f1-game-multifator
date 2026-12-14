extends RefCounted

const Race = preload("res://sim/race.gd")


static func _config(track: String, mode: String) -> Dictionary:
	return {"track": track, "mode": mode, "model": "formula", "year": 2025,
		"team": 1, "rd": 0.0, "rain": 0.0, "setup": {}}


static func _same_state(a, b) -> bool:
	return a.pos == b.pos and a.velocity == b.velocity and a.heading == b.heading \
		and a.yaw_rate == b.yaw_rate and a.damage == b.damage and a.rpm == b.rpm \
		and a.gear == b.gear and a.energy_kj == b.energy_kj and a.steering_angle == b.steering_angle \
		and a.aquaplaning == b.aquaplaning and a.locked == b.locked


static func _grid() -> Dictionary:
	var config := _config("monza", "race")
	config.rain = 0.45
	var first := Race.new(config, Race.AI_AIDS)
	var replay := Race.new(config, Race.AI_AIDS)
	if first.cars.size() != 20 or replay.cars.size() != 20:
		return {"pass": false, "detail": "Largada incompleta."}
	var initial := first.distance.duplicate()
	for tick in 360:
		var input := {"throttle": minf(1.0, tick / 100.0), "steer": 0.03 * sin(tick * TAU / 360.0)}
		first.tick(input)
		replay.tick(input.duplicate())
		if first.distance != replay.distance or first.sectors != replay.sectors \
				or first.impacts != replay.impacts or first.weather != replay.weather:
			return {"pass": false, "detail": "Pista ou classificação divergente no passo %d." % tick}
		for i in 20:
			if not _same_state(first.cars[i], replay.cars[i]):
				return {"pass": false, "detail": "Carro %d divergente no passo %d." % [i, tick]}
	var moving := 0
	for i in 20:
		if first.distance[i] > initial[i] and first.cars[i].velocity.length() > 1.0:
			moving += 1
	return {"pass": moving == 20 and is_equal_approx(first.elapsed, 3.0),
		"detail": "Duas largadas com chuva, 360 passos, 7.200 estados iguais, %d carros em movimento" % moving}


static func _monza() -> Dictionary:
	var race := Race.new(_config("monza", "trial"), {})
	var car = race.cars[0]
	var start: Vector2 = car.pos
	var initial: float = car.heading
	var peak := 0.0
	for i in 960:
		race.tick({"throttle": float(i) / 959.0})
		peak = maxf(peak, absf(rad_to_deg(wrapf(car.heading - initial, -PI, PI))))
	var distance := start.distance_to(car.pos)
	return {"pass": is_equal_approx(race.elapsed, 8.0) and race.distance[0] > 0 and distance > 100.0
			and peak < 1.5 and car.speed_kmh > 140.0 and not race.invalid and car.damage == 0.0,
		"detail": "Trial, 8 s sem assistências, %.1f m, %.1f km/h, desvio de rumo máximo %.4f°" % [
			distance, car.speed_kmh, peak]}


static func _lap(wing: float) -> float:
	var config := _config("monaco", "trial")
	config.setup = {"wing": wing}
	var race := Race.new(config, Race.AI_AIDS)
	for tick in 120 * 150:
		race.tick({}, true)
		if race.finished:
			if race.invalid or race.cars[0].damage > 0.0:
				return -1.0
			return race.elapsed
	return -1.0


static func run() -> Dictionary:
	# A mesma IA percorre duas voltas a partir da imobilidade. Só a asa muda.
	var low := _lap(0.0)
	var high := _lap(1.0)
	return {
		"Grid • repetição determinística": _grid(),
		"Monza • integração com a pista": _monza(),
		"Mônaco • voltas completas com IA": {
			"pass": high > 0.0 and low > high + 0.5,
			"detail": "Asa mínima %.3f s, máxima %.3f s, diferença %.3f s" % [low, high, low - high]
		},
	}
