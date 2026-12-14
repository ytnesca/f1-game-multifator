extends RefCounted

# Calibração aproximada por época. SI, incluindo piloto na massa e diferencial nas marchas.
static var assets = preload("res://sim/streaming.gd").new()
const G := 9.80665
const Vehicle = preload("res://sim/vehicle.gd")
const Circuit = preload("res://sim/circuit.gd")

static func preset(name: String) -> Dictionary:
	match name:
		"downforce":
			return {"wing": 0.96, "gearing": 0.30, "ride_height": 0.40, "suspension": 0.37}
		"speed":
			return {"wing": 0.06, "gearing": 0.77, "ride_height": 0.33, "suspension": 0.67}
		"wet":
			return {"wing": 0.81, "ride_height": 0.78, "suspension": 0.18, "brakes": 0.29}
		_:
			return {"wing": 0.5, "gearing": 0.5, "ride_height": 0.5, "suspension": 0.5, "balance": 0.5, "brakes": 0.5}


static func _golf() -> Dictionary:
	# GTI de rua, aproximação de um Mk8 2.0 manual de 245 cv com pneus de verão.
	return {
		"mass": 1365.0, "power_kw": 180.0, "redline": 6700, "grip": 1.02,
		"drag_area": 0.69, "downforce_area": 0.0, "front_weight": 0.61,
		"wheelbase": 2.636, "track_width": 1.54, "length_m": 4.287, "width_m": 1.789,
		"cg_height": 0.52, "brake_power": 12.8, "wheel_radius": 0.322,
		"gear_ratios": [13.92, 8.37, 5.73, 4.23, 3.37, 2.83], "gears": 6,
		"adjustable_gears": false, "tyre": "street", "porpoising": 0.0,
		"drs": false, "active_aero": false, "ers_kw": 0.0,
	}


static func _ratios(s: Dictionary, gearing: float) -> Array:
	var ratios := []
	var top_speed := float(s.top_gear_kmh) / 3.6
	if s.adjustable_gears:
		top_speed *= 1.0 + 0.12 * gearing
	var top_ratio := float(s.redline) * TAU * float(s.wheel_radius) / (60.0 * top_speed)
	var count := int(s.gears)
	for index in count:
		# Escalonamento progressivo: menores saltos de RPM nas marchas finais.
		var progress := float(index) / float(count - 1)
		var fraction := lerpf(0.34, 0.39, clampf((count - 4) / 4.0, 0.0, 1.0))
		ratios.append(top_ratio / lerpf(fraction, 1.0, progress))
	return ratios


static func _trim(setup: Dictionary, key: String) -> float:
	return 2.0 * clampf(float(setup.get(key, 0.5)), 0.0, 1.0) - 1.0


static func spec(year: int, model: String = "formula", team: int = 1, upgrades: float = 0.0, setup: Dictionary = {}) -> Dictionary:
	var road := model == "golf"
	if not road and (year < 1950 or year > 2026 or model != "formula"):
		return {}
	var s: Dictionary = _golf() if road else assets.read_json("res://data/seasons/%d.json" % year)
	if s.is_empty() or (not road and int(s.year) != year):
		return {}
	s.model = model
	s.year = year
	s.drive = "fwd" if road else "rwd"
	var teams := 11 if year==2026 else 10
	var rank := float(clampi(team, 1, teams) - 1) / float(teams - 1)
	var development := clampf(upgrades, 0.0, 1.0)
	if not road:
		s.power_kw *= 1.0 - 0.067 * rank + 0.026 * development
		s.downforce_area *= 1.0 - 0.102 * rank + 0.042 * development
		s.drag_area *= 1.0 + 0.022 * rank - 0.018 * development
		s.grip *= 1.0 - 0.030 * rank + 0.009 * development
		s.gear_ratios = _ratios(s, _trim(setup, "gearing"))

	var wing := _trim(setup, "wing")
	var height := _trim(setup, "ride_height")
	var balance := _trim(setup, "balance")
	var brakes := _trim(setup, "brakes")
	var stiffness := _trim(setup, "suspension")
	s.ride_height_m = (0.132 + height * 0.027) if road else (0.049 + height * 0.023)
	s.cg_height += height * (0.027 if road else 0.023)
	# Abaixo da janela útil, o assoalho perde vazão e a oscilação cresce.
	if s.downforce_area > 0.0:
		var floor_gain := 1.0 - 0.073 * height - 0.15 * pow(maxf(0.0, -height - 0.3) / 0.7, 2)
		s.downforce_area *= (1.0 + 0.32 * wing) * floor_gain
		s.drag_area *= 1.0 + 0.135 * wing + 0.027 * height
		s.porpoising *= clampf(1.0 - 0.63 * height - 0.25 * stiffness, 0.15, 2.0)
	s.suspension = (0.78 if road else 1.0) + 0.22 * stiffness
	s.front_aero = (0.58 if road else s.front_weight - 0.01) + balance * 0.038
	s.brake_bias = (0.67 if road else 0.565) + balance * 0.060
	s.brake_power *= 1.0 + 0.18 * brakes
	return s


static func weather(circuit: String, rain: float = 0.0) -> Dictionary:
	var climates: Dictionary = assets.read_json("res://data/climates.json")
	var profile: Dictionary = climates.get(circuit.to_lower(), climates.get("monza", {}))
	if profile.is_empty():
		return {}
	# Começar em condição de chuva representa uma pista já molhada, em regime estacionário.
	profile.rain = clampf(rain, 0.0, 1.0)
	profile.water = profile.rain * profile.peak_rain_mm_h / (3600.0 * profile.drainage_per_s)
	profile.line = profile.water
	return profile


static func advance_weather(state: Dictionary, dt: float, rain: float, traffic: float = 1.0) -> void:
	# Integração exata de dh/dt = precipitação - k*h para chuva constante neste passo.
	if dt <= 0.0 or state.is_empty():
		return
	state.rain = clampf(rain, 0.0, 1.0)
	var rate: float = state.rain * state.peak_rain_mm_h / 3600.0
	var evaporation: float = 0.006 * (1.0 - state.humidity) * state.ambient_c / 25.0
	var drain: float = state.drainage_per_s + evaporation * (1.0 - state.rain)
	var line_drain := drain + 0.026 * clampf(traffic, 0.0, 1.0)
	state.water = lerpf(rate / drain, state.water, exp(-drain * dt))
	state.line = lerpf(rate / line_drain, state.line, exp(-line_drain * dt))


static func water_mm(state: Dictionary, on_line: bool = true, puddle: float = 0.0) -> float:
	if state.is_empty():
		return 0.0
	var film: float = state.line if on_line else state.water
	var pond: float = state.water * clampf(puddle, 0.0, 1.0) * state.ponding_factor
	return clampf(film + pond, 0.0, 15.0)


static func monaco_time(s: Dictionary) -> float:
	# Envoltória de velocidade em malha fechada: aderência lateral, propulsão e frenagem.
	var circuit := Circuit.new("monaco")
	var speeds := PackedFloat64Array()
	var power: float = 1000.0 * (s.power_kw + 0.5 * s.ers_kw) * 0.91
	var drag: float = Vehicle.AIR_HALF_DENSITY * s.drag_area
	var aero: float = Vehicle.AIR_HALF_DENSITY * s.downforce_area
	var weight: float = s.mass * G
	var mu: float = s.grip
	var max_speed: float = TAU * s.wheel_radius * s.redline / (60.0 * s.gear_ratios.back())
	for curvature in circuit.corners:
		# m v²/R <= μ (m g + ½ρ ClA v²).
		var denom: float = s.mass * absf(curvature) - mu * aero
		var limit := max_speed
		if denom > 0.0:
			limit = minf(limit, sqrt(mu * weight / denom))
		speeds.append(limit)
	var drive_fraction: float = s.front_weight if s.drive == "fwd" else 1.0 - s.front_weight
	# Mais de uma passagem para propagar os limites entre o fim e o início da volta.
	for _iteration in 3:
		for i in speeds.size():
			var next := (i + 1) % speeds.size()
			var v := speeds[i]
			var traction := mu * (weight + aero * v * v) * drive_fraction
			var thrust := minf(traction, power / maxf(v, 1.0))
			var acceleration: float = (thrust - drag * v * v - 0.015 * weight) / s.mass
			speeds[next] = minf(speeds[next], sqrt(maxf(0.0, v * v + 2.0 * acceleration * circuit.spacing)))
		for i in range(speeds.size() - 1, -1, -1):
			var v := speeds[(i + 1) % speeds.size()]
			var decel: float = minf(s.brake_power, mu * (weight + aero * v * v) / s.mass) + drag * v * v / s.mass
			speeds[i] = minf(speeds[i], sqrt(v * v + 2.0 * decel * circuit.spacing))
	var seconds := 0.0
	for i in speeds.size():
		seconds += 2.0 * circuit.spacing / (speeds[i] + speeds[(i + 1) % speeds.size()])
	return seconds
