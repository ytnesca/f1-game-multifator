extends RefCounted

const Contacts = preload("res://sim/contacts.gd")
const Driver = preload("res://sim/driver.gd")
const Vehicle = preload("res://sim/vehicle.gd")


static func _body(at: Vector2, v: Vector2):
	var car = Vehicle.new()
	car.pos = at
	car.velocity = v
	car.mass = 800.0
	car.inertia = 2000.0
	car.length_m = 5.0
	car.width_m = 2.0
	car.wheelbase = 3.3
	return car


static func _momentum(body) -> Vector2:
	return body.velocity * body.mass


static func _angular(body) -> float:
	# Ângulo de rumo positivo à direita. O momento orbital usa o sinal inverso.
	return body.inertia * body.yaw_rate - body.pos.cross(_momentum(body))


static func _energy(body) -> float:
	return 0.5 * (body.mass * body.velocity.length_squared() + body.inertia * body.yaw_rate * body.yaw_rate)


static func run() -> Dictionary:
	var results := {}
	var a = _body(Vector2.ZERO, Vector2(0, 43))
	var b = _body(Vector2(0.9, 4.9995), Vector2(0, 25))
	b.mass = 1000.0
	b.inertia = 2400.0
	var momentum := _momentum(a) + _momentum(b)
	var angular := _angular(a) + _angular(b)
	var energy := _energy(a) + _energy(b)
	var hit := Contacts.resolve(a, b)
	var dp := (momentum - _momentum(a) - _momentum(b)).length()
	var dl := absf(angular - _angular(a) - _angular(b))
	var dissipated := energy - _energy(a) - _energy(b)
	results["impacto_descentrado"] = {
		"pass": hit and a.velocity.y < 43.0 and b.velocity.y > 25.0
			and absf(a.yaw_rate) > 0.1 and absf(b.yaw_rate) > 0.1
			and a.damage > 0.0 and b.damage > 0.0
			and dp < 0.02 and dl < 0.02 and dissipated > 0.0,
		"detail": "v = %.2f / %.2f m/s, guinada = %.3f / %.3f rad/s, |Δp| = %.5f kg·m/s, |ΔL| = %.5f kg·m²/s, dissipação = %.0f J" % [
			a.velocity.y, b.velocity.y, a.yaw_rate, b.yaw_rate, dp, dl, dissipated],
	}
	var after := Driver.ai(b, Vector2(0.9, 65), 60.0)
	results["ia_reage_ao_contato"] = {
		"pass": after.brake > 0.0 and after.throttle == 0.0 and absf(after.steer) > 0.0,
		"detail": "Comandos após toque: freio %.2f, esterço %.2f." % [after.brake, after.steer],
	}

	var offset := Vector2(0.7071068, -0.7071068)
	var c = _body(Vector2.ZERO, Vector2.ZERO)
	var d = _body(offset * 2.05, offset * 3.0)
	c.heading = PI * 0.25
	d.heading = c.heading
	var clear := not Contacts.resolve(c, d)
	d.pos = offset * 1.85
	var separating := Contacts.resolve(c, d)
	results["sat_carrocerias_orientadas"] = {
		"pass": clear and separating and c.damage == 0.0 and d.damage == 0.0
			and c.velocity == Vector2.ZERO and c.pos.distance_to(d.pos) >= 1.998,
		"detail": "Distância lateral pós-correção %.4f m, sem dano para corpos se afastando." % c.pos.distance_to(d.pos),
	}

	var cars := []
	for i in 10:
		cars.append(_body(Vector2(i * 8, 0), Vector2(0, 40)))
		cars.append(_body(Vector2(i * 8, 4.96), Vector2(0, 22)))
	var contacts := Contacts.grid(cars)
	var changed := 0
	for i in cars.size():
		var body = cars[i]
		if body.damage > 0 and absf(body.yaw_rate) < 0.0001 and body.velocity.y > 22 and body.velocity.y < 40:
			changed += 1
	results["grid_20"] = {
		"pass": contacts == 10 and changed == 20,
		"detail": "%d contatos simétricos, %d de 20 veículos com transferência de momento e sem guinada espúria." % [contacts, changed],
	}

	var test = _body(Vector2.ZERO, Vector2(0, 40))
	var target := Vector2(6, 28)
	var command := {"steer": 0.0, "throttle": 1.0, "brake": 0.0, "shift": 1}
	var free := Driver.assist(test, command, {}, target, 20.0)
	var light := Driver.assist(test, command, {"brake": 1}, target, 20.0)
	var medium := Driver.assist(test, command, {"brake": 2}, target, 20.0)
	var high := Driver.assist(test, command, {"brake": 3}, target, 20.0)
	var auto := Driver.assist(test, command, {"auto_brake": true, "steering": true}, target, 20.0)
	var pit := Driver.assist(test, command, {"pit": true}, target, 60.0, {"in_pit": true})
	var era := {"drs": true, "ers": true, "xz": true}
	var zoned := {"drs_zone": true, "year": 2025}
	var old := Driver.assist(test, command, era, target, 60.0, zoned)
	zoned.year = 2026
	var modern := Driver.assist(test, command, era, target, 60.0, zoned)
	var launch := Driver.assist(c, command, {"start": true}, target, 60.0)
	results["assistencias_fisicas"] = {
		"pass": free == command and free.brake < light.brake and light.brake < medium.brake
			and medium.brake < high.brake and high.brake < auto.brake and auto.steer > 0.0
			and pit.throttle == 0.0 and pit.brake > 0.0 and launch.throttle < 1.0
			and old.ers and old.drs and not old.xz and modern.ers and not modern.drs and modern.xz,
		"detail": "Pressões de freio %.2f / %.2f / %.2f / %.2f / %.2f. Testes de direção, largada, box, ERS e DRS/X-Z." % [
			free.brake, light.brake, medium.brake, high.brake, auto.brake],
	}
	return results
