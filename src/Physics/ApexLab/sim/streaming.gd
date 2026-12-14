extends RefCounted

# Only raw pages live in the LRU. Race state and simulation clocks never depend on cache hits.
const PAGE_BYTES := 256 * 1024
const MAX_MODULE_BYTES := 512 * 1024 * 1024
const MODULE_DIR := "user://modules"
var _pages := {}
var _budget: int
var resident_bytes := 0


func _init(budget_bytes: int = 0) -> void:
	var default_mb := 2 if OS.has_feature("mobile") else 8
	_budget = maxi(PAGE_BYTES, budget_bytes if budget_bytes > 0 else default_mb * 1024 * 1024)


func clear() -> void:
	_pages.clear()
	resident_bytes = 0


func _page(file: FileAccess, path: String, index: int) -> PackedByteArray:
	var key := "%s#%d" % [path, index]
	if _pages.has(key):
		var cached: PackedByteArray = _pages[key]
		_pages.erase(key)
		_pages[key] = cached
		return cached
	var offset := index * PAGE_BYTES
	var count := mini(PAGE_BYTES, file.get_length() - offset)
	while resident_bytes + count > _budget:
		var oldest = _pages.keys()[0]
		resident_bytes -= _pages[oldest].size()
		_pages.erase(oldest)
	file.seek(offset)
	var data := file.get_buffer(count)
	if data.size() != count:
		return PackedByteArray()
	_pages[key] = data
	resident_bytes += count
	return data


# At most one page per request, even for assets with 64-bit offsets on disk.
func read_range(path: String, offset: int, length: int) -> PackedByteArray:
	if offset < 0 or length <= 0 or length > PAGE_BYTES:
		return PackedByteArray()
	var file := FileAccess.open(path, FileAccess.READ)
	if file == null or offset > file.get_length() - length:
		return PackedByteArray()
	var output := PackedByteArray()
	while output.size() < length:
		@warning_ignore("integer_division")
		var page := _page(file, path, offset / PAGE_BYTES)
		var start := offset % PAGE_BYTES
		var count := mini(page.size() - start, length - output.size())
		if count <= 0:
			return PackedByteArray()
		output.append_array(page.slice(start, start + count))
		offset += count
	return output


func read_json(path: String) -> Dictionary:
	var file := FileAccess.open(path, FileAccess.READ)
	if file == null or file.get_length() > PAGE_BYTES:
		return {}
	var bytes := read_range(path, 0, file.get_length())
	if bytes.is_empty():
		return {}
	var parsed = JSON.parse_string(bytes.get_string_from_utf8())
	return parsed if parsed is Dictionary else {}


static func _valid_descriptor(size_bytes: int, sha256: String) -> bool:
	return size_bytes > 0 and size_bytes <= MAX_MODULE_BYTES and sha256.length() == 64 and sha256.is_valid_hex_number(false) and not sha256.begins_with("-") and not sha256.begins_with("+")


static func module_path(sha256: String) -> String:
	if not _valid_descriptor(1, sha256):
		return ""
	return MODULE_DIR.path_join(sha256.to_lower() + ".bin")


static func _verified(path: String, size_bytes: int, sha256: String) -> bool:
	if not FileAccess.file_exists(path):
		return false
	var file := FileAccess.open(path, FileAccess.READ)
	if file == null or file.get_length() != size_bytes:
		return false
	file.close()
	return FileAccess.get_sha256(path) == sha256.to_lower()


# The staged file and immutable destination share a directory for atomic publication.
static func publish_module(staging_path: String, size_bytes: int, sha256: String) -> Error:
	if not _valid_descriptor(size_bytes, sha256) or staging_path.get_base_dir() != MODULE_DIR or not staging_path.ends_with(".part"):
		return ERR_INVALID_PARAMETER
	if not _verified(staging_path, size_bytes, sha256):
		return ERR_FILE_CORRUPT
	var target := module_path(sha256)
	if _verified(target, size_bytes, sha256):
		return DirAccess.remove_absolute(staging_path)
	return DirAccess.rename_absolute(staging_path, target)


# The caller supplies the expected SHA-256 from a trusted catalog, not from the response.
# One module per request. Godot writes directly to disk with bounded network chunks.
func download_module(parent: Node, url: String, size_bytes: int, sha256: String, trusted_ca: X509Certificate = null) -> Error:
	if not _valid_descriptor(size_bytes, sha256) or not url.begins_with("https://") or parent == null or not parent.is_inside_tree():
		return ERR_INVALID_PARAMETER
	if _verified(module_path(sha256), size_bytes, sha256):
		return OK
	var err := DirAccess.make_dir_recursive_absolute(MODULE_DIR)
	if err != OK:
		return err
	var request := HTTPRequest.new()
	parent.add_child(request)
	var stage := MODULE_DIR.path_join("%s-%d-%d.part" % [sha256, OS.get_process_id(), request.get_instance_id()])
	if trusted_ca != null:
		request.set_tls_options(TLSOptions.client(trusted_ca))
	request.download_file = stage
	request.download_chunk_size = 64 * 1024
	request.body_size_limit = size_bytes
	request.accept_gzip = false
	request.use_threads = true
	request.max_redirects = 0
	request.timeout = 300.0
	err = request.request(url)
	if err == OK:
		var response: Array = await request.request_completed
		if response[0] == HTTPRequest.RESULT_SUCCESS and response[1] == 200:
			err = publish_module(stage, size_bytes, sha256)
		else:
			err = ERR_CANT_CONNECT
	request.queue_free()
	if FileAccess.file_exists(stage):
		DirAccess.remove_absolute(stage)
	return err


# A UI can request an intent, show the module ID, and pass this one-use token only on confirmation.
var _removal_digest := ""
var _removal_token := ""
var _removal_deadline := 0


func request_removal(sha256: String) -> String:
	var path := module_path(sha256)
	if path.is_empty() or not FileAccess.file_exists(path):
		return ""
	_removal_digest = sha256
	_removal_token = Crypto.new().generate_random_bytes(16).hex_encode()
	_removal_deadline = Time.get_ticks_msec() + 30000
	return _removal_token


func uninstall(sha256: String, confirmation: String) -> Error:
	if confirmation.is_empty() or confirmation != _removal_token or sha256 != _removal_digest or Time.get_ticks_msec() >= _removal_deadline:
		return ERR_UNAUTHORIZED
	_removal_token = ""
	clear()
	return DirAccess.remove_absolute(module_path(sha256))
