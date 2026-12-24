extends "res://tools/models/build_town_hall.gd"
## 격납고 / Hangar. The three-by-two modelling grid scales to four-by-three in game.
const FRONT := -0.46
const BACK := 0.92
const EAVE := 1.09
const PANELS := 16
const SLATS := 4
const DRIVE_MESH := "res://buildings/meshes/BarracksDrive.res"
const SLAT_MESH := "res://buildings/meshes/BarracksSlat.res"
const STACK_TOP := Vector3(1.214, 2.87, 0.635)
var axle := Basis(Vector3.RIGHT, -PI / 2)

func _initialize() -> void:
	material("iron", Color("37383b"), 0.55, 0.5)
	material("plate", Color("697176"), 0.47, 0.54)
	material("steel", Color("626568"), 0.52, 0.5)
	material("rim", Color("a29d8e"), 0.51, 0.48)
	material("brass", Color("916747"), 0.51, 0.5)
	material("copper", Color("91482b"), 0.47, 0.52)
	material("gold", Color("b97f45"), 0.51, 0.48)
	material("soot", Color("171619"))
	material("timber", Color("644e41"))
	material("clinker", Color("603b2e"))
	material("lamp", Color("ff9a37"), 0.0, 0.5, 1.2)
	material("ember", Color("f5631c"), 0.0, 0.6, 0.65)
	material("banner", Color("376a94"))
	material("oxide", Color("924435"), 0.38, 0.62)
	material("firebox", Color("b83410"), 0.0, 0.64, 0.67)
	var patina := worn_metal()
	for key in ["oxide", "timber", "plate", "steel", "iron", "rim", "banner", "brass", "copper"]:
		var mat: StandardMaterial3D = materials[key]
		mat.uv1_triplanar = true
		mat.uv1_scale = Vector3.ONE * 0.94
		mat.albedo_texture = patina
	yard()
	barrel_vault()
	dispatch_bay()
	pressure_plant()
	service_gantry()
	save_barracks()
	quit()

# A single baked, tileable patina shared by the metal parts. Local triplanar
# coordinates keep the stains fixed to the surfaces as the building turns.
func worn_metal() -> ImageTexture:
	var noise := FastNoiseLite.new()
	noise.seed = 515
	noise.frequency = 0.042
	noise.fractal_octaves = 5
	var image := noise.get_seamless_image(128, 128)
	image.convert(Image.FORMAT_RGB8)
	for y in 128:
		for x in 128:
			var v := image.get_pixel(x, y).r
			var tint := Color("a09a92").lerp(Color.WHITE, smoothstep(0.05, 0.5, v))
			image.set_pixel(x, y, tint.lerp(Color("b66037"), smoothstep(0.775, 0.955, v)))
	image.generate_mipmaps()
	return ImageTexture.create_from_image(image)

func yard() -> void:
	# An open rail apron with cast iron outriggers under the machinery.
	box("iron", Vector3(0, 0.04, 0.16), Vector3(2.97, 0.08, 1.64))
	box("steel", Vector3(0, 0.085, 0.16), Vector3(2.92, 0.04, 1.60))
	box("iron", Vector3(0, 0.045, -0.67), Vector3(1.62, 0.09, 0.66))
	for i in 5:
		box("timber", Vector3(0, 0.098, -0.934+i*0.126), Vector3(1.55, 0.034, 0.117))
	for side in [-1, 1]:
		var x: float = side * 0.475
		box("iron", Vector3(x, 0.131, -0.425), Vector3(0.124, 0.038, 1.142))
		box("rim", Vector3(x, 0.157, -0.425), Vector3(0.06, 0.023, 1.142))
		for z in [-0.913, -0.68]:
			box("brass", Vector3(x, 0.128, z), Vector3(0.20, 0.03, 0.06))
		box("steel", Vector3(side*0.745, 0.13, -0.77), Vector3(0.11, 0.08, 0.46))

# Elliptical vault with standing seams and straps following the roof curvature.
func arch_point(i: int, z: float, lift: float) -> Vector3:
	var a := PI * i / PANELS
	return Vector3((1.02+lift)*cos(a), EAVE+(0.79+lift)*sin(a), z)

func strap(key: String, z: float, width: float, lift: float) -> void:
	for i in PANELS:
		var a := arch_point(i, z, lift)
		var b := arch_point(i+1, z, lift)
		beam(key, a, b, 0.044, width)

func barrel_vault() -> void:
	box("clinker", Vector3(0, .58, .45), Vector3(2.02, 1.0, .94))
	for i in PANELS:
		var a := arch_point(i, FRONT, 0)
		var b := arch_point(i+1, FRONT, 0)
		var offset := Vector3.BACK*(BACK-FRONT)
		quad("plate" if i % 4 != 1 else "steel", a, b, b+offset, a+offset)
		triangle("steel", Vector3(0, EAVE, FRONT), b, a)
		triangle("iron", Vector3(0, EAVE, BACK), a+offset, b+offset)
		if i > 0:
			beam("steel", a, a+offset, 0.029, 0.029)
	for z in [FRONT, BACK]:
		strap("iron", z, 0.106, 0.03)
		strap("rim", z, 0.036, 0.058)
		for i in range(1, PANELS, 2):
			cylinder("brass", arch_point(i, z, 0.078), 0.026, 0.032, 0.027, Basis(Vector3.BACK, PI*i/PANELS-PI/2), 6)
	for z in [-0.202, 0.662]:
		strap("iron", z, 0.162, 0.016)
		strap("banner", z, 0.112, 0.044)
	roof_monitor()
	for side in [-1, 1]:
		box("iron", Vector3(side*0.92, 0.585, 0.23), Vector3(0.226, 1.03, 1.43))
		for z in [FRONT, 0.23, BACK]:
			box("steel", Vector3(side*1.024, 0.592, z), Vector3(0.078, 1.052, 0.095))

# A raised clerestory above the heat pit. The dark ridge splits the two banks
# of amber glass so the roof is readable even with the shutter closed.
func roof_monitor() -> void:
	box("iron", Vector3(0, 1.799, 0.23), Vector3(1.33, 0.22, 0.59))
	box("firebox", Vector3(0, 1.963, 0.23), Vector3(1.215, 0.136, 0.495))
	for side in [-1, 1]:
		var slope := Basis(Vector3.RIGHT, side*0.47)
		var center := Vector3(0, 2.072, 0.23+side*0.135)
		box("firebox", center, Vector3(1.17, 0.049, 0.313), slope)
		box("ember", center+slope.y*0.017, Vector3(1.16, 0.024, 0.188), slope)
		box("iron", center+slope.y*0.034, Vector3(1.23, 0.034, 0.028), slope)
		for i in range(-4,5):
			box("iron", center+Vector3(i*0.149,0.019,0), Vector3(0.039, 0.084, 0.337), slope)
		box("iron", Vector3(0, 2.0, 0.23+side*0.27), Vector3(1.32,0.066,0.066))
		box("iron", Vector3(0, 1.896, 0.23+side*0.27), Vector3(1.32,0.061,0.076))
		for i in range(-2, 3):
			box("steel", Vector3(0.292*i, 1.966, 0.23+side*0.26), Vector3(0.048,0.138,0.044))
		box("oxide", Vector3(side*0.616,1.969,0.23), Vector3(0.09,0.22,0.54))
	# A steam header along the near sill returns condensate to the boiler.
	cylinder("copper", Vector3(0,1.943,-0.092),0.046,0.046,1.42,Basis(Vector3.BACK, PI/2),10)
	for side in [-1,1]:
		cylinder("brass",Vector3(side*0.551,1.943,-0.092),0.066,0.066,0.062,Basis(Vector3.BACK, PI/2),10)
		sphere("copper",Vector3(side*0.694,1.943,-0.092),0.055)
		cylinder("copper",Vector3(side*0.694,1.753,-0.092),0.046,0.046,0.38,Basis.IDENTITY,10)
	box("steel", Vector3(0,2.155,0.23), Vector3(1.35, 0.069, 0.094))
	for x in [-0.59,0.59]:
		for z in [-0.05,0.51]:
			beam("iron", Vector3(x,2.03,z), Vector3(x*1.48,1.467,z), 0.072,0.064)

func stack_house() -> void:
	var base := Vector3(STACK_TOP.x, 1.029, STACK_TOP.z)
	cylinder("iron", base, 0.168, 0.235, 1.223)
	# Tapered main flue with an iron flare and soot-lined opening.
	cylinder("steel", STACK_TOP-Vector3.UP*0.703, 0.131, 0.188, 1.335)
	cylinder("oxide", STACK_TOP-Vector3.UP*0.286, 0.144, 0.156, 0.25)
	for h in [0.17,0.41,0.747,1.17,1.385]:
		var radius: float = 0.158+h*0.037
		cylinder("iron", STACK_TOP-Vector3.UP*h, radius,radius,0.061)
	cylinder("iron", STACK_TOP-Vector3.UP*0.092, 0.188, 0.131, 0.169)
	cylinder("plate", STACK_TOP-Vector3.UP*0.018, 0.195, 0.195, 0.042)
	cylinder("soot", STACK_TOP+Vector3.UP*0.009, 0.154, 0.154, 0.018)
	# Narrower blow-off stack. Both pipes are clamped into the same steel frame.
	cylinder("iron", Vector3(1.3,1.72,0.282), 0.085,0.112,1.576)
	for y in [1.18,1.75,2.39,2.516]:
		cylinder("steel", Vector3(1.3,y,0.282), 0.118,0.121,0.051)
	cylinder("soot", Vector3(1.3,2.543,0.282),0.086,0.086,0.014)
	for y in [1.11,1.734]:
		box("iron", Vector3(1.241,y,0.483), Vector3(0.478,0.075,0.718))
	for z in [0.166,0.799]:
		for x in [1.063,1.421]:
			box("steel",Vector3(x,1.218,z),Vector3(0.056,1.095,0.056))
		beam("iron", Vector3(1.063,1.11,z), Vector3(1.421,1.737,z), 0.043,0.044)
		beam("iron", Vector3(1.421,1.11,z), Vector3(1.063,1.737,z), 0.043,0.044)
	for h in [1.826,1.939]:
		beam("iron", Vector3(1.466,h,0.137), Vector3(1.466,h,0.836), 0.031,0.031)
	for z in [0.14,0.472,0.826]:
		box("iron",Vector3(1.466,1.841,z),Vector3(0.031,0.23,0.031))
	# Stay cables carry the load into the vault and the outboard support.
	beam("iron", STACK_TOP-Vector3.UP*0.39, Vector3(0.38,1.89,0.915), 0.024,0.024)
	beam("iron", STACK_TOP-Vector3.UP*0.39, Vector3(1.003,1.265,-0.455), 0.024,0.024)

# A narrow service crane over the receiver, held by a pair of diagonal ties.
func service_gantry() -> void:
	var pivot := Vector3(-1.237, 1.715, 0.575)
	var tip := Vector3(-1.237, 2.084, -0.722)
	var mast := pivot+Vector3.UP*0.748
	cylinder("iron", pivot, 0.14,0.158,0.296)
	box("steel", pivot+Vector3(0,-0.053,0.095), Vector3(0.384,0.095,0.488))
	beam("iron",pivot+Vector3(0,-0.357,0.157),pivot+Vector3(0,-0.058,0.29),0.109,0.104)
	for dx in [-0.106,0.106]:
		var offset: Vector3 = Vector3.RIGHT*dx
		beam("steel",pivot+offset,tip+offset,0.086,0.074)
		beam("iron",pivot+offset,mast+offset,0.074,0.085)
		beam("iron",pivot+offset+Vector3.BACK*0.265,mast+offset,0.06,0.062)
		beam("iron",mast+offset,tip+offset,0.026,0.026)
		beam("iron",pivot+offset+Vector3.DOWN*0.27,pivot.lerp(tip,0.41)+offset,0.072,0.062)
	for i in 5:
		var p := pivot.lerp(tip, i*0.2)
		var q := pivot.lerp(tip, (i+1)*0.2)
		var step := Vector3.RIGHT*(0.094 if i%2 == 0 else -0.094)
		beam("iron",p+step,q-step,0.045,0.045)
	for hub in [pivot, mast, tip]:
		cylinder("iron", hub, 0.112,0.112,0.318,Basis(Vector3.BACK, PI/2))
		cylinder("brass", hub, 0.069,0.069,0.36,Basis(Vector3.BACK, PI/2))
	var block := tip-Vector3.UP*0.892
	for dx in [-0.042,0.042]:
		beam("soot",tip+Vector3.RIGHT*dx,block+Vector3.RIGHT*dx,0.024,0.024)
	box("oxide",block,Vector3(0.143,0.14,0.124))
	var start := block
	for delta in [Vector3(0,-0.153,0),Vector3(0.08,-0.05,0),Vector3(0.076,0.08,0)]:
		beam("steel",start,start+delta,0.05,0.05)
		start+=delta


func dispatch_bay() -> void:
	box("soot", Vector3(0, 0.624, -0.03), Vector3(1.65, 1.046, 0.038))
	# The threshold hides the glowing inspection pit when the shutter is down.
	box("soot", Vector3(0, 0.131, -0.295), Vector3(0.769, 0.047, 0.37))
	for i in 6:
		box("ember", Vector3((i-2.5)*0.116, 0.158, -0.309), Vector3(0.065, 0.012, 0.253))
	for side in [-1, 1]:
		var x: float = side*0.91
		# Recessed furnace windows visible behind the raised shutter.
		box("iron", Vector3(side*0.43, 0.6, -0.06), Vector3(0.5, 0.76, 0.08))
		for i in 3:
			box("ember", Vector3(side*0.43+(i-1)*0.114, 0.65, -0.11), Vector3(0.067, 0.39, 0.036))
		box("steel", Vector3(x, 0.665, -0.465), Vector3(0.25, 1.155, 0.25))
		for y in [0.213, 1.021]:
			box("iron", Vector3(x, y, -0.48), Vector3(0.306, 0.19, 0.29))
			box("banner", Vector3(x, y+0.03, -0.48), Vector3(0.317, 0.084, 0.303))
		box("brass", Vector3(side*0.772, 0.653, -0.542), Vector3(0.045, 0.994, 0.065))
		box("iron", Vector3(x, 0.848, -0.62), Vector3(0.176, 0.127, 0.124))
		box("lamp", Vector3(x, 0.848, -0.69), Vector3(0.116, 0.068, 0.045))
		beam("iron", Vector3(x, 0.279, -0.622), Vector3(x, 0.11, -0.801), 0.154, 0.118)
		# Cast-iron knee braces and paired transom windows above the dispatch door.
		beam("steel", Vector3(x, 0.60, -0.526), Vector3(side*1.204, 0.147, -0.638), 0.073, 0.095)
		for i in 4:
			var height := 0.214 - i*0.036
			var pane := Vector3(side*(0.30+0.099*i), 1.40+height*0.5, -0.496)
			box("iron", pane, Vector3(0.104, height+0.052, 0.093))
			box("ember", pane+Vector3.FORWARD*0.052, Vector3(0.064, height, 0.023))
		beam("iron", Vector3(side*0.695, 1.43, -0.557), Vector3(side*0.135, 1.736, -0.557), 0.046, 0.059)
	# Drum, drive bearings and pressure dial.
	cylinder("iron", Vector3(0, 1.237, -0.507), 0.146, 0.146, 1.97, Basis(Vector3.BACK, PI/2))
	for x in [-0.86, -0.68, 0.68, 0.86]:
		cylinder("brass", Vector3(x, 1.237, -0.507), 0.16, 0.16, 0.064, Basis(Vector3.BACK, PI/2))
	cylinder("iron", Vector3(0, 1.49, -0.54), 0.244, 0.26, 0.156, axle, 20)
	cylinder("brass", Vector3(0, 1.49, -0.634), 0.224, 0.235, 0.065, axle, 20)
	cylinder("rim", Vector3(0, 1.49, -0.672), 0.188, 0.188, 0.023, axle, 20)
	for i in 7:
		var angle := -1.47 + i*0.49
		box("iron", Vector3(sin(angle)*0.144, 1.49+cos(angle)*0.144, -0.69), Vector3(0.022, 0.054, 0.016), Basis(Vector3.BACK, -angle))
	beam("clinker", Vector3(0, 1.45, -0.71), Vector3(-0.111, 1.572, -0.71), 0.029, 0.024)
	cylinder("iron", Vector3(0, 1.45, -0.71), 0.037, 0.037, 0.044, axle, 8)

func pressure_plant() -> void:
	# An exposed flywheel on the left, a vertical receiver on the right.
	for side in [-1, 1]:
		var x: float = side*1.245
		box("iron", Vector3(x, 0.241, 0.142), Vector3(0.45, 0.284, 1.448))
		box("steel", Vector3(x, 0.36, 0.142), Vector3(0.458, 0.047, 1.458))
		for z in [-0.431, 0.7]:
			box("steel", Vector3(x, 0.25, z), Vector3(0.49, 0.296, 0.113))
	# Longitudinal drive shaft housing and countershaft.
	cylinder("steel", Vector3(1.23, 0.691, 0.103), 0.258, 0.258, 0.922, axle)
	for z in [-0.296, 0.004, 0.474]:
		cylinder("iron", Vector3(1.23, 0.691, z), 0.269, 0.269, 0.061, axle)
	cylinder("copper", Vector3(1.23, 0.691, -0.418), 0.113, 0.141, 0.163, axle)
	stack_house()
	# Copper elbows return steam from the drum to the two sides.
	for side in [-1, 1]:
		var x: float = side*1.22
		var y := 1.436 if side < 0 else 1.24
		var z := -0.101
		cylinder("copper", Vector3(x, 1.026, z), 0.061, 0.061, (y-1.026)*2)
		sphere("copper", Vector3(x, y, z), 0.071)
		beam("copper", Vector3(x, y, z), Vector3(side*0.79, y, z), 0.11, 0.11)
		cylinder("brass", Vector3(x, y-0.126, z), 0.086, 0.086, 0.067)
		cylinder("brass", Vector3(side*1.067, y, z), 0.087, 0.087, 0.052, Basis(Vector3.BACK, PI/2))
	var tank := Vector3(-1.247, 0.77, -0.078)
	cylinder("oxide", tank, 0.222, 0.222, 0.779)
	sphere("copper", tank+Vector3.UP*0.388, 0.221, 0.62)
	for h in [-0.277, 0.235, 0.379]:
		cylinder("iron", tank+Vector3.UP*h, 0.239, 0.239, 0.065)
	cylinder("steel", Vector3(-1.234, 0.891, 0.576), 0.202, 0.203, 1.126)
	for h in [0.544, 1.119, 1.432]:
		cylinder("iron", Vector3(-1.234, h, 0.576), 0.222, 0.222, 0.073)
	cylinder("brass", Vector3(-1.234, 1.524, 0.576), 0.114, 0.13, 0.124)
	cylinder("soot", Vector3(-1.234, 1.593, 0.576), 0.081, 0.081, 0.02)

func slat_mesh() -> ArrayMesh:
	var saved := surfaces
	surfaces = {}
	for key in ["steel", "iron", "brass"]:
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		st.set_material(materials[key])
		surfaces[key] = st
	box("iron", Vector3.ZERO, Vector3(1.544, 0.237, 0.06))
	box("steel", Vector3(0, 0, -0.035), Vector3(1.514, 0.205, 0.032))
	box("iron", Vector3(0, -0.065, -0.054), Vector3(1.50, 0.035, 0.029))
	box("iron", Vector3(0, 0, -0.054), Vector3(0.081, 0.231, 0.028))
	for side in [-1, 1]:
		var x: float = side*0.618
		box("iron", Vector3(x, 0, -0.054), Vector3(0.138, 0.222, 0.025))
		cylinder("brass", Vector3(x, 0, -0.072), 0.035, 0.041, 0.028, axle, 6)
	var mesh := ArrayMesh.new()
	for key in surfaces:
		surfaces[key].commit(mesh)
	surfaces = saved
	return mesh

func moving_parts(building: Node3D, visual: MeshInstance3D) -> void:
	var wheel := MeshInstance3D.new()
	wheel.set_script(load("res://visuals/SpinningPart.cs"))
	wheel.name = "DriveGear"
	assert(ResourceSaver.save(gear_mesh(0.258, 10), DRIVE_MESH, ResourceSaver.FLAG_COMPRESS) == OK)
	wheel.mesh = load(DRIVE_MESH)
	wheel.position = Vector3(1.224, 0.691, -0.523)
	wheel.basis = axle
	wheel.set("Speed", 1.55)
	visual.add_child(wheel)
	wheel.owner = building
	var exhaust := smoke("Smoke", STACK_TOP)
	# The server positions the building after it enters the tree. Avoid spawning
	# a pre-filled plume at the origin before the first snapshot arrives.
	exhaust.preprocess = 0.0
	exhaust.amount = 13
	exhaust.lifetime = 2.8
	exhaust.gravity = Vector3(0.39, 0.09, 0.19)
	exhaust.scale_amount_min = 0.28
	exhaust.scale_amount_max = 0.59
	visual.add_child(exhaust)
	exhaust.owner = building

	# Short pulses of low-pressure steam from the smaller blow-off stack.
	var steam := smoke("ReliefSteam", Vector3(1.3,2.565,0.282))
	steam.amount = 7
	steam.lifetime = 2.7
	steam.preprocess = 0.0
	steam.explosiveness = 0.89
	steam.direction = Vector3(0.58,1,-0.42)
	steam.gravity = Vector3(0.21,0.34,-0.09)
	steam.initial_velocity_min = 0.57
	steam.initial_velocity_max = 0.83
	steam.scale_amount_min = 0.26
	steam.scale_amount_max = 0.41
	steam.scale_amount_curve.set_point_value(0,0.26)
	steam.scale_amount_curve.add_point(Vector2(0.35,1.0))
	steam.color_ramp.colors = PackedColorArray([
		Color(0.89,0.85,0.76,0.76), Color(0.76,0.81,0.85,0.27), Color(0.66,0.72,0.79,0)])
	steam.color_ramp.offsets = PackedFloat32Array([0,0.17,0.43])
	visual.add_child(steam)
	steam.owner = building

	# Each slat retracts into the drum. Running this clip backwards closes the bay.
	var player := AnimationPlayer.new()
	player.name = "Shutter"
	visual.add_child(player)
	player.owner = building
	var clip := Animation.new()
	clip.length = 0.8
	assert(ResourceSaver.save(slat_mesh(), SLAT_MESH, ResourceSaver.FLAG_COMPRESS) == OK)
	var panel := load(SLAT_MESH)
	for i in SLATS:
		var leaf := MeshInstance3D.new()
		leaf.name = "Slat%d" % i
		leaf.mesh = panel
		leaf.position = Vector3(0, 0.291+i*0.237, -0.506+i*0.009)
		visual.add_child(leaf)
		leaf.owner = building
		var track := clip.add_track(Animation.TYPE_POSITION_3D)
		clip.track_set_path(track, NodePath(leaf.name))
		clip.position_track_insert_key(track, 0, leaf.position)
		clip.position_track_insert_key(track, clip.length*(SLATS-i)/SLATS, Vector3(0, 1.239, leaf.position.z))
	var library := AnimationLibrary.new()
	library.add_animation("open", clip)
	player.add_animation_library("", library)

func save_barracks() -> void:
	DirAccess.make_dir_recursive_absolute("res://buildings/meshes")
	var mesh := ArrayMesh.new()
	var triangles := 0
	for key: String in surfaces:
		var arrays: Array = surfaces[key].commit_to_arrays()
		if arrays[Mesh.ARRAY_VERTEX] == null or arrays[Mesh.ARRAY_VERTEX].is_empty(): continue
		triangles += arrays[Mesh.ARRAY_VERTEX].size() / 3
		surfaces[key].commit(mesh)
	var bounds := mesh.get_aabb()
	assert(bounds.position.x >= -1.501 and bounds.end.x <= 1.501, "Walker hangar exceeds 3-wide footprint")
	assert(bounds.position.z >= -1.001 and bounds.end.z <= 1.001, "Walker hangar exceeds 2-deep footprint")
	assert(bounds.position.y >= -.001, "Walker hangar extends below ground")
	assert(mesh.get_surface_count() <= 24 and triangles < 35000)
	assert(ResourceSaver.save(mesh, "res://buildings/meshes/Barracks.res", ResourceSaver.FLAG_COMPRESS) == OK)
	var barracks := Node3D.new()
	barracks.name = "Barracks"
	barracks.set_script(load("res://buildings/Building.cs"))
	barracks.set("BuildingType", 4)
	barracks.set("HealthBarHeight", bounds.end.y + 0.25)
	barracks.set_meta("footprint", Vector2i(3, 2))
	barracks.set_meta("front", "-Z")
	barracks.set_meta("role", "barracks")
	barracks.set_meta("tier", 1)
	var visual := MeshInstance3D.new()
	visual.name = "Visual"
	visual.mesh = load("res://buildings/meshes/Barracks.res")
	barracks.add_child(visual)
	visual.owner = barracks
	moving_parts(barracks, visual)
	var selection := Area3D.new()
	selection.name = "SelectionArea"
	selection.collision_layer = 8
	selection.collision_mask = 0
	selection.monitoring = false
	selection.monitorable = false
	barracks.add_child(selection)
	selection.owner = barracks
	var collision := CollisionShape3D.new()
	collision.name = "CollisionShape3D"
	collision.position.y = bounds.end.y * .5
	var shape := BoxShape3D.new()
	shape.size = Vector3(3, bounds.end.y, 2)
	collision.shape = shape
	selection.add_child(collision)
	collision.owner = barracks
	var entrance_marker := Marker3D.new()
	entrance_marker.name = "Entrance"
	entrance_marker.position = Vector3(0, 0, -1)
	barracks.add_child(entrance_marker)
	entrance_marker.owner = barracks
	apply_server_footprint(barracks)
	var scene := PackedScene.new()
	assert(scene.pack(barracks) == OK)
	assert(ResourceSaver.save(scene, "res://buildings/Barracks.tscn") == OK)
	print("PASS: Barracks footprint ", barracks.get_meta("footprint"), "; source bounds ", bounds, "; triangles ", triangles, "; material surfaces ", mesh.get_surface_count())
	barracks.free()
