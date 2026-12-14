extends RefCounted

const Inputs = preload("res://ui/inputs.gd")
const Touch = preload("res://ui/touch_controls.gd")


static func _touch(pad: Control, id: int, point: Vector2, down := true, cancel := false) -> void:
	var event := InputEventScreenTouch.new()
	event.index = id
	event.position = point
	event.pressed = down
	event.canceled = cancel
	pad._input(event)


static func _drag(pad: Control, id: int, point: Vector2) -> void:
	var event := InputEventScreenDrag.new()
	event.index = id
	event.position = point
	pad._input(event)


static func _idle(sample: Dictionary) -> bool:
	return sample.steer == 0 and sample.throttle == 0 and sample.brake == 0 and sample.shift == 0 \
		and not sample.ers and not sample.drs


static func run() -> Dictionary:
	var report := {}
	var pad := Touch.new()
	pad.size = Vector2(1280, 720)
	var zones := pad.regions()
	_touch(pad, 0, zones.throttle.get_center())
	var first := pad.sample()
	_touch(pad, 1, zones.left.get_center())
	_touch(pad, 2, zones.higher.get_center())
	var three := pad.sample()
	var held := pad.sample()
	report["touch_first_press"] = {
		"pass": first.throttle == 1 and three.throttle == 1 and three.steer == -1 and three.shift == 1
			and held.shift == 0 and pad.focus_mode == Control.FOCUS_NONE and pad.mouse_filter == Control.MOUSE_FILTER_IGNORE,
		"detail": "Primeiro toque %.0f%%, dedos 0/1/2 %s, marcha mantida %d, foco %d" % [
			first.throttle * 100.0, str(three), held.shift, pad.focus_mode],
	}
	_touch(pad, 3, zones.brake.get_center())
	_touch(pad, 4, zones.ers.get_center())
	_touch(pad, 5, zones.drs.get_center())
	_drag(pad, 1, zones.right.get_center())
	_touch(pad, 2, zones.higher.get_center(), false)
	_touch(pad, 2, zones.lower.get_center())
	var six := pad.sample()
	_touch(pad, 3, Vector2.ZERO, false)
	_touch(pad, 4, Vector2.ZERO, false, true)
	var released := pad.sample()
	report["touch_six_inputs"] = {
		"pass": six.throttle == 1 and six.brake == 1 and six.ers and six.drs and six.shift == -1
			and six.steer == 1 and released.brake == 0 and not released.ers and released.drs
			and released.throttle == 1 and released.steer == 1,
		"detail": "Seis contatos %s, após liberar freio e cancelar ERS %s" % [str(six), str(released)],
	}
	pad.analog = true
	var clean := _idle(pad.sample())
	var center: Vector2 = zones.throttle.get_center()
	_touch(pad, 0, center)
	_touch(pad, 1, zones.right.get_center())
	_touch(pad, 2, zones.lower.get_center())
	var middle := pad.sample()
	_drag(pad, 0, center - Vector2(0, 200))
	var full := pad.sample()
	_drag(pad, 0, center + Vector2(0, 200))
	var empty := pad.sample()
	_drag(pad, 0, center - Vector2(0, 49.5))
	var part := pad.sample()
	report["touch_analog"] = {
		"pass": clean and is_equal_approx(middle.throttle, 0.5) and middle.steer == 1 and middle.shift == -1
			and full.throttle == 1 and empty.throttle == 0 and is_equal_approx(part.throttle, 0.75)
			and part.steer == 1 and part.shift == 0,
		"detail": "Acelerador %.2f → %.2f → %.2f → %.2f, direção %.0f" % [
			middle.throttle, full.throttle, empty.throttle, part.throttle, part.steer],
	}
	_touch(pad, 3, zones.higher.get_center())
	pad.notification(MainLoop.NOTIFICATION_APPLICATION_FOCUS_OUT)
	clean = _idle(pad.sample())
	_drag(pad, 0, center)
	_touch(pad, 99, Vector2(50, 50))
	_drag(pad, 99, center)
	_touch(pad, 7, zones.higher.get_center())
	_touch(pad, 7, center, false, true)
	var stale := pad.sample()
	pad.hide()
	_touch(pad, 1, center)
	pad.show()
	report["touch_cancel"] = {
		"pass": clean and _idle(stale) and _idle(pad.sample()),
		"detail": "Após perda de foco, arraste externo, cancelamento e pausa %s" % str(stale),
	}
	pad.size = Vector2(1792, 720)
	zones = pad.regions()
	_touch(pad, 0, zones.throttle.get_center())
	_touch(pad, 1, zones.throttle.get_center() - Vector2(0, 200.0 / 3.0))
	var strongest := pad.sample()
	_touch(pad, 1, center, false)
	var remaining := pad.sample()
	report["touch_wide_screen"] = {
		"pass": is_equal_approx(remaining.throttle, 0.5) and strongest.throttle > remaining.throttle
			and zones.throttle.end.x == pad.size.x - 30,
		"detail": "Dois dedos no pedal %.2f, após soltar um %.2f" % [strongest.throttle, remaining.throttle],
	}
	pad.free()
	_test_inputs(report)
	return report


static func _test_inputs(report: Dictionary) -> void:
	var inputs := Inputs.new()
	var dt := 1.0 / 120.0
	for code in [KEY_D, KEY_W, KEY_E, KEY_SHIFT, KEY_F]:
		var ev := InputEventKey.new()
		ev.keycode = code
		ev.pressed = true
		inputs.key(ev)
		ev.echo = true
		inputs.key(ev)
	var start := inputs.sample(dt, {})
	var second := inputs.sample(dt, {})
	var after := {}
	for i in 40:
		after = inputs.sample(dt, {})
	inputs.reset()
	report["keyboard_progression"] = {
		"pass": start.steer > 0 and start.steer < 1 and start.throttle > 0 and start.throttle < 1
			and start.shift == 1 and second.shift == 0 and after.steer == 1 and after.throttle == 1
			and after.ers and after.drs and after.xz and _idle(inputs.sample(dt, {})),
		"detail": "Acelerador %.3f → %.3f, esterço %.3f → %.3f, pulsos de marcha %d, %d" % [
			start.throttle, after.throttle, start.steer, after.steer, start.shift, second.shift],
	}
	var motion := InputEventJoypadMotion.new()
	motion.axis = JOY_AXIS_LEFT_X
	motion.axis_value = -0.10
	inputs.key(motion)
	var rest := inputs.sample(dt, {})
	motion.axis_value = -0.565
	inputs.key(motion)
	motion.axis = JOY_AXIS_TRIGGER_RIGHT
	motion.axis_value = 0.52
	inputs.key(motion)
	motion.axis = JOY_AXIS_TRIGGER_LEFT
	motion.axis_value = 0.28
	inputs.key(motion)
	var paddle := InputEventJoypadButton.new()
	paddle.button_index = JOY_BUTTON_LEFT_SHOULDER
	paddle.pressed = true
	inputs.key(paddle)
	inputs.key(paddle)
	var mixed := inputs.sample(dt, {"ers": true, "drs": true, "shift": 1})
	var next := inputs.sample(dt, {})
	inputs._pad_changed(paddle.device, false)
	report["gamepad_axes"] = {
		"pass": _idle(rest) and is_equal_approx(mixed.steer, -0.5) and is_equal_approx(mixed.throttle, 0.5)
			and is_equal_approx(mixed.brake, 0.25) and mixed.shift == -1 and mixed.ers and mixed.xz and next.shift == 1
			and _idle(inputs.sample(dt, {})),
		"detail": "Zona morta %.2f, esterço %.2f, RT %.2f, LT %.2f e marchas %d/%d" % [
			rest.steer, mixed.steer, mixed.throttle, mixed.brake, mixed.shift, next.shift],
	}
