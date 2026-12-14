extends RefCounted

# The course is sampled in the same metre-based plane used by the car solver.
var name: String
var half_width: float
var runoff: float
var points := PackedVector2Array()
var corners := PackedFloat32Array()
var speed := PackedFloat32Array()
var spacing: float
var length: float

func _init(id: String):
	name = id
	half_width = 7.8 if id == "monza" else 6.4
	runoff = 5.2 if id == "monza" else 2.0
	var knots: Array
	if id == "monza":
		knots = [[0,-300],[0,0],[0,450],[0,713],[13,760],[54,792],[75,831],[70,944],[23,1082],[-123,1189],[-308,1198],[-423,1117],[-501,908],[-578,733],[-636,710],[-667,669],[-646,617],[-488,523],[-432,420],[-455,329],[-675,229],[-722,118],[-684,-9],[-568,-97],[-329,-197],[-289,-244],[-311,-291],[-431,-355],[-499,-467],[-471,-580],[-320,-641],[-173,-635],[-45,-558],[-5,-439]]
	else:
		knots = [[0,-135],[0,0],[0,212],[16,252],[107,273],[153,320],[146,420],[65,494],[-82,509],[-165,458],[-170,393],[-101,332],[-86,282],[-135,232],[-190,237],[-212,279],[-215,328],[-239,344],[-269,325],[-253,244],[-258,189],[-344,145],[-388,57],[-384,-84],[-338,-197],[-249,-248],[-206,-295],[-216,-337],[-275,-369],[-302,-423],[-272,-468],[-179,-484],[-137,-451],[-145,-397],[-112,-344],[-32,-306],[-3,-248]]
	var raw := PackedVector2Array()
	var distances := PackedFloat32Array([0.0])
	for i in knots.size():
		var p := func(n:int): return Vector2(knots[n % knots.size()][0],knots[n % knots.size()][1])
		for j in 60:
			var pt: Vector2 = p.call(i).cubic_interpolate(p.call(i+1),p.call(i-1),p.call(i+2),j/60.0)
			if not raw.is_empty(): distances.append(distances[-1]+pt.distance_to(raw[-1]))
			raw.append(pt)
	raw.append(raw[0])
	distances.append(distances[-1]+raw[-1].distance_to(raw[-2]))
	length = distances[-1]
	var steps := ceili(length / 3.5)
	spacing = length/steps
	var k := 0
	for j in steps:
		var s := j*spacing
		while distances[k+1] < s: k+=1
		points.append(raw[k].lerp(raw[k+1], inverse_lerp(distances[k],distances[k+1],s)))
	for i in steps:
		var a := points[i]-at(i-4)
		var b := at(i+4)-points[i]
		var curvature := -a.angle_to(b)/(4.0*spacing)
		corners.append(curvature)
		speed.append(clampf(sqrt(12.0/maxf(absf(curvature),0.0001)),10.5,84.0))
	# Back-propagate brake zones along the closed lap.
	for j in range(steps*2-1,-1,-1):
		var i := j%steps
		speed[i] = minf(speed[i], sqrt(speed[(i+1)%steps]**2+2.0*8.5*spacing))

func at(i: int) -> Vector2:
	return points[posmod(i,points.size())]

func forward(i: int) -> Vector2:
	return (at(i+1)-at(i-1)).normalized()

func right(i: int) -> Vector2:
	var f := forward(i)
	return Vector2(f.y,-f.x)

func line(i: int) -> Vector2:
	var bend := corners[posmod(i,points.size())]
	return at(i)+right(i)*clampf(bend*95.0,-half_width*0.40,half_width*0.40)

func nearest(pos: Vector2, previous: int) -> int:
	var best := previous
	var d := pos.distance_squared_to(at(best))
	for j in range(previous-2,previous+3):
		var candidate := pos.distance_squared_to(at(j))
		if candidate < d:
			best = j
			d = candidate
	return posmod(best,points.size())

func v3(pos: Vector2, h:=0.0) -> Vector3:
	return Vector3(pos.x,h,-pos.y)
