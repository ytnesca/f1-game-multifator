extends Control

const Display = preload("res://assets/Display.ttf")
const Body = preload("res://assets/Body.ttf")
const Profiles = preload("res://sim/profiles.gd")
const Neon := Color("#d3ff40")
const Chalk := Color("#f6fbfb")
const Muted := Color("#a4b7bf")
const Ink := Color("#07161e")
const Tile := Color("#122631")
const Line := Color("#36505a")
const AID_ROWS := [
	["brake","Assistência de frenagem",["Desligada","Baixa","Média","Alta"]],
	["auto_brake","Frenagem automática"],["tc","Controle de tração",["Desligado","Médio","Completo"]],
	["abs","ABS"],["steering","Assistência de direção"],["recovery","Recuperação de rodada"],
	["stability","Controle de estabilidade"],["gearbox","Câmbio",["Automático","Manual","Com sugestão"]],
	["line","Traçado ideal 3D",["Desligado","Curvas","Completo"]],["pit","Limitador de boxes"],
	["start","Largada assistida"],["ers","ERS automático"],["drs","DRS automático"],["xz","Modo X/Z automático"]
]
const SLIDERS := [["wing","Carga das asas"],["ride_height","Altura do solo"],["gearing","Relações de marcha"],
	["balance","Equilíbrio dianteiro"],["brakes","Força dos freios"],["suspension","Rigidez da suspensão"]]
const MODES := {"race":"Corrida rápida","trial":"Contra o relógio","practice":"Treino livre","career":"GP de carreira"}
const NAV := [["home","PILOTAR"],["setup","ACERTO"],["career","CARREIRA"],["options","OPÇÕES"]]
var app
var hits: Array = []
var hover := ""
var focused := -1
var page := "home"
var note := ""
var center_x := 0.0
var center_y := 0.0
var shade: GradientTexture2D
var circuit_points:=PackedVector2Array()

func _ready():
	set_anchors_and_offsets_preset(PRESET_FULL_RECT)
	focus_mode = Control.FOCUS_NONE
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	var g := Gradient.new()
	g.offsets = PackedFloat32Array([0.0,0.28,0.60,1.0])
	g.colors = PackedColorArray([Color("06121bfe"),Color("061620ea"),Color("0a19211f"),Color("00182200")])
	shade=GradientTexture2D.new()
	shade.gradient=g
	shade.width=256

func show_page(next:String, message: String=""):
	page=next
	note=message
	focused=-1
	hover=""
	hits.clear()
	queue_redraw()

func back():
	if page=="driving": app.pause_race()
	elif page=="paused": app.resume_race()
	elif page=="aids": show_page("options")
	elif page in ["options","mobile","keys","setup","seasons","career"]:
		if page in ["mobile","keys"]: show_page("options")
		else: show_page("paused" if app.race else "home")
	elif page=="finish": app.leave_track()

func _input(event: InputEvent):
	if not is_visible_in_tree(): return
	if event is InputEventMouseMotion or event is InputEventMouseButton or event is InputEventScreenTouch:
		if event.device==InputEvent.DEVICE_ID_EMULATION: return
		if event is InputEventScreenTouch and (not event.pressed or event.canceled): return
		var local := Vector2(event.position) - Vector2(center_x,center_y)
		var selected := ""
		for hit in hits:
			if hit.box.has_point(local):
				selected=hit.id
				break
		if event is InputEventScreenTouch or (event is InputEventMouseButton and event.button_index==MOUSE_BUTTON_LEFT and event.pressed):
			if not selected.is_empty():
				get_viewport().set_input_as_handled()
				app.action(selected)
			return
		if hover!=selected:
			hover=selected
			focused=-1
			queue_redraw()
		return
	if not (event is InputEventKey or event is InputEventJoypadButton) or not event.pressed: return
	if event is InputEventKey and event.echo: return
	var k = event.keycode if event is InputEventKey else KEY_NONE
	var b = event.button_index if event is InputEventJoypadButton else -1
	if k==KEY_ESCAPE or b==JOY_BUTTON_START or (b==JOY_BUTTON_B and page!="driving"):
		back()
		get_viewport().set_input_as_handled()
		return
	if page=="driving" or hits.is_empty(): return
	var d := 0
	if k in [KEY_TAB,KEY_RIGHT,KEY_DOWN] or b in [JOY_BUTTON_DPAD_DOWN,JOY_BUTTON_DPAD_RIGHT]: d=1
	if k in [KEY_LEFT,KEY_UP] or b in [JOY_BUTTON_DPAD_UP,JOY_BUTTON_DPAD_LEFT]: d=-1
	if d:
		focused = posmod(focused+d,hits.size())
		hover = hits[focused].id
		queue_redraw()
	if k in [KEY_ENTER,KEY_KP_ENTER] or b==JOY_BUTTON_A:
		if focused>=0 and focused<hits.size(): app.action(hits[focused].id)
		elif page=="home": app.action("play")
		elif page=="paused": app.resume_race()

func rect(r:Rect2,c:Color):
	draw_rect(r,c)

func text(t:String,x:float,y:float,s:int,c:=Chalk,big:=false):
	draw_string(Display if big else Body,Vector2(x,y),t,HORIZONTAL_ALIGNMENT_LEFT,-1,s,c)

func right(t:String,x:float,y:float,s:int,c:=Chalk,big:=false):
	text(t,x-(Display if big else Body).get_string_size(t,HORIZONTAL_ALIGNMENT_LEFT,-1,s).x,y,s,c,big)

func box(id:String,area:Rect2,label:String,primary:=false,pixels:=19):
	var hot := hover==id
	add_hit(id,area)
	var color := (Chalk if hot else Neon) if primary else (Line if hot else Tile)
	rect(area,color)
	var dim:Vector2=Body.get_string_size(label,HORIZONTAL_ALIGNMENT_LEFT,-1,pixels)
	text(label,area.get_center().x-dim.x/2,area.get_center().y+pixels*0.33,pixels,Ink if primary else Chalk)

func add_hit(id:String,area:Rect2):
	hits.append({"id":id,"box":area})

func _draw():
	if not app: return
	hits.clear()
	center_x = (size.x-1280)/2
	center_y = (size.y-720)/2
	if page=="driving":
		center_x=size.x-1280
		center_y=0
	draw_set_transform(Vector2(center_x,center_y))
	var total := Rect2(-center_x,-center_y,size.x,size.y)
	if page=="driving":
		box("pause",Rect2(1158,21,98,45),"II    Pausa",false,16)
		return
	if page=="home":
		draw_texture_rect(shade,total,false)
	else:
		rect(total,Color("#041119ee"))
	_header()
	match page:
		"home": _home()
		"setup": _setup()
		"seasons": _seasons()
		"options": _options()
		"mobile": _mobile()
		"aids": _aids()
		"career": _career()
		"keys": _keys()
		"paused": _pause()
		"finish": _finish()
	if page not in ["home","paused","finish"]:
		box("back",Rect2(1060,623,160,54),"Voltar")
	if not note.is_empty(): text(note,60,664,18,Neon)

func _header():
	for i in 3:
		var x:=59+i*12
		draw_colored_polygon(PackedVector2Array([Vector2(x,60),Vector2(x+12,31),Vector2(x+20,31),Vector2(x+8,60)]),Neon)
	text("APEX",112,60,38,Chalk,true)
	text("77",184,60,38,Neon,true)
	if not app.race:
		for i in NAV.size():
			var x:=315+i*148
			var option= NAV[i]
			var selected:bool = page==option[0] or (option[0]=="options" and page in ["aids","mobile","keys"])
			add_hit(option[0],Rect2(x-16,14,142,67))
			text(option[1],x,53,17,Neon if selected or hover==option[0] else Chalk)
			if selected: rect(Rect2(x,77,74,3),Neon)
		right("%s  CR" % app.career.salary,1218,54,19,Chalk)
	else:
		right("SESSÃO ENCERRADA" if page=="finish" else "SESSÃO EM PAUSA",1218,54,17,Muted)
	rect(Rect2(58,81,1162,1),Color("#a1bdcc44"))

func _home():
	var monza:bool=app.cfg.track=="monza"
	var drive:bool=app.cfg.model=="formula"
	var yy:=181
	for i in (3 if monza else 2):
		var tone:Color=[Color("#12ae71"),Chalk,Color("#f0413d")][i] if monza else [Color("#f0413d"),Chalk][i]
		rect(Rect2(62+i*10,yy-14,10,18) if monza else Rect2(62,yy-14+9*i,29,9),tone)
	text("ITÁLIA" if monza else "MÔNACO",106,yy+2,18)
	text("MONZA" if monza else "MÔNACO",55,yy+113,122,Chalk,true)
	text("Circuito de alta velocidade" if monza else "Circuito de rua",64,yy+154,22,Muted)
	var mode:String=app.cfg.mode
	var description:String=MODES[mode]
	box("mode",Rect2(62,383,316,56),description+"      ›",false,20)
	box("play",Rect2(62,449,316,70),"",true)
	text("IR PARA A PISTA",84,494,29,Ink,true)
	draw_line(Vector2(326,484),Vector2(354,484),Ink,3.0,true)
	draw_polyline(PackedVector2Array([Vector2(343,473),Vector2(354,484),Vector2(343,495)]),Ink,3.0,true)
	var best:float=app.career.best_time(app.cfg.track,app.board_model(),app.cfg.year)
	text("Melhor volta    "+(app.format_time(best) if best>0 else "—"),64,552,17,Muted)
	var cards: Array = [
		["track","CIRCUITO","Monza" if monza else "Mônaco"],
		["car","VEÍCULO","Monoposto" if drive else "Golf GTI  •  FWD"],
		["seasons","TEMPORADA",str(app.cfg.year)],
		["rain","CLIMA","Seco" if app.cfg.rain==0 else ("Garoa" if app.cfg.rain<0.6 else "Chuva forte")]]
	for i in cards.size():
		var item=cards[i]
		var x:=60+i*292
		var area:=Rect2(x,591,282,88)
		add_hit(item[0],area)
		rect(area,Color("#203a45f5") if hover==item[0] else Color("#0a1c26e8"))
		rect(Rect2(x,591,282,2),Neon if hover==item[0] else Color("#7e9ca073"))
		text(item[1],x+19,620,15,Muted)
		text(item[2],x+19,658,26,Chalk)
		right("›",x+262,651,34,Neon)

func _title(s:String):
	text(s,58,154,56,Chalk,true)

func _seasons():
	_title("TEMPORADA")
	for i in 77:
		var yr:=1950+i
		box("year:"+str(yr),Rect2(60+(i%11)*106,188+(i/11)*58,98,50),str(yr),app.cfg.year==yr,20)

func _setup():
	_title("ACERTO DO CARRO")
	for i in 4:
		box("preset:"+str(i),Rect2(60+292*i,185,280,50),["Equilibrado","Carga alta","Velocidade","Chuva"][i])
	var spec=Profiles.spec(app.cfg.year,app.cfg.model,app.cfg.team,app.career.upgrades if app.cfg.mode in ["career","practice"] else 0.0,app.cfg.setup)
	for i in SLIDERS.size():
		var k=SLIDERS[i][0]
		var y:=255+i*54
		var val:float = app.cfg.setup.get(k,0.5)
		var enabled:bool=(k!="wing" or spec.downforce_area>0) and (k!="gearing" or spec.adjustable_gears)
		text(SLIDERS[i][1],62,y+29,19,Chalk if enabled else Muted)
		if not enabled:
			text("Fixo para este carro",310,y+29,17,Muted)
			continue
		box("minus:"+k,Rect2(296,y,48,44),"−",false,25)
		box("plus:"+k,Rect2(710,y,48,44),"+",false,25)
		rect(Rect2(364,y+19,248,6),Line)
		rect(Rect2(364,y+19,248*val,6),Neon)
		right("%d%%" % roundi(val*100),687,y+28,19)
	rect(Rect2(815,254,401,318),Tile)
	text("CONFIGURAÇÃO",844,295,17,Muted)
	text("Golf GTI" if app.cfg.model=="golf" else "FÓRMULA %d"%app.cfg.year,842,352,42,Chalk,true)
	text("%d kg     •     %d kW     •     %s"%[spec.mass,spec.power_kw,spec.drive.to_upper()],845,394,20)
	text("Altura   %d mm"%roundi(1000*spec.ride_height_m),845,443,19)
	text("Freios dianteiros   %.1f%%"%(spec.brake_bias*100),845,481,19)
	box("team",Rect2(844,507,343,48),"Equipe  %02d / %d    ›"%[app.cfg.team,11 if app.cfg.year==2026 else 10])
	if note.is_empty(): text("Os ajustes são aplicados na próxima largada.",62,659,18,Muted)

func _options():
	_title("OPÇÕES")
	for i in 5:
		var id:String=["aids","mobile","keys","sound","camera"][i]
		var item:String=["Assistências de pilotagem","Controles mobile","Teclado e controle",
			"Som do motor     "+("Ligado" if app.sound else "Desligado"),"Câmera     "+("Bico" if app.world.cockpit else "Externa")][i]
		box(id,Rect2(60,191+i*77,575,64),item,false,21)
	text("PERFIL DE CONDUÇÃO",714,233,18,Muted)
	text("Ajuste as assistências a qualquer momento.",714,282,22)
	text("Os ajustes são salvos neste dispositivo.",714,316,22)
	text("Direção, frenagem e tração são independentes",714,399,18,Muted)
	text("da dificuldade da carreira.",714,429,18,Muted)

func _mobile():
	_title("CONTROLES MOBILE")
	box("touch",Rect2(60,210,585,66),"Mostrar pedais e direção      "+("Sim" if app.touch_enabled else "Não"))
	if OS.has_feature("mobile"):
		box("analog",Rect2(60,294,585,66),"Acelerador      "+("Barra analógica" if app.analog else "Pedal digital"))
	else:
		text("A barra analógica está disponível no celular.",61,340,20,Muted)
	text("Use as setas à esquerda e os pedais à direita.",61,420,21)
	text("Na barra, arraste para cima para acelerar e para baixo para aliviar o pedal.",61,461,21,Muted)
	text("Outros dedos podem mudar de marcha e acionar ERS ou DRS.",61,502,21,Muted)

func _aids():
	_title("ASSISTÊNCIAS DE PILOTAGEM")
	box("all",Rect2(789,105,207,56),"Ativar todas",true)
	box("none",Rect2(1005,105,214,56),"Desativar todas")
	for i in AID_ROWS.size():
		var item=AID_ROWS[i]
		var x:=60+(i/7)*586
		var y:=190+(i%7)*59
		var area:=Rect2(x,y,572,53)
		add_hit("aid:"+item[0],area)
		rect(area,Line if hover=="aid:"+item[0] else Tile)
		var val=app.aids[item[0]]
		text(item[1],x+16,y+33,19)
		var choice:String=item[2][val] if item.size()==3 else ("Ligado" if val else "Desligado")
		right(choice+"   ›",x+551,y+34,19,Neon if val or item[0]=="gearbox" else Muted)

func _keys():
	_title("TECLADO E CONTROLE")
	for i in 8:
		var y:=200+i*51
		var row:Array=[["Acelerar / frear","W / S  ou  ↑ / ↓","RT / LT"],["Direção","A / D  ou  ← / →","Analógico esquerdo"],
			["Subir / reduzir marcha","E / Q","RB / LB"],["ERS","Shift","A"],["DRS ou modo X/Z","F","X"],
			["Pausa","Esc","Start"],["Reposicionar","R","Menu de pausa"],["Câmera","C","Menu de opções"]][i]
		rect(Rect2(60,y,1160,1),Line)
		for j in 3: text(row[j],76+j*381,y+34,20,Chalk if j==0 else Neon)

func _career():
	_title("CARREIRA")
	text("TEMPORADA  %d"%app.cfg.year,63,213,19,Muted)
	text("P&D    %d%%"%roundi(app.career.upgrades*100),62,282,54,Neon,true)
	text("A cada volta válida de treino, o desenvolvimento cresce 5%.",63,322,20)
	text("Cada GP vale uma temporada e rende 15.000 CR de salário.",63,360,20,Muted)
	box("practice",Rect2(62,398,300,64),"Treino livre")
	box("championship",Rect2(375,398,300,64),"GP de carreira",true)
	text("COLEÇÃO PESSOAL",63,519,16,Muted)
	box("buy",Rect2(62,537,613,63),"Golf GTI    •    "+("Na garagem" if app.career.owns_golf() else "Comprar com 30.000 CR"))
	var years:Array=app.career.history.keys()
	years.sort()
	years.reverse()
	if years.is_empty():
		text("ESTREIA POR DATA DE NASCIMENTO",749,211,18,Muted)
		for i in 3:
			var x:=750+157*i
			text(["DIA","MÊS","ANO"][i],x,260,16,Muted)
			box("birth_up:"+str(i),Rect2(x,274,142,48),"+",false,24)
			box("birth_down:"+str(i),Rect2(x,396,142,48),"−",false,24)
			var label:="%02d"%app.birth[i]
			var width:=Display.get_string_size(label,HORIZONTAL_ALIGNMENT_LEFT,-1,44).x
			text(label,x+71-width/2,375,44,Chalk,true)
		box("debut",Rect2(750,462,456,58),"Sortear temporada de estreia")
		text("A data fica só nesta sessão.",750,562,18,Muted)
		return
	text("HISTÓRICO    •    CAMPEÃO",767,211,18,Muted)
	for i in mini(7,years.size()):
		var entry=app.career.history[years[i]]
		text("%s    %s   %s"%[years[i],entry.champion,"•  nº 1" if entry.number_one!="" else ""],767,260+i*44,20)

func _pause():
	_title("PAUSA")
	for i in 5:
		box(["resume","options","recover","restart","home"][i],Rect2(60,190+i*78,506,65),
			["Continuar","Opções","Reposicionar carro","Reiniciar","Voltar ao menu"][i],i==0,21)
	text("EM PISTA",691,252,19,Muted)
	text(app.format_time(app.race.elapsed),685,341,84,Chalk,true)
	text("Posição  %d / %d"%[app.race.position(),app.race.cars.size()],691,401,24)

func _finish():
	_title("FIM DA SESSÃO")
	text(app.format_time(app.race.elapsed),57,335,124,Neon,true)
	text("Volta inválida" if app.race.invalid else "Posição   %d / %d"%[app.race.position(),app.race.cars.size()],64,400,30)
	box("restart",Rect2(62,481,310,68),"Repetir sessão",true)
	box("home",Rect2(387,481,310,68),"Voltar ao menu")
