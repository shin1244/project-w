extends Node3D

const DOZER := preload("res://previews/SteamDozer.glb")

# 평타 한 주기: 삽날을 들어 올렸다가(사슬 윈치) 내려찍으며 차체가 앞으로 쏠린다.
const CYCLE := 1.8
const WINDUP_END := 0.75
const SLAM_END := 0.87
const HOLD_END := 1.1
const LIFT := -0.3     # BladeRig 회전(라디안): 음수면 삽날 앞이 들림
const DIG := 0.05       # 내려찍은 뒤 땅을 파고드는 만큼
const LURCH := 0.25     # 내려찍을 때 차체가 앞(-X)으로 쏠리는 거리

var _dozers: Array[Dictionary] = []
var _time := 0.0
var _fixed_step := 0.0

func _ready() -> void:
	if Array(OS.get_cmdline_user_args()).any(func(a: String) -> bool: return a.begins_with("--capture")):
		_fixed_step = 1.0 / 15.0  # BattleStage 캡처와 같은 고정 프레임
	for side in [-1, 1]:
		var model := DOZER.instantiate() as Node3D
		add_child(model)
		model.scale = Vector3.ONE * 0.46
		model.position = Vector3(side * 4.7, 0.02, -36.45)
		model.rotation.y = 2.54 if side == -1 else 0.60
		var paint := Color("295ebb") if side == -1 else Color("c52e27")
		for mesh in model.find_children("*", "MeshInstance3D"):
			for index in mesh.mesh.get_surface_count():
				var material := mesh.mesh.surface_get_material(index).duplicate() as StandardMaterial3D
				if material.resource_name == "team_enamel":
					material.albedo_color = paint
				material.metallic = minf(0.74, material.metallic)
				mesh.set_surface_override_material(index, material)
		_add_shadow(model)
		var body := model.find_child("Body", true, false) as Node3D
		var rig := model.find_child("BladeRig", true, false) as Node3D
		_dozers.append({
			"body": body, "rig": rig,
			"body_pos": body.position, "body_rot": body.rotation, "rig_rot": rig.rotation,
			"offset": 0.0 if side == -1 else 0.8, "slammed": false,
			"dust": _add_dust(model),
		})

func _process(delta: float) -> void:
	_time += _fixed_step if _fixed_step > 0.0 else delta
	for d in _dozers:
		var t := fposmod(_time + d.offset, CYCLE)
		var lift := 0.0
		var lurch := 0.0
		var pitch := 0.0
		if t < 0.15:
			pass
		elif t < WINDUP_END:
			var k := ease((t - 0.15) / (WINDUP_END - 0.15), 0.4)
			lift = LIFT * k
			lurch = -0.12 * k  # 들어 올리며 뒤로 살짝 물러남
			pitch = -0.03 * k  # 앞이 들림
		elif t < SLAM_END:
			var k := ease((t - WINDUP_END) / (SLAM_END - WINDUP_END), 2.4)
			lift = lerpf(LIFT, DIG, k)
			lurch = lerpf(-0.12, LURCH, k)
			pitch = lerpf(-0.03, 0.035, k)
		elif t < HOLD_END:
			lift = DIG
			lurch = LURCH
			pitch = 0.035
		else:
			var k := ease((t - HOLD_END) / (CYCLE - HOLD_END), 0.6)
			lift = lerpf(DIG, 0.0, k)
			lurch = lerpf(LURCH, 0.0, k)
			pitch = lerpf(0.035, 0.0, k)
		var rig := d.rig as Node3D
		var body := d.body as Node3D
		rig.rotation = d.rig_rot + Vector3(0, 0, lift)
		body.rotation = d.body_rot + Vector3(0, 0, pitch)
		body.position = d.body_pos + Vector3(-lurch, 0, 0)
		var slammed := t >= SLAM_END and t < HOLD_END
		if slammed and not d.slammed:
			(d.dust as CPUParticles3D).restart()
		d.slammed = slammed

# 삽날 앞에 낮게 퍼지는 흙먼지(위로 거의 뜨지 않음, MachineWeight와 같은 느낌).
func _add_dust(model: Node3D) -> CPUParticles3D:
	var dust := CPUParticles3D.new()
	dust.one_shot = true
	dust.emitting = false
	dust.amount = 26
	dust.lifetime = 0.9
	dust.explosiveness = 1.0
	dust.local_coords = false
	dust.emission_shape = CPUParticles3D.EMISSION_SHAPE_BOX
	dust.emission_box_extents = Vector3(0.3, 0.05, 2.2)
	dust.direction = Vector3(-1, 0.35, 0)
	dust.spread = 70.0
	dust.initial_velocity_min = 1.2
	dust.initial_velocity_max = 2.6
	dust.gravity = Vector3(0, -2.0, 0)
	dust.damping_min = 2.5
	dust.damping_max = 3.5
	dust.scale_amount_min = 0.6
	dust.scale_amount_max = 1.3
	var curve := Curve.new()
	curve.add_point(Vector2(0, 0.5))
	curve.add_point(Vector2(0.3, 1.0))
	curve.add_point(Vector2(1, 1.3))
	dust.scale_amount_curve = curve
	var ramp := Gradient.new()
	ramp.set_color(0, Color(0.55, 0.48, 0.39, 0.85))
	ramp.set_color(1, Color(0.55, 0.48, 0.39, 0.0))
	dust.color_ramp = ramp
	var mesh := SphereMesh.new()
	mesh.radius = 0.28
	mesh.height = 0.4
	mesh.radial_segments = 8
	mesh.rings = 4
	var material := StandardMaterial3D.new()
	material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	material.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	material.vertex_color_use_as_albedo = true
	mesh.material = material
	dust.mesh = mesh
	dust.position = Vector3(-4.7, 0.15, 0)
	model.add_child(dust)
	return dust

func _add_shadow(model: Node3D) -> void:
	var shadow := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(9.6, 5.9)
	var material := ShaderMaterial.new()
	material.shader = preload("res://visuals/ContactShadow.gdshader")
	material.set_shader_parameter("round_base", true)
	material.set_shader_parameter("strength", 0.74)
	material.set_shader_parameter("shadow_color", Color("182333"))
	plane.material = material
	shadow.mesh = plane
	shadow.position = Vector3(-0.35, 0.02, 0)
	shadow.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	model.add_child(shadow)
