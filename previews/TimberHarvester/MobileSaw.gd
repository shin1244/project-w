extends RefCounted

# Pose solver only. All dimensions here are local to the preview GLB (+Z forward).
const BLADE_RADIUS := 0.817
const RANGE := 7.25
const MAX_EXTENSION := 1.54
const STRIDE := 1.44
var rig: Node3D
var chassis: Node3D
var turret: Node3D
var lift: Node3D
var slide: Node3D
var ram: Node3D
var elbow: Node3D
var wrist: Node3D
var blade: Node3D
var legs: Array[Node3D] = []
var upper: Vector3
var lower: Vector3
var engagement := 0.0
var rpm := 0.0
var phase := 0.0
var contact := false
var contact_point: Vector3

func _init(model: Node3D) -> void:
	rig = model
	chassis = model.get_node("Chassis")
	turret = chassis.get_node("Turntable")
	lift = turret.get_node("Lift")
	slide = lift.get_node("Extension")
	ram = slide.get_node("InnerRam")
	elbow = ram.get_node("Elbow")
	wrist = elbow.get_node("Wrist")
	blade = wrist.get_node("Roll/Blade")
	upper = slide.position
	lower = wrist.position
	for side in ["Port", "Starboard"]:
		for row in ["Front", "Mid", "Rear"]:
			legs.append(chassis.get_node(side + row))

func walk(distance: float) -> void:
	phase = fposmod(phase + distance / STRIDE, 1.0)
	var bob := 0.036 * sin(phase * TAU * 2.0)
	chassis.position.y = 1.21 + bob
	for i in legs.size():
		# Two alternating tripods. Ground stroke cancels chassis travel exactly.
		var t := fposmod(phase + 0.5 * (i % 2), 1.0)
		var swing := maxf(0.0, (t - 0.5) * 2.0)
		var step := STRIDE * (0.25 - t + smoothstep(0.0, 1.0, swing))
		var height := 0.195 * pow(sin(PI * swing), 2.0) - bob
		var hip := legs[i]
		var knee := hip.get_child(0) as Node3D
		var foot := knee.get_child(0) as Node3D
		var a := knee.position
		var b := foot.position
		var end := a + b + Vector3(0, height, step)
		var axis := end.normalized()
		var along := (a.length_squared() - b.length_squared() + end.length_squared()) / (2.0 * end.length())
		var pole := (a - axis * a.dot(axis)).normalized()
		var pivot := along * axis + pole * sqrt(maxf(0.0, a.length_squared() - along * along))
		hip.basis = Basis(Quaternion(a.normalized(), pivot.normalized()))
		knee.basis = Basis(Quaternion(b.normalized(), hip.basis.inverse() * (end - pivot).normalized()))
		foot.basis = (hip.basis * knee.basis).inverse()

func track(delta: float, target_world: Vector3, radius: float, active: bool) -> void:
	var target := chassis.to_local(target_world) - turret.position
	var flat := Vector2(target.z, target.x)
	var dist := flat.length()
	var follow := active and dist <= RANGE and dist > 0.01
	engagement = move_toward(engagement, 1.0 if follow else 0.0, delta * 2.55)
	var blend := smoothstep(0.0, 1.0, engagement)
	var heading := flat.angle() - asin(clampf(lift.position.x / maxf(dist, 0.01), -1, 1))
	var yaw := lerp_angle(0, heading, blend)
	turret.rotation.y += clampf(angle_difference(turret.rotation.y, yaw), -delta * 2.9, delta * 2.9)

	# Aim the cutting edge at the near face. The wrist holds the guard upright.
	var reach := dist - radius - BLADE_RADIUS + 0.075 - lift.position.z - blade.position.z
	var goal := Vector2(clampf(reach, 1.32, 4.22), clampf(target.y - lift.position.y, -1.2, 0.18))
	var rest := Vector2(upper.z + lower.z, upper.y + lower.y)
	goal = rest.lerp(goal, blend)
	var length_a := upper.length()
	var length_b := lower.length()
	var extra := clampf(goal.length() - length_a - length_b + 0.46, 0, MAX_EXTENSION)
	var travel := move_toward(ram.position.length() * 2.0, extra, 3.2 * delta)
	slide.position = upper + upper.normalized() * travel * 0.5
	ram.position = upper.normalized() * travel * 0.5
	length_a += travel
	var d := clampf(goal.length(), absf(length_a - length_b) + 0.01, length_a + length_b - 0.01)
	var shoulder := goal.angle() + acos(clampf((d*d + length_a*length_a - length_b*length_b) / (2*d*length_a), -1, 1))
	var fore := goal.angle() - acos(clampf((d*d + length_b*length_b - length_a*length_a) / (2*d*length_b), -1, 1))
	var speed := delta * 3.5
	lift.rotation.x = move_toward(lift.rotation.x, atan2(upper.y,upper.z) - shoulder, speed)
	elbow.rotation.x = move_toward(elbow.rotation.x, atan2(lower.y,lower.z) - fore - lift.rotation.x, speed)
	wrist.rotation.x = -lift.rotation.x - elbow.rotation.x
	rpm = move_toward(rpm, 162.0 if follow else 0.0, delta * 245.0)
	blade.rotate_x(-rpm * TAU / 60.0 * delta)
	var edge := turret.to_local(blade.global_position) + Vector3.BACK * BLADE_RADIUS
	contact_point = turret.to_global(edge)
	var gap := turret.to_local(target_world) - edge
	contact = follow and rpm > 80 and gap.length() <= radius + 0.015 and absf(gap.x) < 0.19
