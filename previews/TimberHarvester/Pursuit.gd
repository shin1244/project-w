extends Node3D

# F6: mobile pursuit of a moving test drum. No combat or gathering commands.
const Motion := preload("res://previews/TimberHarvester/MobileSaw.gd")
const PERIOD := 8.0
const RADIUS := 0.9
const SPEED := 2.16
var motion: Motion
var dummy := Node3D.new()
var chips: Array[MeshInstance3D] = []
var clock := 0.0
var capture := ""
var frame := 0
var cutting := 0
var top := false
var engine_view := false

func _ready() -> void:
	$Site.queue_free()
	$Mobile.transform = Transform3D.IDENTITY
	motion = Motion.new($Mobile)
	add_child(dummy)
	_build_drum()
	var hot := StandardMaterial3D.new()
	hot.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	hot.albedo_color = Color("ffbc42")
	hot.emission_enabled = true
	hot.emission = Color("ff7b16")
	hot.emission_energy_multiplier = 2.4
	var fleck := BoxMesh.new()
	fleck.size = Vector3(0.034, 0.034, 0.175)
	fleck.material = hot
	for i in 24:
		var spark := _mesh(self, fleck, Vector3.ZERO)
		spark.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		chips.append(spark)
	var seam := BoxMesh.new()
	seam.size = Vector3(28, 0.01, 0.039)
	seam.material = _paint("303a40")
	for i in range(-5, 16):
		_mesh(self, seam, Vector3(0, 0, i * 2.88))
		for side in [-1,1]:
			_box(self, Vector3(side * 3.65,0,i * 2.88),Vector3(.14,.022,1.18),"b29964")
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--capture="):
			capture = arg.trim_prefix("--capture=")
			DirAccess.make_dir_recursive_absolute(capture)
		if arg == "--engine": engine_view = true
		if arg == "--top":
			top = true
	$Camera.size = 8.2 if top else 7.45
	get_viewport().msaa_3d = Viewport.MSAA_2X

func _process(delta: float) -> void:
	var dt := minf(delta, 0.05)
	clock += dt
	var t := fposmod(clock, PERIOD)
	var distance := t * SPEED
	$Mobile.position.z = distance
	motion.walk(SPEED * dt)
	var near := smoothstep(0.05,2.0,t) - smoothstep(2.0,4.08,t)
	var far := smoothstep(4.08,5.64,t) - smoothstep(5.64,7.96,t)
	var reach := 6.87 - 2.22 * near - 1.88 * far + 1.05 * pow(cos(PI*t/PERIOD), 32)
	var yaw := 0.41 * sin(TAU*t/PERIOD - 1.33)
	dummy.position = Vector3(sin(yaw)*reach,0,distance + cos(yaw)*reach)
	motion.track(dt, dummy.global_position + Vector3.UP * 1.19, RADIUS, true)
	$Mobile/Engine.load_factor = motion.rpm / 162.0
	_sparks()
	var focus := Vector3(dummy.position.x * .36, 1.4, distance + 2.88)
	var camera := $Camera as Camera3D
	camera.position = focus + (Vector3(-8,16,2) if top else Vector3(-11,6.25,3.1))
	if engine_view:
		focus = $Mobile/Chassis/Turntable/PowerPack.global_position + Vector3.UP*.96
		camera.size = 3.95
		camera.position = focus + motion.turret.global_basis * Vector3(5,6,-9)
	camera.look_at(focus)
	if capture.is_empty(): return
	if motion.contact: cutting += 1
	await RenderingServer.frame_post_draw
	var image := get_viewport().get_texture().get_image()
	if image.save_jpg(capture.path_join("%04d.jpg" % frame), .96) != OK:
		get_tree().quit(1)
	frame += 1
	if clock >= PERIOD - .0001:
		set_process(false)
		print("Contact frames ", cutting, " / ", frame)
		get_tree().quit()

func _sparks() -> void:
	for i in chips.size():
		var spark := chips[i]
		spark.visible = motion.contact
		if not spark.visible: continue
		var life := fposmod(clock*4.3+i*.619,1.0)
		var dir := Vector3(sin(i*18.2)*.88,-.3+cos(i*8.0)*.72,-.65-absf(sin(i*2.2)))
		var start := motion.contact_point - motion.turret.global_basis.z*.075
		spark.position = start + motion.turret.global_basis*dir*life + Vector3.DOWN*life*life*.46
		spark.look_at(spark.position + motion.turret.global_basis*dir + Vector3.DOWN*life)
		spark.scale = Vector3.ONE*(1.0-.74*life)

func _paint(hex: String) -> StandardMaterial3D:
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(hex)
	mat.metallic = .54
	mat.roughness = .56
	return mat

func _mesh(parent: Node3D, mesh: Mesh, pos: Vector3) -> MeshInstance3D:
	var item := MeshInstance3D.new()
	item.mesh = mesh
	item.position = pos
	parent.add_child(item)
	return item

func _box(parent: Node3D, pos: Vector3, size: Vector3, hex: String) -> void:
	var box := BoxMesh.new()
	box.size = size
	box.material = _paint(hex)
	_mesh(parent,box,pos)

func _ring(y: float, radius: float, height: float, hex: String) -> void:
	var drum := CylinderMesh.new()
	drum.radial_segments = 24
	drum.top_radius = radius
	drum.bottom_radius = radius
	drum.height = height
	drum.material = _paint(hex)
	_mesh(dummy, drum, Vector3.UP*y)

func _build_drum() -> void:
	_ring(.23,.94,.38,"2b3036")
	_ring(.47,.97,.14,"656368")
	_ring(1.13,RADIUS,1.26,"ae3530")
	for y in [.62,1.61]:
		_ring(y,.929,.108,"302f35")
		_ring(y,.94,.048,"b38c54")
	_ring(1.81,.85,.14,"3e4145")
	_ring(1.9,.62,.09,"bf4434")
	_ring(1.98,.37,.12,"20232a")
	_ring(2.05,.24,.07,"a38457")
	for i in 8:
		var p := Vector3(.48,1.96,0).rotated(Vector3.UP,i*PI/4)
		_box(dummy,p,Vector3(.074,.063,.074),"c5ac83")
