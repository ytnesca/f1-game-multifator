extends RefCounted

const CONTRACT_FILE := "res://schemas/economy_isolation_contract.json"
static var _rules: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(CONTRACT_FILE))

var salary := 0
var upgrades := 0.0
var history := {}
var standings := {}
var _practice_laps := 0
var _golf := false
var _personal_bests := {}
var _save_path: String


func _init(slot: String = "player") -> void:
	_save_path = "user://career-%s.json" % (slot if slot.is_valid_identifier() else "player")


static func debut_year(day: int, month: int, year: int, seed_value: int = 0) -> int:
	var rules: Dictionary = _rules.career
	var earliest := maxi(int(rules.first_season), year + int(rules.minimum_age))
	if month < 1 or month > 12 or year < 1 or earliest > int(rules.last_season):
		return -1
	var leap := year % 4 == 0 and (year % 100 != 0 or year % 400 == 0)
	var month_lengths := [31, 29 if leap else 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31]
	if day < 1 or day > month_lengths[month - 1]:
		return -1
	var draw := RandomNumberGenerator.new()
	draw.seed = hash([day, month, year, seed_value])
	var latest := mini(year + int(rules.maximum_age), int(rules.last_season))
	if earliest>latest: return -1
	return draw.randi_range(earliest, latest)


static func w11_available(team: String, year: int, merit: bool) -> bool:
	var rule: Dictionary = _rules.vehicles.w11
	return (merit or not rule.requires_merit) and team == rule.exclusive_team and year > int(rule.after_year) and year<=int(_rules.career.last_season)


static func online_allowed(model: String) -> bool:
	var rule: Dictionary = _rules.vehicles.get(model, {})
	return rule.get("acquisition", "") != "PremiumCurrency" and rule.get("online", false) == true


static func leaderboard_key(track: String, model: String, year: int) -> String:
	if track.is_empty() or not _rules.vehicles.has(model) or year < 1950 or year > 2026:
		return ""
	var rule: Dictionary = _rules.vehicles[model]
	return JSON.stringify([track, rule.group, year, rule.acquisition])


func award_salary(amount: int) -> void:
	if amount > 0 and amount <= 2147483647 - salary:
		salary += amount


func owns_golf() -> bool:
	return _golf


func buy_golf() -> bool:
	var cost := int(_rules.vehicles.golf.price)
	if _golf or salary < cost or cost <= 0:
		return false
	salary -= cost
	_golf = true
	return true


func practice(laps: int = 1) -> float:
	var limit := int(_rules.career.practice_laps_for_full_upgrade)
	_practice_laps += clampi(laps, 0, limit - _practice_laps)
	upgrades = float(_practice_laps) / limit
	return upgrades


func record_lap(track: String, model: String, year: int, seconds: float) -> bool:
	var key := leaderboard_key(track, model, year)
	if key.is_empty() or seconds <= 0 or not is_finite(seconds) or seconds >= _personal_bests.get(key, INF):
		return false
	_personal_bests[key] = seconds
	return true


func best_time(track: String, model: String, year: int) -> float:
	return float(_personal_bests.get(leaderboard_key(track, model, year), 0.0))


# Only the new champion may claim number 1. The seeded draw determines if they choose it.
func finish_season(year: int, results: Array, champion: String, seed_value: int = 0) -> Dictionary:
	var key := str(year)
	if history.has(key):
		return history[key].duplicate(true)
	if year < 1950 or year > 2026 or champion.strip_edges().is_empty():
		return {}
	var draw := RandomNumberGenerator.new()
	draw.seed = hash([year, champion, seed_value])
	var entry := {
		"results": results.duplicate(true),
		"champion": champion,
		"number_one": champion if draw.randi_range(0, 1) == 1 else "",
	}
	history[key] = entry
	standings.clear()
	_practice_laps = 0
	upgrades = 0.0
	return entry.duplicate(true)


func save_game() -> Error:
	var temp := _save_path + ".part"
	var file := FileAccess.open(temp, FileAccess.WRITE)
	if file == null:
		return FileAccess.get_open_error()
	var state := {
		"version": 1, "salary": salary, "owns_golf": _golf, "practice_laps": _practice_laps,
		"history": history, "standings": standings, "personal_bests": _personal_bests,
	}
	file.store_string(JSON.stringify(state))
	file.flush()
	var result := file.get_error()
	file.close()
	if result != OK:
		return result
	return DirAccess.rename_absolute(temp, _save_path)


func load_game() -> bool:
	if not FileAccess.file_exists(_save_path):
		return false
	var parser := JSON.new()
	if parser.parse(FileAccess.get_file_as_string(_save_path)) != OK or not parser.data is Dictionary:
		return false
	var saved: Dictionary = parser.data
	if saved.get("version") != 1 or not saved.get("owns_golf") is bool:
		return false
	for key in ["salary", "practice_laps"]:
		if not saved.get(key) is float or saved[key] < 0 or saved[key] > 2147483647 or saved[key] != floor(saved[key]):
			return false
	for key in ["history", "standings", "personal_bests"]:
		if not saved.get(key) is Dictionary:
			return false
	for entry in saved.history.values():
		if not entry is Dictionary or not entry.get("results") is Array or not entry.get("champion") is String or not entry.get("number_one") is String:
			return false
	for lap in saved.personal_bests.values():
		if not lap is float or lap <= 0 or not is_finite(lap):
			return false
	salary = int(saved.salary)
	_golf = saved.owns_golf
	_practice_laps = 0
	practice(int(saved.practice_laps))
	history = saved.history
	standings = saved.standings
	_personal_bests = saved.personal_bests
	return true
