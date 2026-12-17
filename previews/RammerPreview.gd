extends Node3D

# 램머(레킹볼) 시안 미리보기. 서버 규칙은 아직 없고, 두 모드를 한 주기로 돌려 본다.
#   걷기 → 이동 모드 휘두르기 ×2 → 현장 모드로 전환 → 쇠공 낙하 ×3 → 이동 모드로 복귀
# 다리·팔은 모델의 뼈 노드(-Z로 뻗음)를 두 관절 IK로 맞춘다. 쇠사슬 고리는 손과 쇠공 사이에 늘어놓는다.
# F6으로 열거나 캡처: -- --capture (15fps 고정), --side 옆모습, --size=N 직교 크기.

const RAMMER := preload("res://previews/Rammer.glb")

const WALK_END := 3.0
const SWING := 1.8
const SWING_END := WALK_END + SWING * 2
const DEPLOY_END := SWING_END + 1.5
const DROP := 2.0
const DROP_END := DEPLOY_END + DROP * 3
const PACK_END := DROP_END + 1.5
const LOOP := PACK_END + 0.6

const BODY_MOVE := 1.45
const BODY_SITE := 0.82
const THIGH := 1.15
const SHIN := 1.5
const UPPER_ARM := 0.85
const FOREARM_R := 1.6   # 오른팔은 윈치 붐이라 길다
const FOREARM_L := 0.85
const LEG_NAMES := ["LegFL", "LegFR", "LegRL", "LegRR"]

var _model: Node3D
var _body: Node3D
var _torso: Node3D
var _ball: Node3D
var _links: Array[Node3D] = []
var _legs: Array[Dictionary] = []
var _arm_r: Dictionary
var _arm_l: Dictionary
var _body_rest: Vector3
var _time := 0.0
var _fixed_step := 0.0
var _dust: CPUParticles3D
var _rings: Array[MeshInstance3D] = []
var _ring_age := 10.0
var _impact_seen := false
var _steam: CPUParticles3D
var _last_anchor := Vector3.ZERO

func _ready() -> void:
	var args := Array(OS.get_cmdline_user_args())
	if args.any(func(a: String) -> bool: return a.begins_with("--capture")):
		_fixed_step = 1.0 / 15.0
	_stage(args)
	_model = RAMMER.instantiate() as Node3D
	add_child(_model)
	for mesh in _model.find_children("*", "MeshInstance3D"):
		for index in mesh.mesh.get_surface_count():
			var material := mesh.mesh.surface_get_material(index).duplicate() as StandardMaterial3D
			if material.resource_name == "team_enamel":
				material.albedo_color = Color("295ebb")
			mesh.set_surface_override_material(index, material)
	_body = _model.find_child("Body", true, false) as Node3D
	_body_rest = _body.position
	_torso = _body.get_node("Torso") as Node3D
	_ball = _model.find_child("Ball", true, false) as Node3D
	var chain := _model.find_child("Chain", true, false) as Node3D
	for link in chain.get_children():
		_links.append(link as Node3D)
	for leg_name in LEG_NAMES:
		var leg := _body.get_node(leg_name) as Node3D
		_legs.append({
			"thigh": leg.find_child(leg_name + "Thigh"), "knee": leg.find_child(leg_name + "Knee"), "foot": leg.find_child(leg_name + "Foot"),
			"hip": _body.position + leg.position, "front": leg.position.z < 0, "right": leg.position.x > 0,
		})
	var chest := _torso.get_node("Chest") as Node3D
	for side in ["ArmR", "ArmL"]:
		var arm := chest.get_node(side) as Node3D
		var data := {"shoulder": arm, "upper": arm.find_child(side + "Upper"), "fore": arm.find_child(side + "Fore"),
			"hand": arm.find_child(side + "Hand")}
		if side == "ArmR": _arm_r = data
		else: _arm_l = data
	_add_shadow()
	_dust = _make_dust()
	_steam = _make_steam()
	for i in 3:
		var ring := MeshInstance3D.new()
		var torus := TorusMesh.new()
		torus.inner_radius = 0.92
		torus.outer_radius = 1.0
		torus.rings = 48
		torus.ring_segments = 4
		ring.mesh = torus
		var material := StandardMaterial3D.new()
		material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		material.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		material.albedo_color = Color(0.93, 0.85, 0.68, 0.0)
		ring.material_override = material
		ring.scale = Vector3(1, 0.02, 1)
		ring.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(ring)
		_rings.append(ring)

func _stage(args: Array) -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color("2a3238")
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color("c4d0d6")
	env.ambient_light_energy = 0.6
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	var world := WorldEnvironment.new()
	world.environment = env
	add_child(world)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-50, -30, 0)
	sun.light_energy = 1.25
	sun.light_color = Color("fff0d8")
	sun.shadow_enabled = true
	sun.directional_shadow_max_distance = 40
	add_child(sun)
	var ground := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(60, 60)
	var ground_mat := StandardMaterial3D.new()
	ground_mat.albedo_color = Color("57584f")
	ground_mat.roughness = 0.95
	plane.material = ground_mat
	ground.mesh = plane
	add_child(ground)
	var size := 6.5
	for a in args:
		if String(a).begins_with("--size="): size = float(String(a).substr(7))
	var camera := Camera3D.new()
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = size
	camera.far = 200
	camera.current = true
	var target := Vector3(0, 1.7, -1.0)
	add_child(camera)
	if "--side" in args:
		camera.look_at_from_position(target + Vector3(30, 2, 0), target, Vector3.UP)
	else:
		# 경기 카메라처럼 위에서 내려다보되, 비스듬히(왼쪽 앞에서) 본다.
		camera.look_at_from_position(target + Vector3(-16, 14, -13), target, Vector3.UP)

func _process(delta: float) -> void:
	_time += _fixed_step if _fixed_step > 0.0 else delta
	var t := fposmod(_time, LOOP)
	var site := 0.0
	if t >= SWING_END and t < DEPLOY_END: site = smoothstep(SWING_END, DEPLOY_END, t)
	elif t >= DEPLOY_END and t < DROP_END: site = 1.0
	elif t >= DROP_END and t < PACK_END: site = 1.0 - smoothstep(DROP_END, PACK_END, t)
	var transforming := (t >= SWING_END and t < DEPLOY_END) or (t >= DROP_END and t < PACK_END)
	_steam.emitting = transforming
	var walking := t < WALK_END
	var gait := fposmod(t / 1.1, 1.0)
	var bob := 0.0
	if walking: bob = -0.06 * absf(sin(gait * TAU))
	# ── 몸통 ──
	var impact_shake := 0.0
	var drop_t := -1.0
	if t >= DEPLOY_END and t < DROP_END:
		drop_t = fposmod(t - DEPLOY_END, DROP)
		if drop_t >= 0.85 and drop_t < 1.1: impact_shake = -0.06 * (1.0 - (drop_t - 0.85) / 0.25)
	_body.position = Vector3(_body_rest.x, lerpf(BODY_MOVE, BODY_SITE, site) + bob + impact_shake, _body_rest.z)
	_body.rotation = Vector3(lerpf(0.0, -0.05, site), 0, 0)
	# ── 다리 ──
	for i in _legs.size():
		var leg := _legs[i]
		var hip: Vector3 = leg.hip
		var sx := 1.0 if leg.right else -1.0
		var sz := -1.0 if leg.front else 1.0
		var move_foot := Vector3(sx * 1.45, 0.16, hip.z + sz * 0.35)
		var site_foot := Vector3(sx * 2.35, 0.16, hip.z + sz * 1.05)
		var foot := move_foot.lerp(site_foot, site)
		if transforming:
			var k := site if t < DEPLOY_END else 1.0 - site
			foot.y += sin(clampf(k * 1.4 - (0.1 * i), 0.0, 1.0) * PI) * 0.35
		if walking:
			var phase := fposmod(gait + (0.0 if (i == 0 or i == 3) else 0.5), 1.0)
			if phase < 0.5:
				foot.z += lerpf(0.35, -0.35, phase / 0.5)
			else:
				var k := (phase - 0.5) / 0.5
				foot.z += lerpf(-0.35, 0.35, k)
				foot.y += sin(k * PI) * 0.4
		var pole := Vector3(sx * 0.8, 1.2, 0)
		_ik(leg.thigh, leg.knee, THIGH, SHIN, _model.to_global(foot), _model.global_basis * pole)
		(leg.foot as Node3D).global_basis = _model.global_basis
	# ── 상반신·팔·쇠공 ──
	var hand_r := Vector3(0.95, 1.85, -1.9)   # 모델 좌표 목표
	var hand_l := Vector3(-0.95, 1.95, -1.75)
	var torso_yaw := 0.0
	var torso_lean := 0.0
	var ball_mode := "fist"   # fist: 주먹에 붙음 / chain: 사슬로 매달림
	var drop_ball_y := 0.0
	if walking:
		hand_r += Vector3(0, 0, sin(gait * TAU) * 0.25)
		hand_l += Vector3(0, 0, -sin(gait * TAU) * 0.25)
	elif t < SWING_END:
		var s := fposmod(t - WALK_END, SWING)
		if s < 0.7:
			var k := ease(s / 0.7, 0.5)
			hand_r = hand_r.lerp(Vector3(1.7, 3.2, -0.6), k)
			torso_yaw = lerpf(0.0, -0.55, k)
			torso_lean = lerpf(0.0, 0.08, k)
		elif s < 0.88:
			var k := ease((s - 0.7) / 0.18, 2.2)
			hand_r = Vector3(1.7, 3.2, -0.6).lerp(Vector3(-0.4, 1.3, -2.6), k)
			torso_yaw = lerpf(-0.55, 0.45, k)
			torso_lean = lerpf(0.08, -0.12, k)
			if s >= 0.86 and not _impact_seen:
				_impact(_model.to_global(Vector3(-0.6, 0.1, -3.0)), 0.55)
				_impact_seen = true
		else:
			var k := ease((s - 0.88) / (SWING - 0.88), 0.6)
			hand_r = Vector3(-0.4, 1.3, -2.6).lerp(hand_r, k)
			torso_yaw = lerpf(0.45, 0.0, k)
			torso_lean = lerpf(-0.12, 0.0, k)
			_impact_seen = false
		hand_l = hand_l + Vector3(-0.2, -0.2, 0.3)
	else:
		# 현장 모드: 오른팔을 위로 뻗고, 왼팔은 땅을 짚는다.
		var up_r := Vector3(0.9, 4.5, -2.0)
		var down_l := Vector3(-1.9, 0.15, -2.4)
		hand_r = hand_r.lerp(up_r, site)
		hand_l = hand_l.lerp(down_l, site)
		torso_lean = lerpf(0.0, 0.1, site)
		if drop_t >= 0.0:
			ball_mode = "chain"
			var top := 9.0  # 손 아래 1.0에서 멈춤(아래 hang으로 자름)
			var floor_y := 0.44
			if drop_t < 0.45:
				drop_ball_y = top
			elif drop_t < 0.85:
				var k := (drop_t - 0.45) / 0.4
				drop_ball_y = lerpf(minf(top, _hang_local()), floor_y, k * k)
			elif drop_t < 1.2:
				drop_ball_y = floor_y
				if not _impact_seen:
					_impact(Vector3(_last_anchor.x, _model.global_position.y + 0.05, _last_anchor.z), 1.0)
					_impact_seen = true
			else:
				var k := ease((drop_t - 1.2) / (DROP - 1.2), 0.6)
				drop_ball_y = lerpf(floor_y, _hang_local(), k)
				_impact_seen = false
	_torso.rotation = Vector3(torso_lean, torso_yaw, 0)
	_ik(_arm_r.upper, _arm_r.fore, UPPER_ARM, FOREARM_R, _model.to_global(hand_r), _model.global_basis * Vector3(1, -0.4, 0.8))
	_ik(_arm_l.upper, _arm_l.fore, UPPER_ARM, FOREARM_L, _model.to_global(hand_l), _model.global_basis * Vector3(-1, -0.4, 0.8))
	var hand := _arm_r.hand as Node3D
	var anchor := hand.global_position + (-hand.global_basis.z) * 0.25
	_last_anchor = anchor
	var ball_pos: Vector3
	if ball_mode == "fist":
		ball_pos = anchor + (-hand.global_basis.z).normalized() * 0.62
	else:
		var hang := anchor.y - 1.0
		var y := hang if drop_ball_y < 0.0 else minf(hang, _model.to_global(Vector3(0, drop_ball_y, 0)).y)
		ball_pos = Vector3(anchor.x, y, anchor.z)
	_place_ball(anchor, ball_pos)
	_update_rings(_fixed_step if _fixed_step > 0.0 else delta)

func _hang_local() -> float:
	var hand := _arm_r.hand as Node3D
	return _model.to_local(hand.global_position).y - 1.25

func _place_ball(anchor: Vector3, ball_pos: Vector3) -> void:
	_ball.global_position = ball_pos
	var top := ball_pos + Vector3.UP * 0.0
	var up := (anchor - ball_pos)
	if up.length() > 0.01:
		var y := up.normalized()
		var x := y.cross(Vector3.FORWARD if absf(y.dot(Vector3.FORWARD)) < 0.9 else Vector3.RIGHT).normalized()
		_ball.global_basis = Basis(x, y, x.cross(y))
	# 사슬: 공 위 고리(0.65)에서 손까지
	var start := ball_pos + (anchor - ball_pos).normalized() * 0.65
	var length := start.distance_to(anchor)
	var on_ground := ball_pos.y < _model.to_global(Vector3(0, 0.6, 0)).y
	var count := clampi(int(round(length / 0.13)), 1, _links.size())
	for i in _links.size():
		var link := _links[i]
		link.visible = i < count
		if i >= count: continue
		var f := (i + 0.5) / count
		var p := start.lerp(anchor, f)
		if on_ground:
			# 공이 땅에 닿으면 사슬이 살짝 늘어진다.
			p += Vector3(sin(f * PI) * 0.25, 0, 0)
		link.global_position = p
		var dir := (anchor - start).normalized()
		var side := dir.cross(Vector3.RIGHT).normalized()
		if side.length() < 0.1: side = Vector3.FORWARD
		var basis := Basis(side.cross(dir), dir, side)
		if i % 2 == 1: basis = basis.rotated(dir, PI / 2)
		link.global_basis = basis

func _ik(upper: Node3D, lower: Node3D, l1: float, l2: float, target: Vector3, pole: Vector3) -> void:
	var start := upper.global_position
	var to := target - start
	var distance := clampf(to.length(), absf(l1 - l2) + 0.01, l1 + l2 - 0.01)
	var dir := to.normalized()
	var along := (l1 * l1 - l2 * l2 + distance * distance) / (2.0 * distance)
	var height := sqrt(maxf(0.0, l1 * l1 - along * along))
	var bend := (pole - dir * pole.dot(dir)).normalized()
	var joint := start + dir * along + bend * height
	upper.look_at(joint, bend)
	var end := start + dir * distance
	lower.look_at(end, bend)

func _impact(point: Vector3, strength: float) -> void:
	_dust.global_position = point
	_dust.amount = int(30 * strength) + 6
	_dust.restart()
	_ring_age = 0.0
	for i in _rings.size():
		_rings[i].global_position = point + Vector3(0, 0.03, 0)
		_rings[i].set_meta("strength", strength)

func _update_rings(dt: float) -> void:
	_ring_age += dt
	for i in _rings.size():
		var ring := _rings[i]
		var age := _ring_age - i * 0.08
		var visible := age >= 0.0 and age < 0.55
		ring.visible = visible
		if not visible: continue
		var k := age / 0.55
		var strength := float(ring.get_meta("strength", 1.0))
		var r := lerpf(0.4, 2.6 * strength, ease(k, 0.4))
		ring.scale = Vector3(r, 0.02, r)
		(ring.material_override as StandardMaterial3D).albedo_color.a = (1.0 - k) * 0.8

func _make_dust() -> CPUParticles3D:
	var dust := CPUParticles3D.new()
	dust.one_shot = true
	dust.emitting = false
	dust.amount = 36
	dust.lifetime = 1.0
	dust.explosiveness = 1.0
	dust.local_coords = false
	dust.emission_shape = CPUParticles3D.EMISSION_SHAPE_SPHERE
	dust.emission_sphere_radius = 0.5
	dust.direction = Vector3(0, 0.3, 0)
	dust.spread = 180.0
	dust.flatness = 0.7
	dust.initial_velocity_min = 1.5
	dust.initial_velocity_max = 3.2
	dust.gravity = Vector3(0, -2.0, 0)
	dust.damping_min = 2.5
	dust.damping_max = 3.5
	dust.scale_amount_min = 0.6
	dust.scale_amount_max = 1.3
	var ramp := Gradient.new()
	ramp.set_color(0, Color(0.62, 0.55, 0.45, 0.85))
	ramp.set_color(1, Color(0.62, 0.55, 0.45, 0.0))
	dust.color_ramp = ramp
	dust.mesh = _puff_mesh(0.3)
	add_child(dust)
	return dust

func _make_steam() -> CPUParticles3D:
	var steam := CPUParticles3D.new()
	steam.emitting = false
	steam.amount = 24
	steam.lifetime = 1.2
	steam.local_coords = false
	steam.direction = Vector3(0.2, 1, 0.3)
	steam.spread = 18.0
	steam.initial_velocity_min = 1.4
	steam.initial_velocity_max = 2.2
	steam.gravity = Vector3(0, 0.3, 0)
	steam.scale_amount_min = 0.5
	steam.scale_amount_max = 1.2
	var curve := Curve.new()
	curve.add_point(Vector2(0, 0.4))
	curve.add_point(Vector2(1, 1.6))
	steam.scale_amount_curve = curve
	var ramp := Gradient.new()
	ramp.set_color(0, Color(0.9, 0.92, 0.9, 0.75))
	ramp.set_color(1, Color(0.9, 0.92, 0.9, 0.0))
	steam.color_ramp = ramp
	steam.mesh = _puff_mesh(0.25)
	# 굴뚝 끝(Boiler 기준 0.47, 1.68, 0.98)
	var boiler := _body.get_node("Boiler") as Node3D
	steam.position = Vector3(0.47, 1.8, 0.98)
	boiler.add_child(steam)
	return steam

func _puff_mesh(radius: float) -> SphereMesh:
	var mesh := SphereMesh.new()
	mesh.radius = radius
	mesh.height = radius * 1.5
	mesh.radial_segments = 8
	mesh.rings = 4
	var material := StandardMaterial3D.new()
	material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	material.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	material.vertex_color_use_as_albedo = true
	mesh.material = material
	return mesh

func _add_shadow() -> void:
	var shadow := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(5.5, 6.0)
	var material := ShaderMaterial.new()
	material.shader = preload("res://visuals/ContactShadow.gdshader")
	material.set_shader_parameter("round_base", true)
	material.set_shader_parameter("strength", 0.6)
	material.set_shader_parameter("shadow_color", Color("182333"))
	plane.material = material
	shadow.mesh = plane
	shadow.position = Vector3(0, 0.02, -0.2)
	shadow.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_model.add_child(shadow)
