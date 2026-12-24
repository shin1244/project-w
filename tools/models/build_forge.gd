extends "res://tools/models/build_supply.gd"
## 병기연구소 · Ordnance Lab. Source grid 3x2, scaled to the server's 4x3.
const SCENE := "res://buildings/Forge.tscn"
const MESH := "res://buildings/meshes/Forge.res"
const HAMMER_MESH := "res://buildings/meshes/ForgeHammer.res"
const HAMMER_REST := Vector3(-0.45, 0.285, -0.06)

const GEAR_MESH := "res://buildings/meshes/ForgeDrive.res"
const NEEDLE_MESH := "res://buildings/meshes/ForgeNeedle.res"
const BLOW_PERIOD := 1.5
const DIAL_CENTER := Vector3(-0.47, 1.82, 0.22)
var dial_tilt := Basis(Vector3.RIGHT, -0.53)
var front_basis := Basis(Vector3.RIGHT, -PI/2)

func _initialize() -> void:
	arsenal_materials()
	arsenal_yard()
	foundry_hall()
	test_bench()
	forge_floor()
	cupola()
	fittings()
	save_compact(SCENE, MESH, "Forge", 5, "forge", Vector2i(3, 2))
	add_moving_parts()
	quit()

func arsenal_materials() -> void:
	material("brick", Color("74443a"))
	material("brick_dark", Color("4f2e26"))
	material("soot", Color("1e2226"))
	material("cobble", Color("4f4c47"))
	material("iron", Color("373638"), 0.55, 0.45)
	material("iron_light", Color("726e66"), 0.42, 0.51)
	material("copper", Color("ae6035"), 0.45, 0.56)
	material("brass", Color("a88349"), 0.47, 0.51)
	material("wood", Color("5a4232"))
	material("paper", Color("bda372"))
	material("glass", Color("ffbd62"), 0.0, 0.4, 0.78)
	material("banner", Color("376a94"))
	material("ember", Color("f47730"), 0.0, 0.6, 0.84)
	material("fire", Color("ffc86a"), 0.0, 0.5, 0.85)

	material("gold", Color("dda14a"), 0.52, 0.48)
	var patina := worn_metal()
	for key in ["iron", "iron_light", "brass", "copper", "cobble", "banner", "brick_dark"]:
		var mat: StandardMaterial3D = materials[key]
		mat.uv1_triplanar = true
		mat.uv1_scale = Vector3.ONE * 1.15
		mat.albedo_texture = patina

# A single baked, tileable patina shared by the metal parts. Local triplanar
# coordinates keep the stains fixed to the surfaces as the building turns.
func worn_metal() -> ImageTexture:
	var noise := FastNoiseLite.new()
	noise.seed = 515
	noise.frequency = 0.034
	noise.fractal_octaves = 5
	var image := noise.get_seamless_image(128, 128)
	image.convert(Image.FORMAT_RGB8)
	for y in 128:
		for x in 128:
			var v := image.get_pixel(x, y).r
			var tint := Color("80756a").lerp(Color.WHITE, smoothstep(0.07, 0.48, v))
			image.set_pixel(x, y, tint.lerp(Color("ad582f"), smoothstep(0.77, 0.96, v)))
	image.generate_mipmaps()
	return ImageTexture.create_from_image(image)

func fittings() -> void:
	# Armoured sill, skid shoes and a pair of oil-fed slide rods.
	for side in [-1, 1]:
		var x: float = -0.45 + side * 0.75
		box("iron_light", Vector3(x, 0.094, -0.76), Vector3(0.34, 0.06, 0.38))
		box("copper", Vector3(x, 0.215, -0.76), Vector3(0.214, 0.054, 0.23))
		for dx in [-0.123, 0.123]:
			cylinder("brass", Vector3(x+dx, 0.134, -0.864), 0.034, 0.034, 0.044, Basis.IDENTITY, 6)
		var rod_x: float = x-side*0.13
		var incline := Basis(Vector3.RIGHT, 0.31)
		var pivot := Vector3(rod_x, 0.81, -0.544)
		cylinder("iron_light", pivot, 0.047, 0.047, 1.1, incline, 10)
		cylinder("copper", pivot-incline.y*0.22, 0.076, 0.076, 0.57, incline, 12)
		for h in [-0.46, 0.046, 0.48]:
			cylinder("brass", pivot+incline.y*h, 0.09, 0.09, 0.068, incline, 12)
		box("iron", Vector3(x, 1.36, -0.444), Vector3(0.41, 0.155, 0.194))
		cylinder("brass", Vector3(x, 1.36, -0.56), 0.081, 0.081, 0.063, front_basis, 10)
		cylinder("soot", Vector3(x, 1.36, -0.599), 0.044, 0.044, 0.025, front_basis, 6)
		# Hooded gas lights flanking the open bay.
		var lamp_x: float = -0.45+side*0.43
		box("iron", Vector3(lamp_x, 1.14, -0.453), Vector3(0.154, 0.19, 0.12))
		box("glass", Vector3(lamp_x, 1.14, -0.523), Vector3(0.092, 0.136, 0.04))
		box("brass", Vector3(lamp_x, 1.24, -0.484), Vector3(0.182, 0.047, 0.183))
	# Gear drive below the dial, supported on the right-hand strut.
	cylinder("iron", Vector3(-1.17, 0.81, -0.652), 0.157, 0.157, 0.27, front_basis)
	cylinder("copper", Vector3(-1.17, 0.81, -0.774), 0.194, 0.194, 0.043, front_basis)
	for i in range(4):
		box("iron_light", Vector3(-0.45, 0.145, -0.185-i*0.05), Vector3(0.84, 0.155-i*0.032, 0.065))
	# Furnace mantle: bolted ribs with a recessed chimney mouth.
	var stack := Vector3(1, 0, 0.35)
	for i in range(8):
		var axis := Basis(Vector3.UP, (i+0.5)*TAU/8)
		box("iron_light", stack+axis*Vector3(0, 2.1, 0.195), Vector3(0.04, 0.63, 0.046), axis)
		for y in [0.56, 1.247]:
			cylinder("brass", stack+axis*Vector3(0, y, 0.35), 0.041, 0.041, 0.057, axis*front_basis, 6)
	cylinder("iron_light", stack+Vector3.UP*1.83, 0.235, 0.31, 0.14, Basis.IDENTITY, 16)
	for z in [0.12, 0.56]:
		for h in [1.31, 1.69]:
			cylinder("brass", Vector3(1.38, h, z), 0.074, 0.074, 0.061)
	# Keep the front aisle clear. Only the edge of the stone slab is strapped.
	for x in [-1.35, 0.04, 1.35]:
		box("iron", Vector3(x, 0.051, -0.942), Vector3(0.195, 0.097, 0.116))
		cylinder("brass", Vector3(x, 0.111, -0.942), 0.036, 0.036, 0.03, Basis.IDENTITY, 6)

func arsenal_yard() -> void:
	box("iron", Vector3(0, 0.024, 0), Vector3(3.0, 0.048, 2.0))
	box("cobble", Vector3(0, 0.052, 0), Vector3(2.963, 0.016, 1.962))
	box("iron_light", Vector3(0, 0.046, -0.97), Vector3(2.96, 0.044, 0.06))
	box("soot", Vector3(-0.4, 0.062, -0.62), Vector3(1.1, 0.003, 0.4)) # Scorched in front of the bay.


func foundry_hall() -> void:
	var x0 := -1.45
	var x1 := 0.5
	var z0 := -0.35
	var z1 := 0.95
	var back := 0.25 # The bay is a recess down to here.
	var eave := 1.4
	var bay0 := -0.95
	var bay1 := 0.05
	var bay_top := 1.1
	var cx := (x0 + x1) * 0.5
	# Rear block, and the front built around an open bay.
	box("iron", Vector3(cx, (0.06 + eave) * 0.5, (back + z1) * 0.5), Vector3(x1 - x0, eave - 0.06, z1 - back))
	box("iron", Vector3((x0 + bay0) * 0.5, (0.06 + eave) * 0.5, (z0 + back) * 0.5), Vector3(bay0 - x0, eave - 0.06, back - z0))
	box("iron", Vector3((bay1 + x1) * 0.5, (0.06 + eave) * 0.5, (z0 + back) * 0.5), Vector3(x1 - bay1, eave - 0.06, back - z0))
	box("iron", Vector3((bay0 + bay1) * 0.5, (bay_top + eave) * 0.5, (z0 + back) * 0.5), Vector3(bay1 - bay0, eave - bay_top, back - z0))
	box("soot", Vector3((bay0 + bay1) * 0.5, bay_top + 0.005, (z0 + back) * 0.5), Vector3(bay1 - bay0, 0.01, back - z0)) # Recess ceiling.
	box("soot", Vector3(cx, eave - 0.1, z0 - 0.004), Vector3(x1 - x0, 0.2, 0.006))
	# Low brick plinth and rows of rivets on the armour cladding.
	box("brick", Vector3(cx, 0.15, (z0 + z1) * 0.5), Vector3(x1 - x0 + 0.02, 0.18, z1 - z0 + 0.02))
	for y in [0.45, 0.8, 1.15]:
		for x in [x0 + 0.1, x0 + 0.3, bay1 + 0.12, bay1 + 0.32]:
			sphere("iron_light", Vector3(x, y, z0 - 0.006), 0.032)
		for z in [-0.2, 0.15, 0.5, 0.85]:
			sphere("iron_light", Vector3(x0 - 0.006, y, z), 0.032)
	for x in [x0, bay0, bay1, x1]:
		box("brick_dark", Vector3(x, (0.06 + eave) * 0.5, z0 - 0.02), Vector3(0.1, eave - 0.06, 0.04))
	for z in [-0.05, 0.35, 0.7]:
		box("glass", Vector3(x0 - 0.008, 0.85, z), Vector3(0.008, 0.6, 0.2))
		cylinder("glass", Vector3(x0 - 0.008, 1.15, z), 0.1, 0.1, 0.008, Basis(Vector3.FORWARD, PI * 0.5), 10)
	box("iron", Vector3((bay0 + bay1) * 0.5, bay_top + 0.03, z0 - 0.04), Vector3(bay1 - bay0 + 0.1, 0.08, 0.06))
	for x in [bay0, bay1]:
		for y in [0.3, 0.6, 0.9]:
			sphere("iron_light", Vector3(x, y, z0 - 0.045), 0.032)
	box("brass", Vector3(-0.45, 1.24, -0.4), Vector3(1.09, 0.056, 0.087))
	for side in [-1, 1]:
		beam("iron_light", Vector3(-0.45+side*0.47, 0.78, -0.397), Vector3(-0.45+side*0.207, 1.104, -0.397), 0.08, 0.082)
	box("soot", Vector3(-0.45, 1.286, -0.43), Vector3(0.57, 0.141, 0.07))
	for i in range(-2, 3):
		box("glass", Vector3(-0.45+i*0.102, 1.29, -0.47), Vector3(0.058, 0.07, 0.034))
	# A smaller door on the right.
	box("iron", Vector3(0.28, 0.4, z0 - 0.02), Vector3(0.3, 0.68, 0.03))
	box("glass", Vector3(0.28, 0.6, z0 - 0.04), Vector3(0.18, 0.12, 0.006))

func test_bench() -> void:
	# Inclined armour coupon in a hydraulic test frame, readable from above.
	box("soot", Vector3(-0.47, 1.42, 0.27), Vector3(2.02, 0.1, 1.38))
	var tilt := dial_tilt
	var center := DIAL_CENTER
	for side in [-1, 1]:
		var x: float = -0.47 + side*0.75
		box("iron", Vector3(x, 1.81, 0.62), Vector3(0.17, 0.72, 0.2))
		box("iron_light", Vector3(x, 1.82, 0.22), Vector3(0.19, 0.16, 1.35), tilt)
		box("banner", Vector3(x, 1.88, 0.18), Vector3(0.127, 0.07, 1.29), tilt)
		for z in [-0.44, 0.44]:
			box("brass", Vector3(x, 1.82, 0.22)+tilt*Vector3(0, 0.04, z), Vector3(0.24, 0.16, 0.09), tilt)
		beam("iron_light", Vector3(x, 0.13, -0.76), Vector3(x, 1.4, -0.36), 0.12, 0.14)
		box("iron", Vector3(x, 0.14, -0.76), Vector3(0.26, 0.16, 0.29))
	box("iron", center, Vector3(1.45, 0.18, 1.24), tilt)
	for i in [-1, 0, 1]:
		box("iron_light", center+tilt*Vector3(0, 0.105, i*0.35), Vector3(1.2, 0.09, 0.31), tilt)
	# Three stepped brass lips and a dark rubber gasket frame the ivory face.
	for band in [["iron", 0.508, 0.19], ["copper", 0.495, 0.235], ["brass", 0.465, 0.26], ["soot", 0.389, 0.28], ["brass", 0.357, 0.30], ["paper", 0.325, 0.32]]:
		cylinder(band[0], center+tilt.y*band[2], band[1], band[1], 0.09, tilt, 32)
	for i in range(10):
		var angle := i*TAU/10
		var pin := center+tilt*Vector3(sin(angle)*0.428, 0.31, cos(angle)*0.428)
		cylinder("iron", pin, 0.033, 0.033, 0.038, tilt, 6)
	for i in range(-4, 5):
		var a := i*0.4
		var major := i%2==0
		var tick := Vector3(0.033, 0.024, 0.08 if major else 0.045)
		box("brick" if i<=-3 else "soot", center+tilt*Vector3(sin(a)*0.261, 0.37, cos(a)*0.261), tick, tilt*Basis(Vector3.UP, a))
	# A small inset maker's plate under the hub.
	box("brass", center+tilt*Vector3(0, 0.374, -0.192), Vector3(0.267, 0.025, 0.101), tilt)
	box("iron", center+tilt*Vector3(0, 0.39, -0.192), Vector3(0.203, 0.019, 0.057), tilt)
	cylinder("brass", center+tilt.y*0.415, 0.069, 0.069, 0.104, tilt, 16)
	cylinder("soot", center+tilt.y*0.474, 0.035, 0.035, 0.028, tilt, 8)
	for x in [-0.54, 0.54]:
		for z in [-0.423, 0.423]:
			cylinder("iron", center+tilt*Vector3(x, 0.155, z), 0.065, 0.065, 0.041, tilt, 10)
			cylinder("brass", center+tilt*Vector3(x, 0.186, z), 0.043, 0.043, 0.038, tilt, 6)
	# A hot test billet and cold plates waiting beside the furnace.
	for i in range(3):
		box("iron_light" if i==2 else "iron", Vector3(0.94, 0.113+i*0.105, -0.743), Vector3(0.64, 0.092, 0.31))
	for x in [0.72, 1.16]:
		box("wood", Vector3(x, 0.22, -0.743), Vector3(0.06, 0.34, 0.34))

func forge_floor() -> void:
	# In the bay: the glowing hearth on the back wall, the steam hammer frame over its anvil.
	box("ember", Vector3(-0.45, 0.42, 0.235), Vector3(0.7, 0.6, 0.02))
	box("fire", Vector3(-0.45, 0.28, 0.22), Vector3(0.45, 0.2, 0.02))
	box("iron", Vector3(-0.45, 0.13, -0.05), Vector3(0.36, 0.14, 0.24))
	box("iron_light", Vector3(-0.45, 0.22, -0.05), Vector3(0.3, 0.04, 0.2)) # Anvil face.
	box("ember", Vector3(-0.45, 0.255, -0.06), Vector3(0.16, 0.03, 0.06)) # The billet being struck.
	for x in [-0.78, -0.12]:
		box("iron", Vector3(x, 0.58, -0.05), Vector3(0.08, 1.04, 0.12))
	box("iron", Vector3(-0.45, 1.02, -0.05), Vector3(0.76, 0.1, 0.16))
	cylinder("brass", Vector3(-0.45, 0.93, -0.05), 0.08, 0.08, 0.1)

func cupola() -> void:
	# A riveted cupola furnace on the right with a copper pressure jacket.
	var c := Vector3(1.0, 0, 0.35)
	cylinder("brick_dark", c + Vector3(0, 0.2, 0), 0.38, 0.4, 0.28, Basis.IDENTITY, 16)
	cylinder("iron", c + Vector3(0, 1.0, 0), 0.32, 0.36, 1.4, Basis.IDENTITY, 16)
	for y in [0.45, 0.8, 1.15, 1.5]:
		cylinder("iron_light", c + Vector3(0, y, 0), 0.355 - y * 0.02, 0.36 - y * 0.02, 0.04, Basis.IDENTITY, 16)
	cylinder("iron", c + Vector3(0, 2.2, 0), 0.17, 0.22, 1.0, Basis.IDENTITY, 14)
	cylinder("soot", c + Vector3(0, 2.66, 0), 0.172, 0.175, 0.12, Basis.IDENTITY, 14)
	cylinder("brass", c + Vector3(0, 2.68, 0), 0.219, 0.216, 0.13, Basis.IDENTITY, 14)
	cylinder("banner", c + Vector3(0, 1.61, 0), 0.33, 0.34, 0.11, Basis.IDENTITY, 16)
	# Tap hole and a molten runner into a ladle at the front.
	box("fire", c + Vector3(0, 0.38, -0.36), Vector3(0.1, 0.08, 0.04))
	box("ember", c + Vector3(0, 0.3, -0.5), Vector3(0.08, 0.02, 0.26), Basis(Vector3.RIGHT, -0.2))
	cylinder("iron", c + Vector3(0, 0.17, -0.68), 0.12, 0.09, 0.2, Basis.IDENTITY, 12)
	cylinder("iron_light", c + Vector3(0, 0.27, -0.68), 0.149, 0.147, 0.055, Basis.IDENTITY, 12)
	cylinder("ember", c + Vector3(0, 0.302, -0.68), 0.102, 0.102, 0.015, Basis.IDENTITY, 12)
	for side in [-1, 1]:
		box("iron", c+Vector3(0.064*side, 0.3, -0.5), Vector3(0.044, 0.062, 0.26), Basis(Vector3.RIGHT, -0.2))
		cylinder("brass", c+Vector3(0.149*side, 0.234, -0.68), 0.049, 0.049, 0.094, Basis(Vector3.BACK, PI/2), 8)
	# A pressure jacket feeds the test bench through two bent copper lines.
	cylinder("brass", c + Vector3(0, 1.72, 0), 0.34, 0.34, 0.08, Basis.IDENTITY, 16)
	cylinder("soot", c + Vector3(0, 2.745, 0), 0.162, 0.162, 0.03, Basis.IDENTITY, 14)
	for h in [0.49, 1.32, 2.47]:
		var r := 0.205 if h > 2 else 0.362
		cylinder("brass", c+Vector3(0, h, 0), r, r, 0.06, Basis.IDENTITY, 16)
	for i in range(-2, 3):
		var angle := i*0.43
		var turn := Basis(Vector3.UP, angle)
		box("ember", c+turn*Vector3(0, 0.93, -0.344), Vector3(0.07, 0.37, 0.03), turn)
	for z in [0.12, 0.56]:
		var points := [Vector3(1.26, 1.09, z), Vector3(1.38, 1.22, z), Vector3(1.38, 1.78, z), Vector3(1.24, 1.94, z), Vector3(0.47, 1.94, z), Vector3(0.31, 1.8, z)]
		for i in range(1, points.size()):
			var d: Vector3 = points[i]-points[i-1]
			cylinder("copper", points[i-1]+d*0.5, 0.055, 0.055, d.length()+0.025, Basis(Quaternion(Vector3.UP, d.normalized())), 10)
			sphere("copper", points[i], 0.06)
		cylinder("brass", Vector3(0.61, 1.94, z), 0.077, 0.077, 0.08, Basis(Vector3.FORWARD, PI/2))
	for x in [-1.2, 0.3]:
		for h in [0.38, 1.19]:
			box("brass", Vector3(x, h, -0.75+0.317*(h-0.13)), Vector3(0.17, 0.075, 0.19), Basis(Vector3.RIGHT, 0.31))
	for x in [-0.8, -0.1]:
		box("iron_light", Vector3(x, 0.082, -0.61), Vector3(0.063, 0.045, 0.73))
	for i in range(5):
		box("wood", Vector3(-0.45, 0.084, -0.39-i*0.124), Vector3(0.61, 0.047, 0.099))

func needle_mesh() -> ArrayMesh:
	var saved := surfaces
	var hand := SurfaceTool.new()
	hand.begin(Mesh.PRIMITIVE_TRIANGLES)
	hand.set_material(materials["soot"])
	surfaces = {"soot": hand}
	box("soot", Vector3(0, 0.089, 0), Vector3(0.034, 0.364, 0.039))
	cylinder("soot", Vector3(0, -0.092, 0), 0.046, 0.046, 0.034, Basis(Vector3.BACK, PI/2), 10)
	surfaces = saved
	return hand.commit()

func hammer_mesh() -> ArrayMesh:
	# The striking ram: iron head and tup on a brass piston rod, rest pose on the billet.
	var saved := surfaces
	surfaces = {}
	for key in ["iron", "brass", "iron_light"]:
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		st.set_material(materials[key])
		surfaces[key] = st
	box("iron", Vector3(0, 0.08, 0), Vector3(0.24, 0.14, 0.18))
	box("iron_light", Vector3(0, 0.0, 0), Vector3(0.18, 0.025, 0.14))
	cylinder("brass", Vector3(0, 0.42, 0), 0.046, 0.046, 0.6, Basis.IDENTITY, 10)
	var mesh := ArrayMesh.new()
	for key in surfaces:
		surfaces[key].commit(mesh)
	surfaces = saved
	return mesh

func sparks(name: String, at: Vector3, speed: float, count: int) -> CPUParticles3D:
	# Bright embers that spray and fall, unlike the branch's quiet chimney.
	var particles := CPUParticles3D.new()
	particles.name = name
	particles.position = at
	particles.amount = count
	particles.lifetime = 0.9
	particles.preprocess = 0.9
	particles.direction = Vector3(0, 1, 0)
	particles.spread = 60.0
	particles.gravity = Vector3(0, -2.5, 0)
	particles.initial_velocity_min = speed * 0.6
	particles.initial_velocity_max = speed
	particles.scale_amount_min = 0.6
	particles.scale_amount_max = 1.0
	var ramp := Gradient.new()
	ramp.set_color(0, Color(1.0, 0.85, 0.45, 1.0))
	ramp.set_color(1, Color(1.0, 0.35, 0.1, 0.0))
	particles.color_ramp = ramp
	var quad := QuadMesh.new()
	quad.size = Vector2(0.035, 0.035)
	var mat := StandardMaterial3D.new()
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
	mat.vertex_color_use_as_albedo = true
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	quad.material = mat
	particles.mesh = quad
	particles.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	return particles

func add_moving_parts() -> void:
	# save_compact packs only the static mesh; reopen the scene for the hammer and the smoke.
	assert(ResourceSaver.save(hammer_mesh(), HAMMER_MESH, ResourceSaver.FLAG_COMPRESS) == OK)
	assert(ResourceSaver.save(needle_mesh(), NEEDLE_MESH, ResourceSaver.FLAG_COMPRESS) == OK)
	assert(ResourceSaver.save(gear_mesh(0.286, 10), GEAR_MESH, ResourceSaver.FLAG_COMPRESS) == OK)
	var scene: PackedScene = load(SCENE)
	var root := scene.instantiate()
	var visual := root.get_node("Visual") as Node3D
	var hammer := MeshInstance3D.new()
	hammer.name = "SteamHammer"
	hammer.mesh = load(HAMMER_MESH)
	hammer.position = HAMMER_REST
	hammer.set_script(load("res://visuals/ReciprocatingPart.cs"))
	hammer.set("Travel", 0.32)
	hammer.set("Period", BLOW_PERIOD)
	visual.add_child(hammer)
	hammer.owner = root
	# Local X is the normal of the inclined dial. Use the same lift curve and
	# period as the hammer so research, fog and idle transitions stay in sync.
	var needle := MeshInstance3D.new()
	needle.name = "PressureNeedle"
	needle.mesh = load(NEEDLE_MESH)
	var axes := Basis(Vector3.UP, Vector3.BACK, Vector3.RIGHT)
	needle.position = DIAL_CENTER + dial_tilt.y * 0.409
	needle.basis = dial_tilt * axes * Basis(Vector3.RIGHT, 1.25)
	needle.set_script(load("res://visuals/ReciprocatingPart.cs"))
	needle.set("Swing", -2.42)
	needle.set("Period", BLOW_PERIOD)
	visual.add_child(needle)
	needle.owner = root
	var drive := MeshInstance3D.new()
	drive.name = "DriveGear"
	drive.mesh = load(GEAR_MESH)
	drive.transform = Transform3D(front_basis, Vector3(-1.17, 0.81, -0.842))
	drive.set_script(load("res://visuals/SpinningPart.cs"))
	drive.set("Speed", 1.1)
	visual.add_child(drive)
	drive.owner = root
	visual.add_child(sparks("HammerSparks", HAMMER_REST + Vector3(0, 0.02, -0.06), 0.9, 6))
	visual.get_node("HammerSparks").owner = root
	visual.add_child(sparks("FurnaceSparks", Vector3(1.0, 2.78, 0.35), 1.4, 10))
	visual.get_node("FurnaceSparks").owner = root
	var stack := smoke("Smoke", Vector3(1.0, 2.8, 0.35))
	stack.amount = 12
	stack.scale_amount_min = 0.45
	stack.scale_amount_max = 0.7
	visual.add_child(stack)
	stack.owner = root
	var packed := PackedScene.new()
	assert(packed.pack(root) == OK)
	assert(ResourceSaver.save(packed, SCENE) == OK)
	root.free()
	print("PASS: Forge hammer, dial, gear and emitters added")
