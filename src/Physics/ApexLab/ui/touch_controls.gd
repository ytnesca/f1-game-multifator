extends Control
## One contact owns one input until release. The accelerator never steals a drag
## that started on another pedal, the pause control or elsewhere on the track.

const LIME := Color("#d3ff40")
const CORAL := Color("#ff684b")
const PAPER := Color("#f2f7f4")
const PANEL := Color("#071d23d9")
const MOUSE_ID := -2
const EDGE := 12.0

var analog := false:
	set(value):
		if value != analog:
			reset()
			analog = value

var _fingers := {}
var _shifts: Array[Dictionary] = []


func _init() -> void:
	focus_mode = Control.FOCUS_NONE
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	visibility_changed.connect(reset)


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)


func _notification(what: int) -> void:
	if what == NOTIFICATION_APPLICATION_FOCUS_OUT or what == NOTIFICATION_WM_WINDOW_FOCUS_OUT:
		reset()
	elif what == NOTIFICATION_RESIZED and is_inside_tree():
		reset()


func reset() -> void:
	_fingers.clear()
	_shifts.clear()
	queue_redraw()


func _scale_factor() -> float:
	return minf(size.x / 1280.0, size.y / 720.0)


func regions() -> Dictionary:
	# Bottom anchored coordinates. Retain equal horizontal and vertical scales on
	# ultra-wide phones, where stretching a thumb target would separate the pedals.
	var k := _scale_factor()
	if k <= 0.0:
		return {}
	var right := size.x / k
	var bottom := size.y / k
	var zones := {
		"left": Rect2(30, bottom - 140, 116, 110),
		"right": Rect2(158, bottom - 140, 116, 110),
		"ers": Rect2(30, bottom - 228, 116, 74),
		"drs": Rect2(158, bottom - 228, 116, 74),
		"lower": Rect2(right - 302, bottom - 252, 128, 64),
		"higher": Rect2(right - 302, bottom - 178, 128, 64),
		"brake": Rect2(right - 302, bottom - 104, 128, 74),
		"throttle": Rect2(right - 162, bottom - 252, 132, 222),
	}
	for key in zones:
		var rect: Rect2 = zones[key]
		zones[key] = Rect2(rect.position * k, rect.size * k)
	return zones


func _input(event: InputEvent) -> void:
	if not visible or (is_inside_tree() and not is_visible_in_tree()) or _scale_factor() <= 0.0:
		return
	if event.device == InputEvent.DEVICE_ID_EMULATION:
		# Real touch and mouse events are already processed independently.
		return
	if event is InputEventScreenTouch:
		var touch_index: int = event.index
		if event.canceled or not event.pressed:
			_release(touch_index, event.canceled)
		else:
			_press(touch_index, _local(event.position))
	elif event is InputEventScreenDrag:
		_drag(event.index, _local(event.position))
	elif event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if event.pressed:
			_press(MOUSE_ID, _local(event.position))
		else:
			_release(MOUSE_ID, event.canceled)
	elif event is InputEventMouseMotion and _fingers.has(MOUSE_ID):
		_drag(MOUSE_ID, _local(event.position))


func _local(point: Vector2) -> Vector2:
	if not is_inside_tree():
		return point
	return get_global_transform_with_canvas().affine_inverse() * point


func _press(touch_index: int, point: Vector2) -> void:
	if _fingers.has(touch_index):
		return
	var zones := regions()
	for action in zones:
		var area: Rect2 = zones[action]
		if not area.has_point(point):
			continue
		_fingers[touch_index] = {"action": action, "value": 1.0}
		if action == "lower" or action == "higher":
			_shifts.append({"owner": touch_index, "step": 1 if action == "higher" else -1})
		if action == "throttle" and analog:
			_fingers[touch_index].value = _pedal(point.y, area)
		queue_redraw()
		return


func _drag(touch_index: int, point: Vector2) -> void:
	if not _fingers.has(touch_index):
		return
	var finger: Dictionary = _fingers[touch_index]
	var zones := regions()
	if finger.action == "throttle" and analog:
		finger.value = _pedal(point.y, zones.throttle)
	else:
		if finger.action in ["left", "right"]:
			if zones.left.has_point(point):
				finger.action = "left"
			elif zones.right.has_point(point):
				finger.action = "right"
		finger.value = 1.0 if zones[finger.action].grow(EDGE * _scale_factor()).has_point(point) else 0.0
	queue_redraw()


func _pedal(y: float, area: Rect2) -> float:
	var padding := EDGE * _scale_factor()
	return clampf((area.end.y - padding - y) / (area.size.y - 2.0 * padding), 0.0, 1.0)


func _release(touch_index: int, canceled: bool) -> void:
	if canceled:
		for i in range(_shifts.size() - 1, -1, -1):
			if _shifts[i].owner == touch_index:
				_shifts.remove_at(i)
	if _fingers.erase(touch_index):
		queue_redraw()


func _pressure(action: String) -> float:
	var value := 0.0
	for id in _fingers:
		var finger: Dictionary = _fingers[id]
		if finger.action == action:
			value = maxf(value, finger.value)
	return value


func sample() -> Dictionary:
	if not visible or (is_inside_tree() and not is_visible_in_tree()):
		reset()
	var shift := 0
	if not _shifts.is_empty():
		shift = _shifts.pop_front().step
	return {
		"steer": _pressure("right") - _pressure("left"),
		"throttle": _pressure("throttle"),
		"brake": _pressure("brake"),
		"shift": shift,
		"ers": _pressure("ers") > 0.0,
		"drs": _pressure("drs") > 0.0,
	}


func _draw() -> void:
	var k := _scale_factor()
	if k <= 0.0:
		return
	var zones := regions()
	for action in zones:
		var area: Rect2 = zones[action]
		var pressure := _pressure(action)
		var accent := CORAL if action == "brake" else LIME
		var ink := accent if pressure > 0.0 or action in ["throttle", "brake"] else PAPER
		var plate := StyleBoxFlat.new()
		plate.bg_color = PANEL.lerp(Color(accent, 0.85), 0.18 * pressure)
		plate.set_corner_radius_all(roundi(15 * k))
		plate.set_border_width_all(maxi(1, roundi(k * (2 if pressure > 0.0 else 1))))
		plate.border_color = Color(ink, 0.92 if pressure > 0.0 else 0.46)
		draw_style_box(plate, area)
		var center := area.get_center()
		match action:
			"left", "right":
				var offset := Vector2(12 * k if action == "left" else -12 * k, 0)
				var rise := Vector2(0, 22 * k)
				draw_polyline(PackedVector2Array([center + offset - rise, center - offset,
					center + offset + rise]), ink, 6 * k, true)
			"higher", "lower":
				_label("+" if action == "higher" else "−", center, 34, ink)
			"ers", "drs":
				_label(action.to_upper(), center, 20, ink)
				draw_line(center + Vector2(-17, 22) * k, center + Vector2(17, 22) * k,
					Color(accent, 1.0 if pressure else 0.4), 3 * k)
			"brake":
				_label("FREIO", center, 19, ink)
			"throttle":
				if analog:
					_draw_pedal(area, pressure)
				else:
					_label("ACEL.", center + Vector2(0, 26) * k, 20, ink)
					for i in 3:
						var tip := center - Vector2(0, 14 + i * 14) * k
						draw_polyline(PackedVector2Array([tip + Vector2(-16, 9) * k, tip,
							tip + Vector2(16, 9) * k]), ink, 3 * k, true)


func _draw_pedal(area: Rect2, pressure: float) -> void:
	var k := _scale_factor()
	var rail := area.grow(-EDGE * k)
	rail.size.x = 16.0 * k
	draw_rect(rail, Color(PAPER, 0.12))
	var filled := rail
	filled.size.y *= pressure
	filled.position.y = rail.end.y - filled.size.y
	draw_rect(filled, LIME)
	for i in 11:
		var mark := Vector2(rail.end.x + 5 * k, rail.end.y - i * rail.size.y / 10.0)
		var length := 11 if i % 5 == 0 else 5
		draw_line(mark, mark + Vector2(length * k, 0), Color(PAPER, 0.6), k)
	draw_line(filled.position - Vector2(4 * k, 0), filled.position + Vector2(21 * k, 0), PAPER, 3 * k)
	_label("%d%%" % roundi(100.0 * pressure), area.get_center() + Vector2(18, -8) * k, 21, LIME)
	_label("ACEL.", area.get_center() + Vector2(18, 18) * k, 14, PAPER)


func _label(text: String, center: Vector2, height: int, ink: Color) -> void:
	var font := get_theme_default_font()
	var pixels := maxi(1, roundi(height * _scale_factor()))
	var extent := font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, pixels)
	var baseline := center + Vector2(-extent.x / 2.0, font.get_ascent(pixels) - extent.y / 2.0)
	draw_string(font, baseline, text, HORIZONTAL_ALIGNMENT_LEFT, -1, pixels, ink)
