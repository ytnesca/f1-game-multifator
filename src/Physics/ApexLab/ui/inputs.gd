extends RefCounted
## Buttons enqueue a shift on the rising edge. Pedals are independent and the
## strongest deflection wins for each axis. Call reset when leaving the track.

const STICK_DEAD_ZONE := 0.13
const PEDAL_DEAD_ZONE := 0.04
const STEERING_RATE := 5.0
const THROTTLE_RATE := 3.5
const BRAKE_RATE := 6.0

var _keys := {}
var _pad_buttons := {}
var _pad_axes := {}
var _pad_id := -1
var _shifts: Array[int] = []
var _steer := 0.0
var _throttle := 0.0
var _brake := 0.0


func _init() -> void:
	Input.joy_connection_changed.connect(_pad_changed)


func _pad_changed(device: int, connected: bool) -> void:
	if not connected and device == _pad_id:
		_pad_id = -1
		_pad_buttons.clear()
		_pad_axes.clear()
		_shifts.clear()


func reset() -> void:
	_keys.clear()
	_pad_id = -1
	_pad_buttons.clear()
	_pad_axes.clear()
	_shifts.clear()
	_steer = 0.0
	_throttle = 0.0
	_brake = 0.0


func _button(held: Dictionary, code: int, down: bool, lower: int, higher: int) -> void:
	if not down:
		held.erase(code)
	elif not held.has(code):
		held[code] = true
		if code == lower or code == higher:
			_shifts.append(1 if code == higher else -1)


func key(event: InputEvent) -> void:
	if event is InputEventKey:
		if not event.echo:
			var code: int = event.keycode if event.keycode != KEY_NONE else event.physical_keycode
			_button(_keys, code, event.pressed, KEY_Q, KEY_E)
	elif event is InputEventJoypadButton or event is InputEventJoypadMotion:
		if _pad_id == -1:
			_pad_id = event.device
		if event.device != _pad_id:
			return
		if event is InputEventJoypadButton:
			_button(_pad_buttons, event.button_index, event.pressed,
				JOY_BUTTON_LEFT_SHOULDER, JOY_BUTTON_RIGHT_SHOULDER)
		else:
			_pad_axes[event.axis] = event.axis_value


func _axis(code: int, dead_zone: float) -> float:
	var value: float = _pad_axes.get(code, 0.0)
	return signf(value) * clampf((absf(value) - dead_zone) / (1.0 - dead_zone), 0.0, 1.0)


func sample(dt: float, mobile: Dictionary) -> Dictionary:
	var right := _keys.has(KEY_RIGHT) or _keys.has(KEY_D) or _pad_buttons.has(JOY_BUTTON_DPAD_RIGHT)
	var left := _keys.has(KEY_LEFT) or _keys.has(KEY_A) or _pad_buttons.has(JOY_BUTTON_DPAD_LEFT)
	var gas := _keys.has(KEY_UP) or _keys.has(KEY_W) or _pad_buttons.has(JOY_BUTTON_DPAD_UP)
	var brake := _keys.has(KEY_DOWN) or _keys.has(KEY_S) or _keys.has(KEY_SPACE) or _pad_buttons.has(JOY_BUTTON_DPAD_DOWN)
	var target := float(right) - float(left)
	_steer = move_toward(_steer, target, dt * (STEERING_RATE if target != 0.0 else 7.5))
	_throttle = move_toward(_throttle, float(gas), dt * (THROTTLE_RATE if gas else 8.0))
	_brake = move_toward(_brake, float(brake), dt * (BRAKE_RATE if brake else 10.0))
	var steer := _axis(JOY_AXIS_LEFT_X, STICK_DEAD_ZONE)
	if absf(_steer) > absf(steer):
		steer = _steer
	var touch_steer: float = mobile.get("steer", 0.0)
	if absf(touch_steer) >= absf(steer):
		steer = touch_steer
	var touch_shift: int = mobile.get("shift", 0)
	if touch_shift != 0:
		_shifts.append(touch_shift)
	var aero: bool = _keys.has(KEY_F) or _pad_buttons.has(JOY_BUTTON_X) or mobile.get("drs", false)
	var throttle := maxf(_throttle, _axis(JOY_AXIS_TRIGGER_RIGHT, PEDAL_DEAD_ZONE))
	var braking := maxf(_brake, _axis(JOY_AXIS_TRIGGER_LEFT, PEDAL_DEAD_ZONE))
	return {
		"steer": steer,
		"throttle": maxf(throttle, mobile.get("throttle", 0.0)),
		"brake": maxf(braking, mobile.get("brake", 0.0)),
		"shift": _shifts.pop_front() if not _shifts.is_empty() else 0,
		"ers": _keys.has(KEY_SHIFT) or _pad_buttons.has(JOY_BUTTON_A) or mobile.get("ers", false),
		"drs": aero,
		"xz": aero,
	}
