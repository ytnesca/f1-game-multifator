extends RefCounted

## A IA e as assistências produzem solicitações de comando. Somente o
## veículo aplica forças e atualiza a trajetória, inclusive após impactos.

static func _steer(car, target: Vector2) -> float:
	var path: Vector2 = target - car.pos
	if path.length_squared() < 0.01:
		return 0.0
	var forward := Vector2(sin(car.heading), cos(car.heading))
	var right := Vector2(forward.y, -forward.x)
	var lateral := right.dot(path)
	if forward.dot(path) <= 0.0:
		return 1.0 if lateral >= 0.0 else -1.0
	# Pure pursuit: curvatura do arco tangente à carroceria que passa pelo alvo.
	var curvature := 2.0 * lateral / path.length_squared()
	var wheelbase: float = car.wheelbase
	var angle := atan(curvature * wheelbase)
	var lock_angle: float = car.max_steer(car.velocity.length())
	return clampf(angle / maxf(lock_angle, 0.02), -1.0, 1.0)


static func _aero(output: Dictionary, aids: Dictionary, speed: float, context: Dictionary) -> void:
	var year := int(context.get("year", 2026))
	var clear: bool = output.get("brake", 0.0) <= 0.01 and absf(output.get("steer", 0.0)) < 0.21
	var straight: bool = clear and bool(context.get("straight", true))
	if aids.get("ers", false):
		output.ers = year >= 2014 and clear and output.throttle > 0.78 and speed > 15.0
	if aids.get("drs", false):
		output.drs = year >= 2011 and year <= 2025 and straight and bool(context.get("drs_zone", false))
	if aids.get("xz", false):
		output.xz = year >= 2026 and straight and speed > 22.0


static func assist(car, input: Dictionary, aids: Dictionary, target: Vector2,
		speed_mps: float, context: Dictionary = {}) -> Dictionary:
	var output := input.duplicate()
	var speed: float = car.velocity.length()
	output.throttle = clampf(input.get("throttle", 0.0), 0.0, 1.0)
	output.brake = clampf(input.get("brake", 0.0), 0.0, 1.0)
	output.steer = clampf(input.get("steer", 0.0), -1.0, 1.0)
	if aids.get("steering", false):
		var human: float = output.steer
		output.steer = lerpf(human, _steer(car, target), 0.70 * (1.0 - absf(human)))
	var level := clampi(int(aids.get("brake", 0)), 0, 3)
	var strength: float = 1.0 if aids.get("auto_brake", false) else [0.0, 0.25, 0.54, 0.80][level]
	if strength > 0.0:
		var pressure := clampf((speed - speed_mps) / 9.0, 0.0, 1.0) * strength
		output.brake = maxf(output.brake, pressure)
		output.throttle *= 1.0 - pressure
	if aids.get("start", false) and context.get("launch", speed < 12.0):
		output.throttle = minf(output.throttle, clampf(0.39 + speed * 0.044, 0.0, 1.0))
	if aids.get("pit", false) and context.get("in_pit", false):
		var limit := float(context.get("pit_limit", 80.0 / 3.6))
		output.throttle = minf(output.throttle, clampf((limit - speed) * 0.4, 0.0, 1.0))
		output.brake = maxf(output.brake, clampf((speed - limit) * 0.3, 0.0, 1.0))
	_aero(output, aids, speed, context)
	return output


static func ai(car, target: Vector2, speed_mps: float, context: Dictionary = {}) -> Dictionary:
	var forward := Vector2(sin(car.heading), cos(car.heading))
	var right := Vector2(forward.y, -forward.x)
	var speed: float = car.velocity.length()
	var gap := float(context.get("leader_gap", INF))
	var lead_speed := float(context.get("leader_speed", speed_mps))
	for other in context.get("traffic", []):
		if other == car:
			continue
		var offset: Vector2 = other.pos - car.pos
		var distance: float = offset.dot(forward) - 0.5 * (float(car.length_m) + other.length_m)
		var lane_width: float = 0.5 * (car.width_m + other.width_m) + 0.3
		if distance > -1.0 and distance < gap and absf(offset.dot(right)) < lane_width:
			gap = maxf(0.0, distance)
			lead_speed = maxf(0.0, forward.dot(other.velocity))
	var allowed: float = speed_mps * (1.0 - car.damage * 0.30)
	if gap < INF:
		# Distância para igualar a velocidade do carro à frente, com margem
		# variável conforme a velocidade. Não há teletransporte na defesa.
		var space := maxf(0.0, gap - 1.0 - 0.20 * speed)
		allowed = minf(allowed, sqrt(lead_speed * lead_speed + 18.0 * space))
	var turn := _steer(car, target)
	if forward.dot(target - car.pos) < 0.0:
		allowed = minf(allowed, 6.0)
	# Detecta rotação não solicitada, descontando o giro esperado na curva.
	var desired_yaw: float = speed * tan(turn * car.max_steer(speed)) / car.wheelbase
	var yaw_error: float = car.yaw_rate - desired_yaw
	if absf(car.yaw_rate) > 0.20 and absf(yaw_error) > 0.32 and car.yaw_rate * yaw_error > 0.0:
		allowed = minf(allowed, 11.0 / absf(yaw_error))
		turn = clampf(turn - yaw_error * 0.17, -1.0, 1.0)
	var request := {
		"steer": turn, "throttle": clampf((allowed - speed) / 5.5, 0.0, 1.0),
		"brake": clampf((speed - allowed) / 8.0, 0.0, 1.0), "shift": 0,
	}
	return assist(car, request, {"pit": true, "start": true, "ers": true,
			"drs": true, "xz": true}, target, speed_mps, context)
