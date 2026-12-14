extends AudioStreamPlayer
## Procedural exhaust note and wet road hiss. Audio reads the simulation only.

const RATE := 16000.0
const LEAD_FRAMES := 1280  # 80 ms at this mix rate
var _playback: AudioStreamGeneratorPlayback
var _capacity := 0
var _phase := 0.0
var _frequency := 0.0
var _level := 0.0
var _tone := 0.0
var _spray := 0.0
var _noise := RandomNumberGenerator.new()
var _samples := PackedVector2Array()


func start_engine() -> void:
	if playing and _playback != null:
		return
	var generator := AudioStreamGenerator.new()
	generator.mix_rate = RATE
	generator.buffer_length = 0.12
	stream = generator
	volume_db = -12.0
	_phase = 0.0
	_frequency = 0.0
	_level = 0.0
	_tone = 0.0
	_spray = 0.0
	_noise.seed = 7731
	play()
	_playback = get_stream_playback()
	_capacity = _playback.get_frames_available()


func update_engine(race, dt: float) -> void:
	if _playback == null or not playing or race == null or race.cars.is_empty():
		return
	var free := _playback.get_frames_available()
	var frames := mini(free, LEAD_FRAMES - (_capacity - free))
	if frames <= 0:
		return
	var car = race.cars[0]
	var road_car: bool = race.cfg.model == "golf"
	var cylinders := 4 if road_car else 6
	if not road_car and race.cfg.year < 2014:
		cylinders = 10 if race.cfg.year >= 1989 and race.cfg.year <= 2005 else 8
	# The second harmonic follows the firing rate of a four-stroke engine.
	var target := clampf(car.rpm * cylinders / 240.0, 23.0, 1020.0)
	var load := clampf(race.applied.get("throttle", 0.0), 0, 1)
	var speed := clampf(car.speed_kmh / 250.0, 0, 1)
	var hiss := clampf(race.cfg.rain, 0, 1) * (0.02 + 0.15 * speed)
	var brightness := 0.22 + 0.23 * load if road_car else 0.42 + 0.34 * load
	if _frequency == 0.0:
		_frequency = target
	# Smooth abrupt gear changes and interpolate across the entire audio block.
	var response := 1.0 - exp(-maxf(dt, frames / RATE) * 29.0)
	var pitch_step := (target - _frequency) * response / frames
	var gain_step := (0.17 + 0.33 * load - _level) * response / frames
	_samples.resize(frames)
	for i in frames:
		_frequency += pitch_step
		_level += gain_step
		_phase += _frequency * TAU / RATE
		if _phase >= TAU:
			_phase -= TAU
		var fundamental := sin(_phase)
		var firing := sin(2.0 * _phase)
		var high := sin(3.0 * _phase) + 0.58 * sin(4.0 * _phase)
		var sound := 0.28 * fundamental + 0.48 * firing + 0.17 * load * high
		_tone += brightness * (sound * _level - _tone)
		if hiss > 0.0:
			_spray += 0.5 * (_noise.randf_range(-hiss, hiss) - _spray)
		else:
			_spray = 0.0
		var mono := _tone + _spray
		_samples[i] = Vector2(mono, mono)
	_playback.push_buffer(_samples)


func stop_engine() -> void:
	stop()
	_playback = null
	stream = null
