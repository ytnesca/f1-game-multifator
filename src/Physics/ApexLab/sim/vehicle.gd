extends RefCounted

# Four contact patches in SI units. Local +X points right, +Y points forward.
# Positive yaw is a right turn. The race advances at fixed 1/120 s ticks.
const G := 9.80665
const AIR_HALF_DENSITY := 0.6125

var spec: Dictionary
var pos := Vector2.ZERO
var velocity := Vector2.ZERO
var heading := 0.0
var yaw_rate := 0.0
var mass := 800.0
var inertia := 1600.0
var length_m := 5.55
var width_m := 2.0
var wheelbase := 3.6
var damage := 0.0
var gear := 1
var suggested_gear := 1
var rpm := 0.0
var speed_kmh: float:
	get: return velocity.length() * 3.6
var steering_angle := 0.0
var aquaplaning := 0.0
var locked := false
var front_drive_n := 0.0
var rear_drive_n := 0.0
var downforce_n := 0.0
var energy_kj := 4000.0
var _last_accel := Vector2.ZERO
var _shift_left := 0.0
var _bounce_phase := 0.0
var _drive_front := false
var _ratios: Array
var _redline := 0.0
var _wheel_radius := 0.0

func setup(parameters: Dictionary) -> void:
	spec = parameters.duplicate(true)
	mass = spec.mass
	length_m = spec.length_m
	width_m = spec.width_m
	wheelbase = spec.wheelbase
	inertia = mass * (pow(0.38 * length_m, 2) + pow(0.26 * width_m, 2))
	_drive_front = spec.drive == "fwd"
	_ratios = spec.gear_ratios
	_redline = spec.redline
	_wheel_radius = spec.wheel_radius
	gear = 1
	suggested_gear = 1
	rpm = _redline * 0.18
	energy_kj = 4000.0
	damage = 0.0
	_last_accel = Vector2.ZERO
	_shift_left = 0.0
	_bounce_phase = 0.0
	steering_angle = 0.0
	yaw_rate = 0.0
	velocity = Vector2.ZERO
	heading = 0.0
	pos = Vector2.ZERO
	locked = false
	aquaplaning = 0.0
	front_drive_n = 0.0
	rear_drive_n = 0.0
	downforce_n = 0.0

func max_steer(speed: float) -> float:
	# A progressive rack reduces sensitivity to digital input at high speed.
	return deg_to_rad(4.0 + 27.0 / (1.0 + pow(speed / 12.0, 2)))

static func _pacejka(slip: float, b: float, c: float, e: float) -> float:
	var t := b * slip
	return sin(c * atan(t - e * (t - atan(t))))

static func _water_loss(speed: float, depth: float) -> float:
	# Smooth dynamic-pressure proxy. A thin film changes friction but cannot
	# lift the contact patch at low speed. Deep standing water lowers onset.
	var onset := 54.0 / sqrt(maxf(0.25, depth))
	return 0.92 * smoothstep(0.3, 10.0, depth) * smoothstep(onset * 0.65, onset * 1.8, speed)

func _engine(dt: float, speed: float, controls: Dictionary, gearbox: int) -> float:
	var wheel_rpm := speed * (60.0 / TAU) / _wheel_radius
	suggested_gear = gear
	while suggested_gear < _ratios.size() and wheel_rpm * float(_ratios[suggested_gear - 1]) >= _redline * 0.985:
		suggested_gear += 1
	while suggested_gear > 1 and wheel_rpm * float(_ratios[suggested_gear - 2]) < _redline * 0.86:
		suggested_gear -= 1
	_shift_left = maxf(0.0, _shift_left - dt)
	var requested := suggested_gear if gearbox == 0 else clampi(gear + int(controls.get("shift", 0)), 1, _ratios.size())
	if requested != gear and _shift_left <= 0.0:
		gear = requested
		_shift_left = 0.04 if int(spec.year) >= 1990 and not _drive_front else 0.19
	var ratio := float(_ratios[gear - 1])
	rpm = clampf(wheel_rpm * ratio, _redline * 0.18, _redline * 1.05)
	var throttle := clampf(controls.get("throttle", 0.0), 0.0, 1.0)
	if rpm >= _redline * 1.01 or _shift_left > 0.0:
		return 0.0
	var power_kw := float(spec.power_kw) * (1.0 - damage * 0.5)
	var boost := 0.0
	if controls.get("ers", false) and energy_kj > 0.0:
		boost = minf(float(spec.ers_kw), energy_kj / dt)
		energy_kj -= boost * throttle * dt
	# Normalized torque curve with clutch slip at launch and a rev limiter.
	var torque_peak := power_kw * 1000.0 / (_redline * 0.88 * TAU / 60.0)
	var torque := torque_peak * (1.0 - 0.58 * pow(rpm / _redline - 0.68, 2))
	var engine_force := torque * ratio * 0.94 / _wheel_radius
	return throttle * (engine_force + boost * 1000.0 / maxf(16.0, speed))

func step(dt: float, controls: Dictionary, surface: Dictionary, assists: Dictionary) -> void:
	if dt <= 0.0:
		return
	var forward := Vector2(sin(heading), cos(heading))
	var right := Vector2(forward.y, -forward.x)
	var longitudinal := velocity.dot(forward)
	var lateral := velocity.dot(right)
	var speed := velocity.length()
	var steer := clampf(controls.get("steer", 0.0), -1.0, 1.0)
	var target_steer := steer * max_steer(speed)
	if assists.get("recovery", false) and longitudinal > 4.0:
		target_steer += clampf(atan2(lateral, longitudinal) * 0.7 - yaw_rate * 0.08, -0.3, 0.3)
	steering_angle = move_toward(steering_angle, target_steer, dt * 2.2)
	var brake := clampf(controls.get("brake", 0.0), 0.0, 1.0)
	var drive := _engine(dt, maxf(0.0, longitudinal), controls, int(assists.get("gearbox", 0)))
	var brake_request := brake * float(spec.brake_power) * mass
	var brake_total := minf(brake_request, absf(longitudinal) * mass / dt + drive)
	if float(spec.ers_kw) > 0.0:
		energy_kj = minf(4000.0, energy_kj + minf(brake_total * speed * 0.00045, float(spec.ers_kw)) * dt)
	var water := maxf(0.0, surface.get("water_mm", 0.0))
	aquaplaning = _water_loss(speed, water)
	var wet_grip := (1.0 - 0.35 * (1.0 - exp(-water * 0.55))) * (1.0 - aquaplaning)
	var pressure := AIR_HALF_DENSITY * longitudinal * longitudinal
	var low_drag: bool = (spec.drs and controls.get("drs", false)) or (spec.active_aero and controls.get("xz", false))
	_bounce_phase = fmod(_bounce_phase + dt * TAU * (5.0 + 0.03 * speed), TAU)
	var bounce := float(spec.porpoising) * smoothstep(42.0, 75.0, speed) * sin(_bounce_phase)
	downforce_n = pressure * float(spec.downforce_area) * (1.0 + bounce) * (0.72 if low_drag else 1.0)
	downforce_n *= 1.0 - 0.4 * damage
	var drag := pressure * float(spec.drag_area) * (0.79 if low_drag else 1.0) * (1.0 + damage * 0.2)
	var weight := mass * G
	var front_fraction := float(spec.front_weight)
	var h := float(spec.cg_height)
	var track := float(spec.track_width)
	var transfer := _last_accel.y * mass * h / wheelbase
	var front_load := weight * front_fraction + downforce_n * float(spec.front_aero) - transfer
	front_load = clampf(front_load, 0.0, weight + downforce_n)
	var roll := clampf(_last_accel.x * mass * h / (track * (weight + downforce_n)), -0.49, 0.49)
	var net := Vector2(0.0, -signf(longitudinal) * drag)
	var moment := 0.0
	var tc := int(assists.get("tc", 0))
	var abs_enabled := bool(assists.get("abs", false))
	front_drive_n = 0.0
	rear_drive_n = 0.0
	locked = false
	for axle in 2:
		var front := axle == 0
		var lever := wheelbase * ((1.0 if front else 0.0) - front_fraction)
		var axle_load := front_load if front else weight + downforce_n - front_load
		var steer_angle := steering_angle if front else 0.0
		var sine := sin(steer_angle)
		var cosine := cos(steer_angle)
		var axle_drive := 0.5 * drive if front == _drive_front else 0.0
		var brake_share := float(spec.brake_bias) if front else 1.0 - float(spec.brake_bias)
		var axle_brake := 0.5 * brake_total * brake_share
		for side in [-1.0, 1.0]:
			var x := float(side) * track * 0.5
			var load := axle_load * (0.5 - float(side) * roll)
			var grass := bool(surface.get("grass_left" if x < 0.0 else "grass_right", false))
			var mu := float(spec.grip) * wet_grip * (0.29 if grass else 1.0)
			var limit := maxf(0.0001, load * mu * pow(maxf(0.15, 4.0 * load / weight), -0.065))
			var vx := lateral + yaw_rate * lever
			var vy := longitudinal - yaw_rate * x
			var along := vy * cosine + vx * sine
			var across := vx * cosine - vy * sine
			var angle := atan2(-across, maxf(4.5, absf(along)))
			var lateral_ratio := _pacejka(angle, 10.5 * float(spec.suspension), 1.36, 0.28)
			var lateral_reserve := sqrt(maxf(0.0, 1.0 - lateral_ratio * lateral_ratio))
			var max_drive := limit * lerpf(1.0, lateral_reserve, 0.94)
			var effort := axle_drive
			if tc > 0:
				effort = lerpf(effort, minf(effort, max_drive), 1.0 if tc == 2 else 0.55)
			var lockup := not abs_enabled and axle_brake > limit and absf(along) > 1.0
			var spin := effort > limit
			locked = locked or lockup
			var braking := minf(axle_brake, limit * lerpf(0.94, lateral_reserve, 0.65)) if abs_enabled else axle_brake
			var fx := effort - signf(along) * braking
			if absf(along) < 0.05 and braking > 0.0:
				fx = maxf(0.0, effort - braking) - along * mass * 0.25 / dt
			if spin or lockup:
				var slip := 1.0 if lockup else clampf(0.18 + (effort / limit - 1.0) * 0.45, 0.18, 2.0)
				fx = signf(fx) * minf(absf(fx), limit * _pacejka(slip, 10.0, 1.9, 0.97))
			fx = clampf(fx, -limit, limit)
			var fy := lateral_ratio * sqrt(maxf(0.0, limit * limit - fx * fx))
			if lockup or spin:
				fy *= 0.18 if lockup else 0.4
			if front:
				front_drive_n += minf(effort, maxf(fx, 0.0))
			else:
				rear_drive_n += minf(effort, maxf(fx, 0.0))
			var resistance := load * (0.11 if grass else 0.014) * clampf(along, -1.0, 1.0)
			fx -= resistance
			var patch := Vector2(fy * cosine + fx * sine, fx * cosine - fy * sine)
			net += patch
			moment += lever * patch.x - x * patch.y
	# Stability interventions request a bounded corrective yaw torque. With
	# all assists off the angular acceleration comes only from tire forces.
	if assists.get("stability", false):
		var target_yaw := longitudinal * tan(steering_angle) / wheelbase
		var max_yaw := float(spec.grip) * (G + downforce_n / mass) / maxf(4.0, speed)
		moment += inertia * clampf((clampf(target_yaw, -max_yaw, max_yaw) - yaw_rate) * 4.0, -3.0, 3.0)
	_last_accel = net / mass
	velocity += (right * _last_accel.x + forward * _last_accel.y) * dt
	yaw_rate += moment / inertia * dt
	heading = wrapf(heading + yaw_rate * dt, -PI, PI)
	pos += velocity * dt
