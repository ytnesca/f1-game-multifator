extends RefCounted

const GROUPS := {
	"Corrida": preload("res://tests/test_race.gd"),
	"Veículos": preload("res://tests/test_vehicle.gd"),
	"Temporadas": preload("res://tests/test_profiles.gd"),
	"Contatos": preload("res://tests/test_contacts.gd"),
	"Controles": preload("res://tests/test_touch.gd"),
	"Regras": preload("res://tests/test_rules.gd"),
}


static func run() -> Dictionary:
	var report := {}
	for group in GROUPS:
		var cases: Dictionary = GROUPS[group].run()
		if cases.is_empty():
			report[group] = {"pass": false, "detail": "Nenhum teste concluído."}
		for title in cases:
			var result = cases[title]
			if report.has(title):
				report[group + " • " + title] = {"pass": false, "detail": "Nome de teste repetido."}
			elif result is Dictionary and result.get("pass") is bool and result.get("detail") is String:
				report[title] = result
			else:
				report[title] = {"pass": false, "detail": "O teste retornou um resultado inválido."}
	return report
