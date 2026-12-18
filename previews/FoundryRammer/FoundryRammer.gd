extends Node3D

# 램머(레킹볼) 시안 미리보기. 서버 규칙은 아직 없고, 두 모드를 한 주기로 돌려 본다.
#   걷기 → 이동 모드 휘두르기 ×2 → 현장 모드로 전환 → 쇠공 낙하 ×3 → 이동 모드로 복귀
# 무게감(사용자 참고: 던 오브 워 드레드노트): 느린 걸음, 디딜 때 몸 꺼짐·흙먼지, 상반신이 늦게 따라옴,
# 긴 준비 → 짧은 타격 → 히트스톱 → 반동, 전환 때 내려앉으며 튕김.
# 다리·팔은 모델의 뼈 노드(-Z로 뻗음)를 두 관절 IK로 맞춘다. 쇠사슬 고리는 손과 쇠공 사이에 늘어놓는다.
# F6으로 열거나 캡처: -- --capture (15fps 고정), --side 옆모습, --size=N 직교 크기.

@export var rig: PackedScene
@export var open_cab := false

const WALK_END := 4.2
const SWING := 2.2
const SWING_END := WALK_END + SWING * 2
const DEPLOY := 1.8
const DEPLOY_END := SWING_END + DEPLOY
const DROP := 2.4
const DROP_END := DEPLOY_END + DROP * 3
const PACK_END := DROP_END + DEPLOY
const LOOP := PACK_END + 0.6

const GAIT := 1.7          # 한 주기(두 쌍이 한 번씩 디딤)
const SWING_PART := 0.35   # 주기 중 발을 드는 비율
const STRIDE := 0.36       # 발이 앞뒤로 움직이는 반폭
const BODY_MOVE := 1.05
const BODY_SITE := 0.62
const THIGH := 0.75
const SHIN := 0.9
const UPPER_ARM := 0.8
const FOREARM_R := 1.5     # 오른팔은 윈치 붐이라 길다
const FOREARM_L := 0.8
const LEG_NAMES := ["LegFL", "LegFR", "LegRL", "LegRR"]

var _model: Node3D
var _body: Node3D
var _torso: Node3D
var _driver: Node3D
var _drum: Node3D
var _outer: Node3D
var _inner: Node3D
const STAGE_TRAVEL := 1.06
const PULLEY := 0.4
var _ball: Node3D
var _links: Array[Node3D] = []
var _legs: Array[Dictionary] = []
var _arm_r: Dictionary
var _arm_l: Dictionary
var _body_rest: Vector3
var _torso_rest: Vector3
# 현장 모드에서 상체가 뒤로 젖혀질 때 가슴과 오른팔 장갑이 뒤쪽 보일러에 묻히지 않도록
# 허리를 앞·위로 옮긴다.
const SITE_TORSO_SHIFT := Vector3(0, 0.2, -0.7)
var _time := 0.0
var _prev_t := 0.0
var _fixed_step := 0.0
var _dip := 0.0            # 디딤·충격으로 몸이 꺼진 양(서서히 회복)
var _roll_lag := 0.0
var _rings: Array[MeshInstance3D] = []
var _ring_age := 10.0
var _impact_seen := false
var _steam: CPUParticles3D
var _smoke: CPUParticles3D
var _walk_dust: CPUParticles3D
var _puffs: Array[CPUParticles3D] = []
var _debris: CPUParticles3D
var _sparks: CPUParticles3D
var _puff_index := 0
var _last_anchor := Vector3.ZERO
var _landed: Array[bool] = [true, true, true, true]

func _ready() -> void:
	var args := Array(OS.get_cmdline_user_args())
	if args.any(func(a: String) -> bool: return a.begins_with("--capture")):
		_fixed_step = 1.0 / 15.0
	_stage(args)
	_model = rig.instantiate() as Node3D
	add_child(_model)
	for mesh in _model.find_children("*", "MeshInstance3D"):
		for index in mesh.mesh.get_surface_count():
			var material := mesh.mesh.surface_get_material(index).duplicate() as StandardMaterial3D
			material.vertex_color_use_as_albedo = true
			if material.resource_name == "team_enamel":
				material.albedo_color = Color("a82e25") if "--red" in args else Color("264e98")
			mesh.set_surface_override_material(index, material)
	_body = _model.find_child("Body", true, false) as Node3D
	_body_rest = _body.position
	_torso = _body.get_node("Torso") as Node3D
	_torso_rest = _torso.position
	_drum = _model.find_child("LiftDrum", true, false) as Node3D
	_ball = _model.find_child("Ball", true, false) as Node3D
	for link in (_model.find_child("Chain", true, false) as Node3D).get_children():
		_links.append(link as Node3D)
	for leg_name in LEG_NAMES:
		var leg := _body.get_node(leg_name) as Node3D
		_legs.append({
			"thigh": leg.find_child(leg_name + "Thigh"), "knee": leg.find_child(leg_name + "Knee"),
			"foot": leg.find_child(leg_name + "Foot"),
			"hip": _body.position + leg.position, "front": leg.position.z < 0, "right": leg.position.x > 0,
		})
	var chest := _torso.get_node("Chest") as Node3D
	if open_cab:
		_driver = chest.get_node("Head") as Node3D
	for side in ["ArmR", "ArmL"]:
		var arm := chest.get_node(side) as Node3D
		var data := {"upper": arm.find_child(side + "Upper"), "fore": arm.find_child(side + "Fore"),
			"hand": arm.find_child(side + "Hand")}
		if side == "ArmR": _arm_r = data
		else: _arm_l = data
	if _drum != null:
		_outer = _sleeve(_arm_r.fore, 0.424, Color("494c50"))
		_inner = _sleeve(_arm_r.fore, 0.317, Color("85847b"))
	_add_shadow()
	var boiler := _body.get_node("Boiler") as Node3D
	_smoke = _particles(18, 2.2, Color(0.16, 0.15, 0.14, 0.7), 0.45, 0.8, 1.4)
	_smoke.direction = Vector3(0.3, 1, 0.4)
	_smoke.spread = 14.0
	_smoke.gravity = Vector3(0.25, 0.25, 0.1)
	_smoke.one_shot = false
	_smoke.position = Vector3(0.52, 2.05, 1.06)
	boiler.add_child(_smoke)
	_smoke.emitting = true
	_steam = _particles(30, 1.1, Color(0.9, 0.92, 0.9, 0.8), 0.35, 1.6, 2.6)
	_steam.direction = Vector3(0.2, 1, 0.3)
	_steam.spread = 22.0
	_steam.one_shot = false
	_steam.position = Vector3(0.52, 2.05, 1.06)
	boiler.add_child(_steam)
	_walk_dust = _particles(24, 1.3, Color(0.6, 0.53, 0.43, 0.55), 0.45, 0.4, 0.9)
	_walk_dust.emission_shape = CPUParticles3D.EMISSION_SHAPE_BOX
	_walk_dust.emission_box_extents = Vector3(1.6, 0.05, 1.6)
	_walk_dust.direction = Vector3(0, 0.2, 0)
	_walk_dust.spread = 180.0
	_walk_dust.flatness = 0.8
	_walk_dust.one_shot = false
	_walk_dust.position = Vector3(0, 0.12, 0)
	_model.add_child(_walk_dust)
	for i in 8:
		var puff := _particles(14, 1.0, Color(0.6, 0.53, 0.43, 0.8), 0.4, 0.9, 2.0)
		puff.emission_shape = CPUParticles3D.EMISSION_SHAPE_SPHERE
		puff.emission_sphere_radius = 0.35
		puff.direction = Vector3(0, 0.25, 0)
		puff.spread = 180.0
		puff.flatness = 0.75
		add_child(puff)
		_puffs.append(puff)
	_debris = _particles(22, 1.1, Color(0.28, 0.24, 0.2, 1.0), 0.09, 3.0, 5.5, true)
	_debris.direction = Vector3(0, 1, 0)
	_debris.spread = 55.0
	_debris.gravity = Vector3(0, -14, 0)
	add_child(_debris)
	_sparks = _particles(26, 0.45, Color(1.0, 0.62, 0.2, 1.0), 0.045, 3.5, 7.0)
	_sparks.direction = Vector3(0, 0.8, 0)
	_sparks.spread = 75.0
	_sparks.gravity = Vector3(0, -12, 0)
	add_child(_sparks)
	for i in 3:
		var ring := MeshInstance3D.new()
		var torus := TorusMesh.new()
		torus.inner_radius = 0.9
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
	sun.light_energy = 1.02
	sun.light_color = Color("fff0d8")
	sun.shadow_enabled = true
	sun.directional_shadow_max_distance = 40
	add_child(sun)
	var bounce := DirectionalLight3D.new()
	bounce.rotation_degrees = Vector3(-24, 138, 0)
	bounce.light_energy = 0.46
	bounce.light_color = Color("c1daff")
	add_child(bounce)
	var ground := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(60, 60)
	var ground_mat := StandardMaterial3D.new()
	ground_mat.albedo_color = Color("555e62")
	ground_mat.roughness = 0.95
	plane.material = ground_mat
	ground.mesh = plane
	add_child(ground)
	var size := 7.0
	for a in args:
		if String(a).begins_with("--size="): size = float(String(a).substr(7))
	var camera := Camera3D.new()
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = size
	camera.far = 200
	camera.current = true
	var target := Vector3(0, 1.64, -1.05)
	add_child(camera)
	# --cam=x,y,z: 점검용 카메라 위치(대상 기준)
	var cam_off := Vector3.ZERO
	for a in args:
		if String(a).begins_with("--cam="):
			var v := String(a).substr(6).split(",")
			cam_off = Vector3(float(v[0]), float(v[1]), float(v[2]))
	if cam_off != Vector3.ZERO:
		camera.look_at_from_position(target + cam_off, target, Vector3.UP)
	elif "--side" in args:
		camera.look_at_from_position(target + Vector3(30, 2, 0), target, Vector3.UP)
	else:
		camera.look_at_from_position(target + Vector3(-14, 11, -18), target, Vector3.UP)

# Two sliding sections live inside the forearm. The wrist carries the pulley.
func _sleeve(parent: Node3D, width: float, paint: Color) -> Node3D:
	var section := Node3D.new()
	parent.add_child(section)
	for collar in [false, true]:
		var piece := MeshInstance3D.new()
		var box := BoxMesh.new()
		var span := width + (0.065 if collar else 0.0)
		box.size = Vector3(span, span, 0.115 if collar else 1.32)
		var finish := StandardMaterial3D.new()
		finish.albedo_color = Color("a27b48") if collar else paint
		finish.metallic = 0.74
		finish.roughness = 0.53
		box.material = finish
		piece.mesh = box
		piece.position.z = 0.08 if collar else 0.66
		section.add_child(piece)
	return section

func _process(delta: float) -> void:
	var dt := _fixed_step if _fixed_step > 0.0 else delta
	_time += dt
	var t := fposmod(_time, LOOP)
	if t < _prev_t:
		_landed = [true, true, true, true]
	var walking := t < WALK_END
	var stride_weight := 1.0 - smoothstep(WALK_END - 0.55, WALK_END, t)
	var site := 0.0
	var deploy_k := -1.0
	if t >= SWING_END and t < DEPLOY_END:
		deploy_k = (t - SWING_END) / DEPLOY
		site = _settle(deploy_k)
	elif t >= DEPLOY_END and t < DROP_END:
		site = 1.0
	elif t >= DROP_END and t < PACK_END:
		deploy_k = (t - DROP_END) / DEPLOY
		site = 1.0 - smoothstep(0.0, 1.0, deploy_k)
	_steam.emitting = deploy_k >= 0.0 and deploy_k < 0.8
	_walk_dust.emitting = walking
	# 걷는 동안 모델이 앞(-Z)으로 천천히 나아간다. 발은 땅에 박힌 채 미끄러지지 않는다.
	var speed := 2.0 * STRIDE / (GAIT * (1.0 - SWING_PART) * 0.5) * 0.5
	var brake := clampf((t - WALK_END + 0.55) / 0.55, 0.0, 1.0)
	var travel := (minf(t, WALK_END) - 0.55 * brake * brake * brake * (1.0 - 0.5 * brake)) * speed
	_model.position = Vector3(0, 0, 1.3 - travel)
	var gait := fposmod(t / GAIT, 1.0)
	# ── 다리 ──
	var roll := 0.0
	var targets: Array[Vector3] = []
	for i in _legs.size():
		var leg := _legs[i]
		var hip: Vector3 = leg.hip
		var sx := 1.0 if leg.right else -1.0
		var sz := -1.0 if leg.front else 1.0
		var move_foot := Vector3(sx * 1.3, 0.14, hip.z + sz * 0.1)
		var site_foot := Vector3(sx * 1.85, 0.14, hip.z + sz * 0.55)
		var foot := move_foot.lerp(site_foot, clampf(site, 0.0, 1.0))
		var lifted := false
		if deploy_k >= 0.0:
			# 발을 하나씩 들어 옮긴다(전환 순서: 앞왼 → 앞오 → 뒤왼 → 뒤오).
			var k := clampf((deploy_k - i * 0.13) / 0.35, 0.0, 1.0)
			if k > 0.0 and k < 1.0:
				foot.y += sin(k * PI) * 0.45
				lifted = true
		if walking:
			var pair := 0.0 if (i == 0 or i == 3) else 0.5
			var phase := fposmod(gait + pair, 1.0)
			if phase < SWING_PART:
				var k := phase / SWING_PART
				foot.z += lerpf(STRIDE, -STRIDE, smoothstep(0.0, 1.0, k))
				# 천천히 들었다가 빠르게 내려 박는다.
				foot.y += (sin(minf(k * 1.25, 1.0) * PI) if k < 0.8 else 0.0) * 0.38
				lifted = true
			else:
				var k := (phase - SWING_PART) / (1.0 - SWING_PART)
				foot.z += lerpf(-STRIDE, STRIDE, k)
			# 디딘 다리 쪽으로 몸을 싣는다.
			roll = sin(gait * TAU - 0.32) * 0.026 * stride_weight
			foot = move_foot.lerp(foot, stride_weight)
		if not lifted and not _landed[i]:
			_stomp(_model.to_global(foot), 0.6 if walking else 1.0)
			_dip = maxf(_dip, 0.1 if walking else 0.14)
		_landed[i] = not lifted
		targets.append(_model.to_global(foot))
	# ── 상반신·팔·쇠공 ──
	var brace := smoothstep(0.0, 0.82, site) if _drum != null else 0.0
	var extension := deploy_k if t < DEPLOY_END else 1.0 - deploy_k
	if deploy_k < 0.0: extension = clampf(site, 0.0, 1.0)
	var slide := smoothstep(0.24, 1.0, extension) if _drum != null else 0.0
	var hand_r := Vector3(1.4, 1.7, -2.1)
	var hand_l := Vector3(-1.4, 1.8, -1.9)
	var torso_yaw := 0.0
	var torso_lean := 0.0
	var lurch := 0.0
	var ball_mode := "fist"
	var drop_ball_y := -1.0
	if walking:
		torso_yaw = stride_weight * 0.112 * sin(gait * TAU - 0.52)
		torso_lean = stride_weight * (-0.095 + 0.043 * cos(gait * TAU * 2.0 - 0.8))
		hand_r += stride_weight * Vector3(0.19, -0.05 + 0.11 * sin(gait * TAU - 0.92), sin(gait * TAU) * 0.32)
		hand_l += stride_weight * Vector3(0, 0, -sin(gait * TAU) * 0.2)
	elif t < SWING_END:
		var s := fposmod(t - WALK_END, SWING)
		var up := Vector3(2.36, 3.73, -0.38)
		var hit := Vector3(-0.3, 1.0, -2.9)
		if s < 0.90:
			# 긴 준비: 쇠공을 뒤로 크게 끌어올리고 몸을 비튼다.
			var k := smoothstep(0.0, 0.88, s)
			hand_r = hand_r.lerp(up, k)
			torso_yaw = lerpf(0.0, -0.6, k)
			torso_lean = lerpf(0.0, 0.1, k)
			lurch = lerpf(0.0, -0.15, k)
			_impact_seen = false
		elif s < 1.12:
			var k := ease((s - 0.90) / 0.22, 1.85)
			hand_r = up.lerp(hit, k) + Vector3(0.66, 0.18, -0.72) * sin(k * PI)
			var drive := smoothstep(0.0, 0.91, (s - 0.90) / 0.22)
			torso_yaw = lerpf(-0.6, 0.5, drive)
			torso_lean = lerpf(0.1, -0.16, drive)
			lurch = lerpf(-0.15, 0.3, drive)
		elif s < 1.26:
			# 히트스톱: 맞은 자세로 잠깐 멈춘다.
			hand_r = hit
			torso_yaw = 0.5
			torso_lean = -0.16
			lurch = 0.3
			if not _impact_seen:
				_impact(_model.to_global(Vector3(-0.4, 0.05, -3.4)), 0.75)
				_impact_seen = true
				_dip = 0.14
		else:
			# 반동으로 살짝 밀렸다가 천천히 돌아온다.
			var k := (s - 1.26) / (SWING - 1.26)
			var back := sin(minf(k * 3.0, 1.0) * PI) * 0.12
			hand_r = hit.lerp(hand_r, ease(k, 0.6))
			torso_yaw = lerpf(0.5, 0.0, ease(k, 0.6))
			torso_lean = lerpf(-0.16, 0.0, ease(k, 0.6)) + back * 0.3
			lurch = lerpf(0.3, 0.0, ease(k, 0.6)) - back
		hand_l = hand_l + Vector3(-0.25, -0.3, 0.35)
	else:
		var up_r := Vector3(1.3, 4.7, -2.3)
		var down_l := Vector3(-2.3, 0.2, -2.3)
		var s := clampf(site, 0.0, 1.0)
		hand_r = hand_r.lerp(up_r, s)
		hand_l = hand_l.lerp(down_l, s)
		torso_lean = lerpf(0.0, 0.1, s) + 0.21 * brace
		if t >= DEPLOY_END and t < DROP_END:
			ball_mode = "chain"
			var d := fposmod(t - DEPLOY_END, DROP)
			var floor_y := 0.7
			if d < 0.5:
				drop_ball_y = -1.0
				_impact_seen = false
			elif d < 0.85:
				var k := (d - 0.5) / 0.35
				drop_ball_y = lerpf(_hang_local(), floor_y, k * k)
			elif d < 1.5:
				drop_ball_y = floor_y
				if not _impact_seen:
					_impact(Vector3(_last_anchor.x, _model.global_position.y + 0.05, _last_anchor.z), 1.0)
					_impact_seen = true
					_dip = 0.16
			else:
				var k := ease((d - 1.5) / (DROP - 1.5), 0.6)
				drop_ball_y = lerpf(floor_y, _hang_local(), k)
	# ── 몸통: 높이·꺼짐·흔들림 ──
	_dip = move_toward(_dip, 0.0, dt * 0.45)
	_roll_lag = lerpf(_roll_lag, roll, minf(1.0, dt * 4.0))
	var bob := 0.0
	if walking: bob = -0.03 * absf(sin(gait * TAU))
	_body.position = Vector3(_body_rest.x, lerpf(BODY_MOVE, BODY_SITE, site) + bob - _dip, _body_rest.z - lurch * 0.4)
	_body.rotation = Vector3(lerpf(0.0, -0.05, clampf(site, 0.0, 1.0)) + _dip * 0.3, 0, roll * 2.5)
	# Solve after shifting the chassis, keeping all planted feet in world space.
	for i in _legs.size():
		var leg := _legs[i]
		var pole := Vector3(1.0 if leg.right else -1.0, 1.1, 0)
		_ik(leg.thigh, leg.knee, THIGH, SHIN, targets[i], _model.global_basis * pole)
		(leg.foot as Node3D).global_basis = _model.global_basis
	# 상반신은 몸통보다 한 박자 늦게 따라온다.
	_torso.position = _torso_rest + SITE_TORSO_SHIFT * clampf(site, 0.0, 1.0)
	_torso.rotation = Vector3(torso_lean + _dip * 0.4, torso_yaw, -_roll_lag * 3.0)
	if _driver != null:
		_driver.rotation = Vector3(-0.46 * _dip - 0.028 * sin(t * 3.0), -torso_yaw * 0.09, -roll * 0.58)
	var reach := FOREARM_R
	if _drum != null:
		reach += STAGE_TRAVEL * 2.0 * slide
		_outer.position.z = -FOREARM_R - STAGE_TRAVEL * slide
		_inner.position.z = -reach
		_outer.visible = slide > 0.001
		_inner.visible = _outer.visible
		_arm_r.hand.position.z = -reach
		# Aim at the pulley so chassis recoil does not drag the ball across the ground.
		reach += PULLEY * slide
		hand_r = hand_r.lerp(Vector3(1.22, 4.72, -3.88), slide)
	_ik(_arm_r.upper, _arm_r.fore, UPPER_ARM, reach, _model.to_global(hand_r), _model.global_basis * Vector3(1, -0.4, 0.8))
	_ik(_arm_l.upper, _arm_l.fore, UPPER_ARM, FOREARM_L, _model.to_global(hand_l), _model.global_basis * Vector3(-1, -0.4, 0.8))
	var hand := _arm_r.hand as Node3D
	var anchor := hand.global_position + (-hand.global_basis.z) * PULLEY
	_last_anchor = anchor
	var ball_pos: Vector3
	if ball_mode == "fist":
		var release := smoothstep(0.0, 0.48, extension) if deploy_k >= 0.0 and _drum != null else 0.0
		var line := (-hand.global_basis.z).normalized().slerp(Vector3.DOWN, release)
		ball_pos = anchor + line * lerpf(0.95, 1.2, release)
	else:
		var hang := anchor.y - 1.2
		var y := hang if drop_ball_y < 0.0 else minf(hang, _model.to_global(Vector3(0, drop_ball_y, 0)).y)
		ball_pos = Vector3(anchor.x, y, anchor.z)
	_place_ball(anchor, ball_pos)
	_update_rings(dt)
	_prev_t = t

# 내려앉을 때 목표보다 조금 더 내려갔다가 튕겨 올라온다.
func _settle(k: float) -> float:
	if k < 0.55: return smoothstep(0.0, 1.0, k / 0.55) * 1.18
	var r := (k - 0.55) / 0.45
	return 1.18 - 0.18 * (1.0 - pow(1.0 - r, 3)) + sin(r * PI * 2.0) * 0.04 * (1.0 - r)

func _hang_local() -> float:
	var hand := _arm_r.hand as Node3D
	if _drum != null:
		return _model.to_local(_last_anchor).y - 1.2
	return _model.to_local(hand.global_position).y - 1.6

func _place_ball(anchor: Vector3, ball_pos: Vector3) -> void:
	_ball.global_position = ball_pos
	var up := anchor - ball_pos
	if up.length() > 0.01:
		var y := up.normalized()
		var x := y.cross(Vector3.FORWARD if absf(y.dot(Vector3.FORWARD)) < 0.9 else Vector3.RIGHT).normalized()
		_ball.global_basis = Basis(x, y, x.cross(y))
	# The lifting eye reaches the wrist in fist mode. Keep the chain inside the winch.
	var start := ball_pos + up.normalized() * 1.04
	var length := up.length() - 1.04
	if _drum != null:
		_drum.rotation.x = -maxf(0.0, length) / 0.335
	var count := clampi(roundi(length / 0.245), 1, _links.size()) if length > 0.03 else 0
	for i in _links.size():
		var link := _links[i]
		link.visible = i < count
		if i >= count: continue
		var f := (i + 0.5) / count
		var dir := up.normalized()
		link.global_position = start.lerp(anchor, f)
		var side := dir.cross(Vector3.RIGHT)
		if side.length_squared() < 0.01: side = dir.cross(Vector3.FORWARD)
		side = side.normalized()
		var basis := Basis(dir.cross(side), dir, side)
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
	lower.look_at(start + dir * distance, bend)

func _stomp(point: Vector3, strength: float) -> void:
	var puff := _puffs[_puff_index]
	_puff_index = (_puff_index + 1) % _puffs.size()
	puff.global_position = point + Vector3(0, 0.1, 0)
	puff.amount = int(10 * strength) + 4
	puff.restart()

func _impact(point: Vector3, strength: float) -> void:
	for i in 3:
		_stomp(point + Vector3(randf_range(-0.6, 0.6), 0, randf_range(-0.6, 0.6)), 1.4 * strength)
	_debris.global_position = point + Vector3(0, 0.2, 0)
	_debris.restart()
	_sparks.global_position = point + Vector3(0, 0.4, 0)
	_sparks.restart()
	_ring_age = 0.0
	for ring in _rings:
		ring.global_position = point + Vector3(0, 0.03, 0)
		ring.set_meta("strength", strength)

func _update_rings(dt: float) -> void:
	_ring_age += dt
	for i in _rings.size():
		var ring := _rings[i]
		var age := _ring_age - i * 0.08
		var visible := age >= 0.0 and age < 0.6
		ring.visible = visible
		if not visible: continue
		var k := age / 0.6
		var r := lerpf(0.5, 3.0 * float(ring.get_meta("strength", 1.0)), ease(k, 0.4))
		ring.scale = Vector3(r, 0.02, r)
		(ring.material_override as StandardMaterial3D).albedo_color.a = (1.0 - k) * 0.8

func _particles(amount: int, lifetime: float, color: Color, radius: float, v_min: float, v_max: float, boxes := false) -> CPUParticles3D:
	var p := CPUParticles3D.new()
	p.one_shot = true
	p.emitting = false
	p.amount = amount
	p.lifetime = lifetime
	p.explosiveness = 1.0
	p.local_coords = false
	p.initial_velocity_min = v_min
	p.initial_velocity_max = v_max
	p.damping_min = 1.5
	p.damping_max = 2.5
	p.scale_amount_min = 0.6
	p.scale_amount_max = 1.3
	var ramp := Gradient.new()
	ramp.set_color(0, color)
	ramp.set_color(1, Color(color.r, color.g, color.b, 0.0))
	p.color_ramp = ramp
	var material := StandardMaterial3D.new()
	material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	material.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	material.vertex_color_use_as_albedo = true
	if boxes:
		var b := BoxMesh.new()
		b.size = Vector3.ONE * radius * 2.0
		b.material = material
		p.mesh = b
		p.damping_min = 0.0
		p.damping_max = 0.3
	else:
		var mesh := QuadMesh.new()
		mesh.size = Vector2.ONE * radius * 3.0
		material.billboard_mode = BaseMaterial3D.BILLBOARD_ENABLED
		material.billboard_keep_scale = true
		var falloff := GradientTexture2D.new()
		falloff.fill = GradientTexture2D.FILL_RADIAL
		falloff.fill_from = Vector2(0.5, 0.5)
		falloff.fill_to = Vector2(1.0, 0.5)
		falloff.gradient = Gradient.new()
		falloff.gradient.colors = PackedColorArray([Color.WHITE, Color(1, 1, 1, 0)])
		material.albedo_texture = falloff
		mesh.material = material
		p.mesh = mesh
		var curve := Curve.new()
		curve.add_point(Vector2(0, 0.5))
		curve.add_point(Vector2(1, 1.6))
		p.scale_amount_curve = curve
	return p

func _add_shadow() -> void:
	var shadow := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(6.0, 6.0)
	var material := ShaderMaterial.new()
	material.shader = preload("res://visuals/ContactShadow.gdshader")
	material.set_shader_parameter("round_base", true)
	material.set_shader_parameter("strength", 0.7)
	material.set_shader_parameter("shadow_color", Color("182333"))
	plane.material = material
	shadow.mesh = plane
	shadow.position = Vector3(0, 0.02, -0.2)
	shadow.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_model.add_child(shadow)
