extends RefCounted

## Contato no plano da pista. O eixo Y aponta para a frente e a guinada
## positiva gira para a direita, sentido oposto ao produto vetorial 2D.
const RESTITUTION := 0.16
const RUB_FRICTION := 0.43
const SLOP := 0.001


static func grid(cars: Array) -> int:
	# Cada par uma vez, na ordem estável das posições de largada.
	var count := 0
	for i in cars.size():
		for j in range(i + 1, cars.size()):
			if resolve(cars[i], cars[j]):
				count += 1
	return count


static func _radius(axis: Vector2, side: Vector2, nose: Vector2, half: Vector2) -> float:
	return absf(side.dot(axis)) * half.x + absf(nose.dot(axis)) * half.y


static func _face_extent(normal: Vector2, right: Vector2, forward: Vector2, half: Vector2) -> Vector2:
	# Vetor do centro à face mais alinhada à normal.
	if absf(normal.dot(right)) > absf(normal.dot(forward)):
		return right * signf(normal.dot(right)) * half.x
	return forward * signf(normal.dot(forward)) * half.y


static func _patch(reference, incident, normal: Vector2, ref_right: Vector2,
		ref_forward: Vector2, inc_right: Vector2, inc_forward: Vector2) -> Vector2:
	# Recorta a face incidente contra os dois lados e o plano da face de referência.
	# O ponto médio do segmento evita torque falso entre dois para-choques alinhados.
	var ref_half := Vector2(reference.width_m, reference.length_m) * 0.5
	var inc_half := Vector2(incident.width_m, incident.length_m) * 0.5
	var tangent := Vector2(-normal.y, normal.x)
	var half_span := _radius(tangent, ref_right, ref_forward, ref_half)
	var face: Vector2 = reference.pos + _face_extent(normal, ref_right, ref_forward, ref_half)
	var opposite := _face_extent(-normal, inc_right, inc_forward, inc_half)
	var center: Vector2 = incident.pos + opposite
	var edge := opposite.normalized().orthogonal()
	var span := _radius(edge, inc_right, inc_forward, inc_half)
	var along := tangent.dot(center - face)
	var slope := tangent.dot(edge)
	var low := (-half_span - along) / slope
	var high := (half_span - along) / slope
	var left := maxf(-span, minf(low, high))
	var right := minf(span, maxf(low, high))
	var tilt := normal.dot(edge)
	if absf(tilt) > 0.000001:
		var crossing := normal.dot(face - center) / tilt
		if tilt > 0.0:
			right = minf(right, crossing)
		else:
			left = maxf(left, crossing)
	var contact := center + edge * clampf((left + right) * 0.5, -span, span)
	return contact - normal * (0.5 * normal.dot(contact - face))


static func _at_point(body, radius: Vector2) -> Vector2:
	return body.velocity + Vector2(radius.y, -radius.x) * body.yaw_rate


static func _inverse_effective_mass(a, b, ra: Vector2, rb: Vector2, axis: Vector2) -> float:
	var arm_a := ra.cross(axis)
	var arm_b := rb.cross(axis)
	return 1.0 / a.mass + 1.0 / b.mass + arm_a * arm_a / a.inertia + arm_b * arm_b / b.inertia


static func _apply(a, b, ra: Vector2, rb: Vector2, impulse: Vector2) -> void:
	a.velocity -= impulse / a.mass
	b.velocity += impulse / b.mass
	a.yaw_rate += ra.cross(impulse) / a.inertia
	b.yaw_rate -= rb.cross(impulse) / b.inertia


static func resolve(a, b) -> bool:
	var separation: Vector2 = b.pos - a.pos
	var half_a := Vector2(a.width_m, a.length_m) * 0.5
	var half_b := Vector2(b.width_m, b.length_m) * 0.5
	var reach := half_a.length() + half_b.length()
	if separation.length_squared() > reach * reach:
		return false

	var nose_a := Vector2(sin(a.heading), cos(a.heading))
	var nose_b := Vector2(sin(b.heading), cos(b.heading))
	var side_a := Vector2(nose_a.y, -nose_a.x)
	var side_b := Vector2(nose_b.y, -nose_b.x)
	var axes := [side_a, nose_a, side_b, nose_b]
	var depth := INF
	var normal := Vector2.ZERO
	var reference_a := true
	for i in 4:
		var axis: Vector2 = axes[i]
		var signed_gap := separation.dot(axis)
		var overlap := _radius(axis, side_a, nose_a, half_a) + _radius(axis, side_b, nose_b, half_b) - absf(signed_gap)
		if overlap <= 0.0:
			return false
		if overlap < depth:
			normal = axis if signed_gap >= 0.0 else -axis
			reference_a = i < 2
			depth = overlap

	var contact: Vector2
	if reference_a:
		contact = _patch(a, b, normal, side_a, nose_a, side_b, nose_b)
	else:
		contact = _patch(b, a, -normal, side_b, nose_b, side_a, nose_a)
	var ra: Vector2 = contact - a.pos
	var rb: Vector2 = contact - b.pos
	var closing := (_at_point(a, ra) - _at_point(b, rb)).dot(normal)
	if closing > 0.0:
		var bounce := RESTITUTION if closing > 1.0 else 0.0
		var impulse := (1.0 + bounce) * closing / _inverse_effective_mass(a, b, ra, rb, normal)
		_apply(a, b, ra, rb, normal * impulse)
		var tangent := normal.orthogonal()
		var sliding := (_at_point(a, ra) - _at_point(b, rb)).dot(tangent)
		var drag := sliding / _inverse_effective_mass(a, b, ra, rb, tangent)
		var cap := RUB_FRICTION * impulse
		_apply(a, b, ra, rb, tangent * clampf(drag, -cap, cap))
		# Uma batida abaixo de 1 m/s apenas encosta. O dano escala com a
		# energia dissipada por unidade de massa, e não com a duração do contato.
		var absorbed := 0.5 * impulse * (1.0 - bounce) * maxf(closing - 1.0, 0.0)
		a.damage = clampf(a.damage + absorbed / (a.mass * 430.0), 0.0, 1.0)
		b.damage = clampf(b.damage + absorbed / (b.mass * 430.0), 0.0, 1.0)

	var correction := normal * maxf(0.0, depth - SLOP)
	var total_mass: float = a.mass + b.mass
	a.pos -= correction * (b.mass / total_mass)
	b.pos += correction * (a.mass / total_mass)
	return true
