extends Control
## Race instrumentation. Map geometry is cached per circuit, markers move per tick.

const DISPLAY := preload("res://assets/Display.ttf")
const BODY := preload("res://assets/Body.ttf")
const LIME := Color("#d3ff40")
const CORAL := Color("#ff7756")
const PAPER := Color("#f7faf7")
const MUTED := Color("#adc3ca")
const PANEL := Color("#07191fef")
const RAIL := Color("#32474e")

var race
var mobile := false
var _circuit
var _map_path := PackedVector2Array()
var _map_center := Vector2.ZERO
var _map_scale := 1.0


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	focus_mode = Control.FOCUS_NONE
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)


func _draw() -> void:
	if race == null or race.cars.is_empty() or size.y <= 0.0:
		return
	var scale_factor := minf(size.x / 1280.0, size.y / 720.0)
	var scale_xy := Vector2.ONE * scale_factor
	var margin := 32.0 if mobile else 24.0
	draw_set_transform(Vector2(margin, 22) * scale_factor, 0, scale_xy)
	_draw_lap()
	draw_set_transform(Vector2(size.x - 251 * scale_factor, 82 * scale_factor), 0, scale_xy)
	_draw_map()
	draw_set_transform(Vector2(size.x / 2.0, size.y - margin * scale_factor), 0, scale_xy)
	_draw_cluster(race.cars[0])
	draw_set_transform(Vector2.ZERO)


func _label(value: String, x: float, y: float, pixels: int, ink: Color, font: Font = BODY) -> void:
	draw_string(font, Vector2(x, y), value, HORIZONTAL_ALIGNMENT_LEFT, -1, pixels, ink)


func _right(value: String, x: float, y: float, pixels: int, ink: Color, font: Font = BODY) -> void:
	var width := font.get_string_size(value, HORIZONTAL_ALIGNMENT_LEFT, -1, pixels).x
	_label(value, x - width, y, pixels, ink, font)


func _draw_lap() -> void:
	var route: String = "MONZA" if race.cfg.track == "monza" else "MÔNACO"
	var progress := clampf(float(race.distance[0]) / race.track.points.size(), 0, 1)
	var millis := floori(race.elapsed * 1000)
	var clock := "%d:%02d.%03d" % [millis / 60000, (millis / 1000) % 60, millis % 1000]
	draw_colored_polygon(PackedVector2Array([
		Vector2.ZERO, Vector2(285, 0), Vector2(285, 63), Vector2(273, 75), Vector2(0, 75)
	]), PANEL)
	draw_rect(Rect2(0, 0, 4, 75), LIME)
	draw_line(Vector2(100, 15), Vector2(100, 58), RAIL, 1.0)
	if race.cars.size() > 1:
		_label("POSIÇÃO", 16, 22, 12, MUTED)
		_label("%02d" % race.position(), 15, 59, 43, LIME, DISPLAY)
		_label("/ %d" % race.cars.size(), 57, 56, 15, PAPER)
	else:
		_label("VOLTA", 16, 22, 12, MUTED)
		_label("%d%%" % floori(progress * 100.0), 15, 59, 39, LIME, DISPLAY)
	_label(route, 116, 22, 13, MUTED)
	_right(str(race.cfg.year), 268, 22, 13, MUTED)
	_label(clock, 115, 59, 39, CORAL if race.invalid else PAPER, DISPLAY)
	draw_rect(Rect2(0, 75, 273, 3), RAIL)
	draw_rect(Rect2(0, 75, 273 * progress, 3), LIME)
	if race.invalid:
		draw_rect(Rect2(0, 84, 151, 26), PANEL)
		_label("VOLTA INVÁLIDA", 12, 102, 14, CORAL)


func _map_xy(pos: Vector2) -> Vector2:
	# The circuit's long axis runs along world Y. Rotate it into the wide map.
	var delta := (pos - _map_center) * _map_scale
	return Vector2(delta.y, delta.x)


func _draw_map() -> void:
	if _circuit != race.track:
		_circuit = race.track
		_map_path.clear()
		var bounds := Rect2(_circuit.points[0], Vector2.ZERO)
		for point in _circuit.points:
			bounds = bounds.expand(point)
		_map_center = bounds.get_center()
		_map_scale = minf(168.0 / bounds.size.y, 86.0 / bounds.size.x)
		for i in range(0, _circuit.points.size(), 4):
			_map_path.append(_map_xy(_circuit.points[i]))
		_map_path.append(_map_path[0])
	draw_polyline(_map_path, PANEL, 8.5, true)
	draw_polyline(_map_path, Color("#d1dfe2"), 3.5, true)
	var start := _map_xy(_circuit.at(race.grid_start))
	draw_line(start + Vector2(0, -6), start + Vector2(0, 6), PAPER, 2.0)
	for i in range(1, race.cars.size()):
		var other := _map_xy(race.cars[i].pos)
		draw_circle(other, 4, PANEL, true, -1.0, true)
		draw_circle(other, 2.5, CORAL, true, -1.0, true)
	var player := _map_xy(race.cars[0].pos)
	draw_circle(player, 8, PANEL, true, -1.0, true)
	draw_circle(player, 5.5, LIME, true, -1.0, true)


func _draw_cluster(car) -> void:
	draw_colored_polygon(PackedVector2Array([
		Vector2(-183, -105), Vector2(183, -105), Vector2(183, -11),
		Vector2(172, 0), Vector2(-172, 0), Vector2(-183, -11)
	]), PANEL)
	var revs := clampf(car.rpm / car.spec.redline, 0, 1)
	for i in 24:
		var lit := (i + 1) <= roundi(revs * 24.0)
		var color := CORAL if i >= 21 else LIME
		draw_rect(Rect2(-167 + 14 * i, -93, 11.5, 5), color if lit else RAIL)
	var suggest: bool = race.assists.get("gearbox", 0) == 2 and car.gear != car.suggested_gear
	draw_rect(Rect2(-167, -77, 56, 63), LIME)
	_label(str(car.gear), -152, -25, 56, PANEL, DISPLAY)
	_right(str(roundi(car.speed_kmh)), -6, -27, 67, PAPER, DISPLAY)
	_label("KM/H", 6, -29, 14, MUTED)
	_label("%d RPM" % roundi(car.rpm), -94, -10, 12, MUTED)
	draw_line(Vector2(62, -76), Vector2(62, -14), RAIL, 1.0)
	var has_ers: bool = car.spec.ers_kw > 0.0
	if has_ers:
		_label("ERS", 76, -58, 13, MUTED)
		_right("%d%%" % roundi(car.energy_kj / 40.0), 167, -58, 16, LIME)
		draw_rect(Rect2(76, -51, 91, 4), RAIL)
		draw_rect(Rect2(76, -51, 91 * car.energy_kj / 4000.0, 4), LIME)
	else:
		_label("TRAÇÃO", 76, -61, 12, MUTED)
		_label(str(car.spec.drive).to_upper(), 76, -44, 15, PAPER)
	_label("DANO", 76, -21, 13, MUTED)
	_right("%d%%" % roundi(car.damage * 100), 167, -21, 15, CORAL if car.damage > 0.05 else PAPER)
	var info := ""
	var ink := LIME
	if car.aquaplaning > 0.15:
		info = "AQUAPLANAGEM"
		ink = CORAL
	elif car.locked:
		info = "RODAS TRAVADAS"
		ink = CORAL
	elif race.pit:
		info = "PIT LANE"
	elif suggest:
		info = "MARCHA SUGERIDA   %d" % car.suggested_gear
	elif car.spec.active_aero and race.applied.get("xz", false):
		info = "AERO   /   MODO X"
	elif car.spec.drs and race.applied.get("drs", false):
		info = "DRS ABERTO"
	elif has_ers and race.applied.get("ers", false) and car.energy_kj > 0:
		info = "ERS ATIVO"
	if not info.is_empty():
		var half := BODY.get_string_size(info, HORIZONTAL_ALIGNMENT_LEFT, -1, 14).x * 0.5
		draw_rect(Rect2(-half - 13, -138, 2 * half + 26, 27), PANEL)
		_label(info, -half, -119, 14, ink)
