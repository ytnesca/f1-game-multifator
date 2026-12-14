extends RefCounted

const Career = preload("res://sim/career.gd")
const Streaming = preload("res://sim/streaming.gd")


static func _check(passed: bool, detail: String) -> Dictionary:
	return {"pass": passed, "detail": detail}


static func run() -> Dictionary:
	var results := {}
	var birth := Career.debut_year(29, 1, 2008)
	var valid := birth == 2026 and Career.debut_year(29, 2, 1999) == -1 and Career.debut_year(1, 1, 2009) == -1 and Career.debut_year(1,1,1926)==-1
	for i in range(500):
		var born := 1927 + (i % 82)
		var year := Career.debut_year(12, 11, born, i)
		valid = valid and year>=1950 and year<=2026 and year-born in range(18,24) and year == Career.debut_year(12, 11, born, i)
	results["8.1 Estreia"] = _check(valid, "29/01/2008 → %d, 500 sorteios reproduzíveis em 1950–2026" % birth)

	var slot := "trial_%d_%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	var career := Career.new(slot)
	var contract: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(Career.CONTRACT_FILE))
	var isolated: bool = contract.conversion_routes == [] and contract.direct_real_money_endpoints == [] and contract.currencies.PremiumCurrency.credits == []
	var salary_ok := not career.buy_golf()
	career.award_salary(30001)
	career.award_salary(-10000)
	salary_ok = salary_ok and career.buy_golf() and not career.buy_golf() and career.owns_golf() and career.salary == 1
	isolated = isolated and salary_ok and not career.has_method("convert") and not career.has_method("purchase_for_cash")
	results["8.2 Economias"] = _check(isolated, "Salário → Golf, saldo %d; rotas entre moedas e vendas diretas = 0" % career.salary)

	var online := Career.online_allowed("golf") and Career.online_allowed("formula") and not Career.online_allowed("golf_premium") and not Career.online_allowed("premium") and not Career.online_allowed("unknown")
	var trial := career.record_lap("monza", "golf", 2025, 152.0) and career.record_lap("monza", "golf_premium", 2025, 149.0)
	trial = trial and not career.record_lap("monza", "golf", 2025, 155.0) and not career.record_lap("monza", "golf", 2025, NAN)
	trial = trial and career.best_time("monza", "golf", 2025) == 152.0 and career.best_time("monza", "golf_premium", 2025) == 149.0
	results["8.3 Competição"] = _check(online and trial, "Golf salário 152 s e Golf premium 149 s em placares distintos. Premium bloqueado no online.")
	var history_ok := not Career.w11_available("Mercedes", 2020, true) and Career.w11_available("Mercedes", 2021, true) and not Career.w11_available("Ferrari", 2021, true) and not Career.w11_available("Mercedes", 2021, false)
	results["8.4 W11"] = _check(history_ok, "Exclusivo para Mercedes após 2020")

	career.standings = {"rival": 88}
	var trained := career.practice(10) == 0.5 and career.practice(100) == 1.0
	var original := [2, 4, 1]
	var summary := career.finish_season(2025, original, "Piloto", 52)
	original.clear()
	var archived: bool = summary.results == [2, 4, 1] and summary.champion == "Piloto" and summary.number_one in ["", "Piloto"]
	archived = archived and career.standings.is_empty() and career.upgrades == 0.0 and career.finish_season(2025, [], "Outro", 1) == summary
	var saved := career.save_game() == OK and career.save_game() == OK
	var expected_history: Dictionary = JSON.parse_string(JSON.stringify(career.history))
	var loaded := Career.new(slot)
	saved = saved and loaded.load_game() and loaded.history == expected_history and loaded.salary == 1 and loaded.owns_golf() and loaded.best_time("monza", "golf", 2025) == 152.0
	results["8.5 Fim da temporada"] = _check(trained and archived and saved, "P&D por treino e limpeza. Preservados resultados, campeão, opção pelo nº 1, coleção e recordes.")
	results["8.6 Módulos"] = _test_module(slot)
	var restored := Career.new(slot)
	results["8.7 Remoção isolada"] = _check(restored.load_game() and restored.history == expected_history, "Save preservado após retirada de módulo")
	DirAccess.remove_absolute("user://career-%s.json" % slot)
	results["8.8 Páginas"] = _test_library(slot)
	return results


static func _test_module(slot: String) -> Dictionary:
	var cache := Streaming.new()
	var staging := Streaming.MODULE_DIR.path_join(slot + ".part")
	if DirAccess.make_dir_recursive_absolute(Streaming.MODULE_DIR) != OK:
		return _check(false, "Sem acesso à pasta de módulos")
	var bytes := slot.to_utf8_buffer()
	var digest := slot.sha256_text()
	var stream := FileAccess.open(staging, FileAccess.WRITE)
	if stream == null:
		return _check(false, "Falha ao criar fragmento")
	stream.store_buffer(bytes)
	stream.close()
	var ok := Streaming.publish_module(staging, bytes.size() + 1, digest) == ERR_FILE_CORRUPT
	ok = ok and Streaming.publish_module(staging, bytes.size(), "f".repeat(64)) == ERR_FILE_CORRUPT
	ok = ok and Streaming.publish_module(staging, bytes.size(), digest) == OK
	ok = ok and cache.read_range(Streaming.module_path(digest), 0, bytes.size()) == bytes
	var token := cache.request_removal(digest)
	ok = ok and cache.uninstall(digest, "incorrect") == ERR_UNAUTHORIZED and cache.uninstall("f".repeat(64), token) == ERR_UNAUTHORIZED
	ok = ok and cache.uninstall(digest, token) == OK and cache.uninstall(digest, token) == ERR_UNAUTHORIZED
	ok = ok and cache.resident_bytes == 0 and not FileAccess.file_exists(Streaming.module_path(digest)) and Streaming.module_path("../save").is_empty()
	if FileAccess.file_exists(staging):
		DirAccess.remove_absolute(staging)
	return _check(ok, "Tamanho e SHA-256 inválidos recusados. Publicação válida e exclusão com intenção única.")


static func _test_library(slot: String) -> Dictionary:
	var path := "user://sparse-%s.bin" % slot
	var stream := FileAccess.open(path, FileAccess.WRITE)
	if stream == null:
		return _check(false, "Sem acesso ao arquivo esparso")
	var unit := 1024 * 1024 * 1024 if OS.get_name()=="Linux" else 1024 * 1024
	var budget := 2 * Streaming.PAGE_BYTES
	var cache := Streaming.new(budget)
	for n in [10, 20, 30]:
		stream.seek(n * unit - 2)
		stream.store_8(n)
		stream.store_8(n + 1)
	stream.close()
	var ok := true
	for n in [30, 10, 20, 30, 10]:
		var actual := cache.read_range(path, n * unit - 2, 2)
		ok = ok and actual == PackedByteArray([n, n + 1]) and cache.resident_bytes <= budget
	ok = ok and cache.read_range(path, 10 * unit - 1, 2) == PackedByteArray([11, 0])
	ok = ok and cache.read_range(path, 30 * unit, 2).is_empty() and cache.read_range(path, 0, Streaming.PAGE_BYTES + 1).is_empty()
	var before := cache.resident_bytes
	cache.clear()
	DirAccess.remove_absolute(path)
	return _check(ok and before == budget and cache.resident_bytes == 0, "Arquivo de 30 %s, cache LRU %d bytes, descarregado para 0" % ["GiB" if unit>1048576 else "MiB", before])
