extends Node3D

const World = preload("res://view/world.gd")
const Menu = preload("res://ui/menu.gd")
const Touch = preload("res://ui/touch_controls.gd")
const Inputs = preload("res://ui/inputs.gd")
const Hud = preload("res://ui/hud.gd")
const Motor = preload("res://ui/motor.gd")
const Race = preload("res://sim/race.gd")
const Career = preload("res://sim/career.gd")
const Profiles = preload("res://sim/profiles.gd")
const Suite = preload("res://tests/suite.gd")
const CONFIG = "user://preferences.cfg"
const MODES := ["race","trial","practice","career"]

var world := World.new()
var layer := CanvasLayer.new()
var menu := Menu.new()
var hud := Hud.new()
var touch := Touch.new()
var inputs := Inputs.new()
var audio := Motor.new()
var career := Career.new()
var birth := [29, 1, 2008]
var race
var driving := false
var touch_enabled := OS.has_feature("mobile")
var analog := false
var sound := true
var testing := false
var aids := {"brake":2,"auto_brake":false,"tc":2,"abs":true,"steering":false,"recovery":true,
	"stability":true,"gearbox":0,"line":2,"pit":true,"start":true,"ers":true,"drs":true,"xz":true}
var cfg := {"track":"monza","model":"formula","mode":"race","year":2025,"rain":0.0,"team":1,
	"rd":0.0,"setup":Profiles.preset("balanced")}

func _ready():
	var args:=OS.get_cmdline_user_args()
	testing = "--qa" in args or "--smoke" in args or "--photos" in args
	add_child(world)
	add_child(audio)
	add_child(layer)
	hud.hide()
	touch.hide()
	layer.add_child(hud)
	layer.add_child(touch)
	menu.app=self
	layer.add_child(menu)
	if "--qa" in args:
		_run_qa.call_deferred()
		return
	if not testing:
		career.load_game()
		_load_settings()
	world.studio(cfg.model)
	show_page("home")
	if "--smoke" in args or "--photos" in args:
		_smoke.call_deferred("--photos" in args)

func _run_qa():
	var report := Suite.run()
	var errors:=0
	for title in report:
		var result:Dictionary=report[title]
		print("PASS" if result.pass else "FAIL"," | ",title," | ",result.detail)
		if not result.pass: errors+=1
	var ok := report.size()>=38 and errors==0
	print("APEX_QA ",report.size()-errors,"/",report.size())
	get_tree().quit(0 if ok else 1)

func _photo(label:String):
	await RenderingServer.frame_post_draw
	var image := get_viewport().get_texture().get_image()
	var path:=OS.get_environment("APEX_CAPTURE_DIR")
	if path.is_empty(): path="user://"
	image.save_png(path.path_join(label+".png"))

func _tap(point:Vector2, index:int, pressed:bool):
	var contact := InputEventScreenTouch.new()
	contact.position=point
	contact.index=index
	contact.pressed=pressed
	get_viewport().push_input(contact,true)

func _smoke(photos:bool):
	await get_tree().process_frame
	if photos: await _photo("menu")
	var checks:=true
	if photos:
		var point:=Vector2(menu.center_x+795,menu.center_y+45)
		_tap(point,0,true)
		_tap(point,0,false)
		checks=menu.page=="options"
	else:
		action("options")
	action("aids")
	action("none")
	checks = checks and not aids.abs and aids.gearbox==1
	action("all")
	checks = checks and aids.abs and aids.steering and aids.gearbox==0
	if photos: await _photo("assistencias")
	action("home")
	action("play")
	driving=false
	for i in 240: race.tick({"throttle":0.85})
	world.sync(race,0.016)
	hud.queue_redraw()
	checks = checks and race.cars.size()==20 and race.cars[0].speed_kmh>20
	if photos: await _photo("corrida")
	pause_race()
	action("options")
	action("aids")
	action("aid:abs")
	checks = checks and not race.assists.abs
	action("resume")
	action("home")
	action("career")
	action("debut")
	checks=checks and cfg.year==2026
	if photos: await _photo("carreira")
	cfg.model="golf"
	cfg.track="monaco"
	cfg.rain=0.76
	cfg.mode="trial"
	touch_enabled=true
	analog=true
	start_race()
	driving=false
	var zones:=touch.regions()
	_tap(zones.throttle.get_center(),0,true)
	_tap(zones.left.get_center(),1,true)
	_tap(zones.higher.get_center(),2,true)
	var first:=touch.sample()
	checks=checks and is_equal_approx(first.throttle,0.5) and first.steer==-1 and first.shift==1
	_tap(zones.left.get_center(),1,false)
	_tap(zones.higher.get_center(),2,false)
	for i in 120: race.tick(touch.sample())
	world.sync(race,0.016)
	hud.queue_redraw()
	checks = checks and race.cars.size()==1 and race.cars[0].front_drive_n>0 and race.water>0.0
	if photos: await _photo("mobile")
	print("APEX_SMOKE ", "OK" if checks else "FAILED")
	get_tree().quit(0 if checks else 1)

func _load_settings():
	var saved := ConfigFile.new()
	if saved.load(CONFIG)!=OK: return
	for row in Menu.AID_ROWS:
		var key:String=row[0]
		var value=saved.get_value("aids",key,aids[key])
		if row.size()==3 and value is int: aids[key]=clampi(value,0,row[2].size()-1)
		elif row.size()==2 and value is bool: aids[key]=value
	touch_enabled=saved.get_value("controls","touch",touch_enabled)
	analog=OS.has_feature("mobile") and saved.get_value("controls","analog",analog)
	sound=saved.get_value("controls","sound",sound)
	world.cockpit=saved.get_value("controls","camera",false)

func _save_settings():
	if testing: return
	var saved:=ConfigFile.new()
	for k in aids: saved.set_value("aids",k,aids[k])
	saved.set_value("controls","touch",touch_enabled)
	saved.set_value("controls","analog",analog)
	saved.set_value("controls","sound",sound)
	saved.set_value("controls","camera",world.cockpit)
	if saved.save(CONFIG)!=OK: menu.note="Falha ao salvar as preferências."

func show_page(page:String,message: String=""):
	menu.show_page(page,message)

func action(id: String):
	var field:String=id.get_slice(":",1)
	var page:String=menu.page
	match id.get_slice(":",0):
		"home": leave_track()
		"career","options","setup","seasons","aids","mobile","keys": show_page(id)
		"play","restart": start_race()
		"pause": pause_race()
		"resume": resume_race()
		"back": menu.back()
		"recover":
			if race.recover(): resume_race()
			else: show_page("paused","Espere o pelotão passar para reposicionar o carro.")
		"track":
			cfg.track="monaco" if cfg.track=="monza" else "monza"
			show_page("home")
		"car":
			cfg.model="golf" if cfg.model=="formula" else "formula"
			if cfg.model=="golf" and cfg.mode=="career": cfg.mode="trial"
			world.studio(cfg.model)
			show_page("home")
		"mode":
			cfg.mode=MODES[(MODES.find(cfg.mode)+1)%MODES.size()]
			if cfg.mode=="career" and cfg.model!="formula":
				cfg.model="formula"
				world.studio(cfg.model)
			show_page("home")
		"rain":
			cfg.rain=0.35 if cfg.rain==0 else (0.85 if cfg.rain<0.6 else 0.0)
			show_page("home")
		"year":
			cfg.year=int(field)
			if cfg.year!=2026: cfg.team=mini(10,cfg.team)
			show_page("home")
		"plus","minus":
			var change:=0.05 if id.begins_with("plus") else -0.05
			cfg.setup[field]=clampf(cfg.setup.get(field,0.5)+change,0.0,1.0)
		"team": cfg.team=cfg.team%(11 if cfg.year==2026 else 10)+1
		"preset":
			cfg.setup=Profiles.preset(["balanced","downforce","speed","wet"][int(field)])
		"birth_up","birth_down":
			var i:=int(field)
			birth[i]=wrapi(birth[i]+(1 if id.begins_with("birth_up") else -1),[1,1,1900][i],[32,13,2027][i])
			menu.note=""
		"debut":
			var year:=Career.debut_year(birth[0],birth[1],birth[2])
			if year<0:
				show_page("career","Confira a data. A estreia exige idade de 18 a 23 anos entre 1950 e 2026.")
			else:
				cfg.year=year
				if year!=2026: cfg.team=mini(10,cfg.team)
				show_page("career","Estreia em %d. Escolha Treino livre ou GP de carreira."%year)
		"practice","championship":
			cfg.model="formula"
			cfg.mode="practice" if id=="practice" else "career"
			start_race()
		"buy":
			if career.owns_golf():
				cfg.model="golf"
				cfg.mode="trial"
				leave_track()
			elif career.buy_golf():
				show_page(page,"Golf adquirido." if career.save_game()==OK else "Falha ao salvar a coleção.")
			else: show_page(page,"Saldo insuficiente. Complete dois GPs de carreira.")
		"touch": touch_enabled=not touch_enabled
		"analog":
			if not OS.has_feature("mobile") and not testing: return
			analog=not analog
			if analog: touch_enabled=true
		"camera": world.cockpit=not world.cockpit
		"sound": sound=not sound
		"aid":
			for row in Menu.AID_ROWS:
				if row[0]==field:
					aids[field]=(aids[field]+1)%row[2].size() if row.size()==3 else not aids[field]
		"all","none":
			var enabled:=id=="all"
			for row in Menu.AID_ROWS:
				if row[0]=="gearbox": aids.gearbox=0 if enabled else 1
				elif row.size()==3: aids[row[0]]=row[2].size()-1 if enabled else 0
				else: aids[row[0]]=enabled
	if page in ["aids","options","mobile"]: _save_settings()
	menu.queue_redraw()

func start_race():
	if cfg.mode=="career" and career.history.has(str(cfg.year)):
		leave_track()
		show_page("career","Temporada já encerrada. Escolha outro ano no painel.")
		return
	cfg.rd=career.upgrades if cfg.mode in ["practice","career"] else 0.0
	var session:=cfg.duplicate(true)
	if session.mode=="career": session.mode="race"
	race=Race.new(session,aids)
	world.launch(race)
	hud.race=race
	resume_race()

func resume_race():
	inputs.reset()
	touch.reset()
	touch.analog=analog
	hud.mobile=touch_enabled
	touch.visible=touch_enabled
	hud.show()
	if sound and not testing: audio.start_engine()
	driving=true
	show_page("driving")

func _halt():
	driving=false
	inputs.reset()
	touch.reset()
	audio.stop_engine()
	touch.hide()
	hud.hide()

func pause_race():
	if not race or race.finished: return
	_halt()
	show_page("paused")

func leave_track():
	_halt()
	hud.race=null
	race=null
	Profiles.assets.clear()
	world.studio(cfg.model)
	show_page("home")

func board_model() -> String:
	if cfg.model=="golf" and not career.owns_golf(): return "golf_demo"
	return cfg.model

func finish():
	_halt()
	var result:=""
	if race.invalid: result="Reposicionamento usado. Volta fora do placar."
	elif cfg.mode=="trial":
		if board_model()=="golf_demo": result="Golf de teste. Compre com salário para registrar sua volta."
		elif career.record_lap(cfg.track,board_model(),cfg.year,race.elapsed): result="Novo recorde pessoal!"
		else: result="Melhor volta: "+format_time(career.best_time(cfg.track,board_model(),cfg.year))
	elif cfg.mode=="practice":
		result="Treino concluído. P&D em %d%%."%roundi(career.practice()*100)
	elif cfg.mode=="career":
		var winner:String="Você" if race.race_winner==0 else "Piloto %02d"%(race.race_winner+1)
		career.finish_season(cfg.year,[race.position()],winner)
		career.award_salary(15000)
		result="Campeão: %s     •     Salário: 15.000 CR"%winner
	if not testing and career.save_game()!=OK: result="Não foi possível salvar a sessão."
	show_page("finish",result)

func _input(event:InputEvent):
	if not driving: return
	if event is InputEventKey and event.pressed and not event.echo:
		if event.keycode==KEY_R: race.recover()
		if event.keycode==KEY_C:
			world.cockpit=not world.cockpit
			_save_settings()
	inputs.key(event)

func _notification(what):
	if what==NOTIFICATION_WM_GO_BACK_REQUEST and menu.is_inside_tree(): menu.back()
	if what==NOTIFICATION_APPLICATION_FOCUS_OUT and driving and not testing: pause_race()

func _physics_process(_dt:float):
	if not driving or testing: return
	race.tick(inputs.sample(Race.DT,touch.sample() if touch_enabled else {}))
	if race.finished: finish()

func _process(dt:float):
	if driving:
		world.sync(race,dt)
		hud.queue_redraw()
		if sound and not testing: audio.update_engine(race,dt)
	elif not race: world.showroom(dt)

func format_time(seconds:float) -> String:
	var ms:=roundi(seconds*1000)
	return "%d:%02d.%03d"%[ms/60000,(ms/1000)%60,ms%1000]
