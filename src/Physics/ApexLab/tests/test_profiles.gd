extends RefCounted

const Profiles = preload("res://sim/profiles.gd")


static func _corner(wing: float):
	var car := Profiles.Vehicle.new()
	car.setup(Profiles.spec(2025, "formula", 1, 0.0, {"wing": wing}))
	car.velocity = Vector2(0.0, 55.0)
	for tick in 60:
		car.step(1.0 / 120.0, {"steer": 0.55}, {}, {})
	return car


static func run() -> Dictionary:
	var results := {}
	var checked := 0
	var previous := []
	for year in range(1950, 2027):
		var s := Profiles.spec(year)
		if s.is_empty() or s.year != year or s.gears != s.gear_ratios.size():
			break
		var signature := [s.mass, s.power_kw, s.downforce_area, s.drag_area, s.grip]
		if signature == previous or s.mass <= 0.0 or s.power_kw <= 0.0 or s.grip <= 0.0:
			break
		previous = signature
		checked += 1
	results["Temporadas 1950–2026"] = {
		"pass": checked == 77 and Profiles.spec(1949).is_empty() and Profiles.spec(2027).is_empty(),
		"detail": "%d/77 perfis carregados, comparação de vizinhos por massa, motor, aero e pneus" % checked
	}

	var v10 := Profiles.spec(2004)
	var new_tyres := Profiles.spec(2005)
	var v8 := Profiles.spec(2008)
	var floor_decay := []
	for year in range(2022, 2026):
		floor_decay.append(Profiles.spec(year).porpoising)
	var next := Profiles.spec(2026)
	var decay := true
	for i in range(1, floor_decay.size()):
		decay = decay and floor_decay[i - 1] > floor_decay[i]
	results["Regulamentos e efeito solo"] = {
		"pass": decay and v10.grip > new_tyres.grip and v10.power_kw > v8.power_kw
			and not Profiles.spec(2025).active_aero and next.active_aero and not next.drs,
		"detail": "Oscilação 2022–25 %s, aero ativa 2026 %s" % [str(floor_decay), str(next.active_aero)]
	}

	var low := Profiles.monaco_time(Profiles.spec(2025, "formula", 1, 0.0, {"wing": 0.0}))
	var high := Profiles.monaco_time(Profiles.spec(2025, "formula", 1, 0.0, {"wing": 1.0}))
	var distance := Profiles.Circuit.new("monaco").length
	results["Mônaco • varredura de asa"] = {
		"pass": distance > 2500.0 and high > 0.0 and low > high + 0.5,
		"detail": "Perfil técnico %d m, asa mínima %.3f s, máxima %.3f s" % [distance, low, high]
	}

	var low_car = _corner(0.0)
	var high_car = _corner(1.0)
	results["Asas • resposta do veículo em curva"] = {
		"pass": high_car.downforce_n > low_car.downforce_n and high_car.velocity.x > low_car.velocity.x
			and high_car.pos.x > low_car.pos.x and low_car.pos.x > 0.0,
		"detail": "Entrada a 198 km/h por 60 ticks: %.0f N → %.0f N, avanço lateral %.3f → %.3f m" % [
			low_car.downforce_n, high_car.downforce_n, low_car.pos.x, high_car.pos.x]
	}

	var p9 := Profiles.monaco_time(Profiles.spec(2025, "formula", 9))
	var p10 := Profiles.monaco_time(Profiles.spec(2025, "formula", 10))
	var refined := Profiles.monaco_time(Profiles.spec(2025, "formula", 10, 0.0, {"wing": 0.55}))
	var upgraded := Profiles.monaco_time(Profiles.spec(2025, "formula", 10, 1.0))
	results["Equipe, treino e acerto"] = {
		"pass": p10 > p9 and absf(refined - p9) < 0.15 and upgraded < p10,
		"detail": "P9 %.3f s, P10 %.3f s, P10 com asa 55%% %.3f s, P10 com P&D %.3f s" % [p9, p10, refined, upgraded]
	}

	var adjustments := {"gearing": 0.8, "balance": 0.8, "brakes": 0.8, "suspension": 0.8, "ride_height": 0.8}
	var adjusted := Profiles.spec(2004, "formula", 1, 0.0, adjustments)
	var locked := Profiles.spec(2026, "formula", 1, 0.0, adjustments)
	results["Acerto mecânico e relações por época"] = {
		"pass": adjusted.gear_ratios != v10.gear_ratios and next.gear_ratios == locked.gear_ratios
			and adjusted.suspension > v10.suspension and adjusted.brake_power > v10.brake_power
			and adjusted.cg_height > v10.cg_height and adjusted.front_aero > v10.front_aero
			and adjusted.brake_bias > v10.brake_bias,
		"detail": "Relações ajustáveis em 2004 e travadas em 2026. CG, freio, balanço e suspensão alterados."
	}

	var wet := Profiles.weather("monza", 1.0)
	var clear := Profiles.weather("monaco", 1.0)
	var dry := Profiles.weather("monza", 0.0)
	var start := Profiles.water_mm(wet)
	var standing := Profiles.water_mm(wet, false, 1.0)
	Profiles.advance_weather(wet, 60.0, 1.0)
	var line := Profiles.water_mm(wet)
	var outside := Profiles.water_mm(wet, false)
	Profiles.advance_weather(wet, 60.0, 0.0)
	var drying := Profiles.water_mm(wet)
	Profiles.advance_weather(dry, 60.0, 1.0, 0.0)
	var rain := Profiles.water_mm(dry)
	results["Clima local • trilho progressivo"] = {
		"pass": start != Profiles.water_mm(clear) and standing > start and outside > line
			and line > drying and drying > 0.0 and rain > 0.0 and rain < start,
		"detail": "Monza com chuva, trilho %.3f mm, lado %.3f mm, poça inicial %.3f mm, trilho após estiagem %.3f mm" % [line, outside, standing, drying]
	}
	return results
