extends SceneTree
## Authored low-poly barracks soldiers. Feet Y=0, forward -Z; meshes are baked, not built at runtime.
## Metal and enamel share baked wear. Cab glass and instrument lights render separately.

const PALETTE := {
	"steel": Color("8fa8b5"), "edge": Color("d7e2dd"), "iron": Color("455765"),
	"dark": Color("202e36"), "leather": Color("604334"), "warm": Color("94704a"),
	"gold": Color("c6a264"), "linen": Color("d8cdac"), "skin": Color("bd9370"),
	"wood": Color("9a6b40"), "hair": Color("44372d"), "team": Color.WHITE,
	"gunmetal": Color("596674"), "soot": Color("342f2b"), "leather_pad": Color("512d21"),
	"brass": Color("d8a459"), "bronze": Color("a37853"), "amber": Color("ffc06a"), "lamp": Color("8bede0"), "jacket": Color("393029"),
	"ember": Color("ff8134"), "glass": Color.WHITE,
	"pressure_red": Color("bd503d"),
}
var vertex_palette := PALETTE
# Seen from the match camera the three barracks walkers must differ in value, not only in shape
# (docs/art-direction.md "병과별 명도"): the melee walker is the darkest, blackened iron with dull
# brass trim; the rail walker is mid-value polished brass. The repair walker (build_repair_walker.gd)
# is the lightest, in chipped ivory and safety-yellow paint.
const KNIGHT_TONES := {
	"steel": Color("464c50"), "edge": Color("7a827f"), "iron": Color("262a2e"), "dark": Color("14181b"),
	"gunmetal": Color("32373b"), "brass": Color("8a6a3e"), "bronze": Color("5c4331"), "gold": Color("87703f"),
}
const ARCHER_TONES := {
	"steel": Color("c2ccce"), "edge": Color("e9eee8"), "iron": Color("74818a"), "gunmetal": Color("8b959c"),
	"brass": Color("f0c070"), "bronze": Color("cf9a63"), "gold": Color("f2c878"),
	"dark": Color("4a5560"), "soot": Color("5a524a"),
}
var occlusion_strength := .66
var surfaces: Dictionary = {}
var materials: Dictionary = {}
var rig: Node3D
var part: Node3D
var origin := Vector3.ZERO

func _initialize() -> void:
	for key in ["neutral", "team"]:
		var mat := StandardMaterial3D.new()
		mat.resource_name = "team_cloth" if key == "team" else "soldier_vertex_colors"
		mat.vertex_color_use_as_albedo = true
		mat.vertex_color_is_srgb = true
		mat.albedo_color = Color("477491") if key == "team" else Color.WHITE
		mat.roughness = .78
		materials[key] = mat
	DirAccess.make_dir_recursive_absolute("res://units/models")
	var args := OS.get_cmdline_user_args()
	if "--ranger-only" in args:
		build_ranger_base()
		quit()
		return
	if "--archer-only" in args and "--knight-only" in args:
		push_error("Choose exactly one of --archer-only or --knight-only")
		quit(1)
		return
	if not "--archer-only" in args: build_knight()
	if not "--knight-only" in args: build_archer()
	print("PASS: baked steam assault infantry rig" if "--knight-only" in args else "PASS: baked rebar walker rig" if "--archer-only" in args else "PASS: baked steam assault infantry and rebar walker rigs")
	quit()

func begin_model(model_name: String) -> void:
	rig = Node3D.new()
	rig.name = model_name

func begin_part(part_name: String, pivot: Vector3) -> void:
	part = Node3D.new()
	part.name = part_name
	part.position = pivot
	rig.add_child(part)
	part.owner = rig
	origin = pivot
	surfaces.clear()

func finish_part() -> void:
	var mesh := ArrayMesh.new()
	for key in surfaces:
		var st: SurfaceTool = surfaces[key]
		st.index()
		st.commit(mesh)
	if weathered: mesh = bake_occlusion(mesh)
	var model := MeshInstance3D.new()
	model.name = "Mesh"
	model.mesh = mesh
	part.add_child(model)
	model.owner = rig

func save_model(path: String) -> void:
	var scene := PackedScene.new()
	assert(scene.pack(rig) == OK)
	assert(ResourceSaver.save(scene, path) == OK)
	rig.free()

func surface(key: String) -> SurfaceTool:
	var category := "team" if key == "team" else "neutral"
	if weathered:
		if key == "glass": category = "glass"
		if key in ["skin", "hair", "jacket", "leather_pad", "linen"]: category = "interior"
		if key in ["lamp", "amber", "ember"]: category = "light"
	if not surfaces.has(category):
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		st.set_material(materials[category])
		surfaces[category] = st
	return surfaces[category]

func triangle(key: String, a: Vector3, b: Vector3, c: Vector3) -> void:
	var st := surface(key)
	var normal := (b - a).cross(c - a).normalized()
	for v in [a, c, b]:
		st.set_normal(normal)
		st.set_color(vertex_palette[key])
		if weathered: st.set_uv(metal_uv(v, normal))
		st.add_vertex(bake_transform * v - origin)

func quad(key: String, a: Vector3, b: Vector3, c: Vector3, d: Vector3) -> void:
	triangle(key, a, b, c)
	triangle(key, a, c, d)

func primitive(key: String, mesh: Mesh, center: Vector3, basis := Basis.IDENTITY) -> void:
	var data := mesh.surface_get_arrays(0)
	var vertices: PackedVector3Array = data[Mesh.ARRAY_VERTEX]
	var normals: PackedVector3Array = data[Mesh.ARRAY_NORMAL]
	var indices: PackedInt32Array = data[Mesh.ARRAY_INDEX]
	var st := surface(key)
	for i in indices:
		st.set_normal((basis * normals[i]).normalized())
		st.set_color(vertex_palette[key])
		if weathered: st.set_uv(metal_uv(basis * vertices[i] + center, basis * normals[i]))
		st.add_vertex(bake_transform * (basis * vertices[i] + center) - origin)

func box(key: String, center: Vector3, size: Vector3, basis := Basis.IDENTITY) -> void:
	var mesh := BoxMesh.new()
	mesh.size = size
	primitive(key, mesh, center, basis)

func beam(key: String, a: Vector3, b: Vector3, width: float, depth: float) -> void:
	box(key, (a + b) * .5, Vector3(width, a.distance_to(b), depth), Basis(Quaternion(Vector3.UP, (b - a).normalized())))

func cylinder(key: String, center: Vector3, top: float, bottom: float, height: float, basis := Basis.IDENTITY) -> void:
	var mesh := CylinderMesh.new()
	mesh.top_radius = top
	mesh.bottom_radius = bottom
	mesh.height = height
	mesh.radial_segments = 8
	if weathered: mesh.radial_segments = 5 if top < .04 else (20 if top > .24 else 8)
	primitive(key, mesh, center, basis)

# Chamfered rectangular rings make broad, readable armor planes instead of cube torsos.
func chamfered(key: String, center: Vector3, bottom: Vector2, top: Vector2, height: float) -> void:
	var corners := [Vector2(-.72, -1), Vector2(.72, -1), Vector2(1, -.66), Vector2(1, .66),
		Vector2(.72, 1), Vector2(-.72, 1), Vector2(-1, .66), Vector2(-1, -.66)]
	for i in range(8):
		var a: Vector2 = corners[i]
		var b: Vector2 = corners[(i + 1) % 8]
		var lo_a := center + Vector3(a.x * bottom.x * .5, -height * .5, a.y * bottom.y * .5)
		var lo_b := center + Vector3(b.x * bottom.x * .5, -height * .5, b.y * bottom.y * .5)
		var hi_a := center + Vector3(a.x * top.x * .5, height * .5, a.y * top.y * .5)
		var hi_b := center + Vector3(b.x * top.x * .5, height * .5, b.y * top.y * .5)
		quad(key, lo_a, hi_a, hi_b, lo_b)
		triangle(key, center + Vector3(0, height * .5, 0), hi_b, hi_a)
		triangle(key, center - Vector3(0, height * .5, 0), lo_a, lo_b)

# Riveted steam automaton. All the fittings are baked into the moving part they belong to.
const LEAN := Basis(Vector3.RIGHT, -PI / 6) * Basis(Vector3.BACK, .22)
const WAIST := Vector3(0, .97, 0)
const HUNKER := Vector3(0, -.095, 0)
const HAMMER_SCALE := 1.30
const FACE := Vector3.FORWARD
var weathered := false
var bake_transform := Transform3D.IDENTITY

# Bake short-range ambient occlusion within each moving subassembly. Rays never
# include the glass or neighbouring limbs, which move relative to these vertices.
func bake_occlusion(mesh: ArrayMesh) -> ArrayMesh:
	var geometry := TriangleMesh.new()
	var faces := PackedVector3Array()
	for i in mesh.get_surface_count():
		var data := mesh.surface_get_arrays(i)
		var points: PackedVector3Array = data[Mesh.ARRAY_VERTEX]
		for index in data[Mesh.ARRAY_INDEX]: faces.append(points[index])
	if faces.is_empty(): return mesh
	geometry.create_from_faces(faces)
	var result := ArrayMesh.new()
	for i in mesh.get_surface_count():
		var data := mesh.surface_get_arrays(i)
		var mat := mesh.surface_get_material(i)
		if mat in [materials["neutral"], materials["team"], materials.get("paint")]:
			var colors: PackedColorArray = data[Mesh.ARRAY_COLOR]
			for j in colors.size():
				var n: Vector3 = data[Mesh.ARRAY_NORMAL][j]
				var start: Vector3 = data[Mesh.ARRAY_VERTEX][j] + n * .005
				var frame := Basis(Quaternion(Vector3.UP, n))
				var blocked := 0.0
				for ray in 12:
					var a := ray * 2.399963
					var r := sqrt((ray + .5) / 12)
					var dir := frame * Vector3(r * cos(a), sqrt(1 - r * r), r * sin(a))
					var hit := geometry.intersect_segment(start, start + dir * .18)
					if not hit.is_empty(): blocked += 1.0 - start.distance_to(hit.position) / .18
				colors[j] = colors[j].darkened(occlusion_strength * blocked / 12)
			data[Mesh.ARRAY_COLOR] = colors
		result.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, data)
		result.surface_set_material(i, mat)
	return result

# The same oxidation mask darkens the base colour, raises roughness and dulls metal.
func patina() -> Array[ImageTexture]:
	var noise := FastNoiseLite.new()
	noise.seed = 73
	noise.frequency = .055
	noise.fractal_octaves = 5
	var img := Image.create(256, 256, false, Image.FORMAT_RGB8)
	var response := Image.create(256, 256, false, Image.FORMAT_RGB8)
	for y in range(256):
		for x in range(256):
			var grain := noise.get_noise_2d(3 * x, 3 * y)
			var stain := noise.get_noise_2d(x, y) + .34 * grain
			var rust := smoothstep(.23, .54, stain)
			var soot := smoothstep(.23, .57, noise.get_noise_2d(x * .46, y * .32) - grain * .18)
			var value := clampf(.95 + .18 * grain - .12 * stain - .40 * soot, .48, 1)
			img.set_pixel(x, y, Color(value, value, value).lerp(Color(.68, .34, .17), rust))
			var wear := clampf(.27 + .38 * stain + .16 * grain + .47 * rust + .38 * soot, 0, 1)
			response.set_pixel(x, y, Color(1, lerpf(.45, .70, wear) / .70, lerpf(.90, .75, wear) / .90))
	img.generate_mipmaps()
	response.generate_mipmaps()
	return [ImageTexture.create_from_image(img), ImageTexture.create_from_image(response)]

func metal_uv(v: Vector3, n: Vector3) -> Vector2:
	match n.abs().max_axis_index():
		Vector3.AXIS_X: return Vector2(v.z, v.y)
		Vector3.AXIS_Y: return Vector2(v.x, v.z)
		_: return Vector2(v.x, v.y)

func begin_walker(canopy: String) -> Dictionary:
	begin_model("Rig")
	weathered = true
	var saved := materials
	materials = {}
	var texture := patina()
	for key in ["neutral", "team"]:
		var mat: StandardMaterial3D = saved[key].duplicate()
		mat.albedo_texture = texture[0]
		# Rough enough that small metal parts do not throw single-pixel highlights at match zoom.
		mat.roughness = .70
		mat.roughness_texture = texture[1]
		mat.roughness_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_GREEN
		mat.metallic = .90
		mat.metallic_texture = texture[1]
		mat.metallic_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_BLUE
		if key == "team":
			# Painted plates retain the patina, but reflect less sky than bare metal.
			mat.resource_name = "team_enamel"
			mat.set_meta("enamel_saturation", 1.42)
			mat.metallic = .52
		materials[key] = mat
	materials["interior"] = saved["neutral"].duplicate()
	var light: StandardMaterial3D = saved["neutral"].duplicate()
	light.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	materials["light"] = light
	var glass := ShaderMaterial.new()
	glass.resource_name = "amber_canopy"
	glass.shader = load(canopy)
	materials["glass"] = glass
	return saved

func build_knight() -> void:
	var saved := begin_walker("res://visuals/SteamCanopy.gdshader")
	vertex_palette = PALETTE.merged(KNIGHT_TONES, true)
	boiler()
	cockpit()
	for side in [-1.0, 1.0]:
		walking_leg(side)
		hip_winch(side)
		automaton_arm(side)
	save_model("res://units/models/KnightRig.tscn")
	vertex_palette = PALETTE
	materials = saved
	weathered = false

func rod(key: String, a: Vector3, b: Vector3, radius: float) -> void:
	cylinder(key, (a + b) * .5, radius, radius, a.distance_to(b), Basis(Quaternion(Vector3.UP, (b - a).normalized())))

func hub(p: Vector3, axis: Vector3, r: float, width: float) -> void:
	var end := p + axis * width * .5
	rod("soot", p - axis * width * .5, end, r)
	rod("brass", end, end + axis * .026, r * .88)
	rod("bronze", end + axis * .026, end + axis * .04, r * .67)
	rod("gold", end + axis * .04, end + axis * .056, r * .36)

# Chunky teeth: at the RTS zoom a fine ring of teeth blurs into a plain disc,
# so about half the requested count is drawn, each wider and deeper.
func gear(p: Vector3, axis: Vector3, r: float, teeth: int) -> void:
	var frame := Basis(Quaternion(Vector3.UP, axis))
	var count := maxi(6, roundi(teeth * .5))
	hub(p, axis, r * .86, .066)
	for i in range(count):
		var turn := frame * Basis(Vector3.UP, TAU * i / count)
		box("bronze", p + turn.x * r * .97, Vector3(.36 * r, .069, 2.9 * r / count), turn)

func piston(a: Vector3, b: Vector3, r: float) -> void:
	rod("steel", a, b, r * .60)
	rod("bronze", a, a.lerp(b, .63), r)
	for t in [.04, .58]: rod("brass", a.lerp(b, t), a.lerp(b, t + .065), r * 1.16)

func hose(path: Array, radius: float) -> void:
	for i in range(1, path.size()):
		var a: Vector3 = path[i - 1]
		var b: Vector3 = path[i]
		rod("team", a, b, radius)
		rod("brass", a.lerp(b, .80), a.lerp(b, 1.06), radius * 1.13)

# Elliptical boiler courses, with shared radii at the seams.
func course(key: String, y: float, r: float, top_y: float, top_r: float) -> void:
	for i in range(20):
		var a := Vector3(sin(i * TAU / 20), 0, -.84 * cos(i * TAU / 20))
		var b := Vector3(sin((i + 1) * TAU / 20), 0, -.84 * cos((i + 1) * TAU / 20))
		quad(key, a * r + Vector3.UP * y, a * top_r + Vector3.UP * top_y,
			b * top_r + Vector3.UP * top_y, b * r + Vector3.UP * y)

func boiler() -> void:
	begin_part("Body", WAIST)
	cylinder("soot", Vector3(0, 1.08, 0), .29, .23, .25)
	course("bronze", 1.08, .28, 1.23, .415)
	course("gunmetal", 1.23, .415, 1.54, .53)
	course("gunmetal", 1.54, .53, 1.88, .535)
	course("team", 1.88, .535, 2.09, .455)
	course("team", 2.09, .455, 2.21, .27)
	course("soot", 2.21, .27, 2.235, 0)
	for band in [Vector2(1.12, .333), Vector2(1.54, .544), Vector2(1.89, .54), Vector2(2.10, .46)]:
		course("gold", band.x - .03, band.y, band.x + .03, band.y)
		for i in range(16):
			var a := TAU * i / 16
			box("bronze", Vector3(sin(a) * band.y, band.x, -.84 * cos(a) * band.y), Vector3.ONE * .024, Basis(Vector3.UP, -a))
	# Firebox, inspection lights and return pipes.
	var gate := Vector3(0, 1.365, -.40)
	rod("bronze", gate - FACE * .08, gate + FACE * .05, .168)
	rod("gold", gate + FACE * .05, gate + FACE * .072, .148)
	rod("soot", gate + FACE * .072, gate + FACE * .08, .125)
	for i in range(-2, 3):
		box("ember", gate + Vector3(.042 * i, 0, -.084), Vector3(.017, .191 - abs(i) * .029, .012))
	for side in [-1.0, 1.0]:
		hub(Vector3(side * .318, 1.51, -.34), FACE, .075, .09)
		hose([Vector3(side * .28, 1.32, -.29), Vector3(side * .39, 1.24, -.37),
			Vector3(side * .52, 1.26, -.29), Vector3(side * .545, 1.33, -.095),
			Vector3(side * .46, 1.44, .06)], .039)
		var x: float = side * .402
		gear(Vector3(x, 1.96, -.203), Vector3.RIGHT * side, .268, 19)
		gear(Vector3(x + .04 * side, 1.71, .18), Vector3.RIGHT * side, .17, 13)
		# Gold scrolls hug the sides of the lower shell.
		for i in range(2):
			beam("gold", Vector3(.14 * side, 1.39 + i * .06, -.406),
				Vector3((.23 + .055 * i) * side, 1.46 + i * .06, -.37), .034, .036)
	stack(.19, 2.60, .077)
	stack(-.12, 2.43, .056)
	# Maintenance hatch with a narrow landing, ladder and handrails.
	box("bronze", Vector3(.045, 1.779, .433), Vector3(.38, .61, .122))
	box("team", Vector3(.045, 1.78, .50), Vector3(.325, .545, .042))
	box("brass", Vector3(.045, 1.90, .528), Vector3(.185, .182, .025))
	box("soot", Vector3(.045, 1.90, .546), Vector3(.134, .134, .02))
	box("gunmetal", Vector3(.045, 1.615, .529), Vector3(.319, .109, .02))
	box("gold", Vector3(.15, 1.71, .535), Vector3(.04, .08, .05))
	box("iron", Vector3(.045, 1.48, .54), Vector3(.58, .045, .24))
	for side in [-1.0, 1.0]:
		var x: float = .045 + side * .263
		rod("brass", Vector3(x, 1.49, .64), Vector3(x, 1.71, .64), .016)
		rod("brass", Vector3(x, 1.71, .64), Vector3(x, 1.71, .41), .016)
	# The ladder is one solid plate with its rails and rungs laid flat on it: open rungs
	# against the ground flickered at match zoom.
	box("soot", Vector3(.045, 1.105, .64), Vector3(.25, .77, .03))
	for side in [-1.0, 1.0]:
		box("bronze", Vector3(.045 + side * .106, 1.105, .658), Vector3(.038, .77, .008))
	for i in range(7):
		box("brass", Vector3(.045, .75 + .106 * i, .658), Vector3(.212, .036, .008))
	finish_part()
	var body := part
	body.basis = LEAN
	body.position += HUNKER
	rig_marker(body, "SteamVent", Vector3(.19, 2.61, .18) - WAIST)
	pressure_dial(body)

func stack(x: float, top: float, r: float) -> void:
	var mouth := Vector3(x, top, .18)
	rod("soot", Vector3(x, 2.07, .18), mouth, r)
	rod("bronze", Vector3(x, 2.12, .18), mouth - Vector3.UP * .103, r * 1.07)
	cylinder("team", mouth - Vector3.UP * .145, r * 1.095, r * 1.095, .098)
	for y in [2.235, top - .082, top - .021]:
		cylinder("brass", Vector3(x, y, .18), r * 1.29, r * 1.19, .031)
	cylinder("dark", mouth, r, r, .009)

func seat_operator(seat: Vector3) -> void:
	chamfered("leather_pad", seat + Vector3(0, -.042, .049), Vector2(.141, .062), Vector2(.161, .062), .19)
	chamfered("jacket", seat, Vector2(.106, .074), Vector2(.136, .079), .124)
	cylinder("skin", seat + Vector3.UP * .066, .028, .028, .042)
	chamfered("skin", seat + Vector3(0, .108, -.01), Vector2(.057, .06), Vector2(.082, .077), .077)
	cylinder("hair", seat + Vector3(0, .15, -.009), .036, .047, .034)
	box("jacket", seat + Vector3(0, .116, -.047), Vector3(.074, .016, .009))
	for side in [-1.0, 1.0]:
		var eye := seat + Vector3(side * .018, .117, -.047)
		rod("brass", eye, eye + FACE * .009, .014)
		rod("dark", eye + FACE * .009, eye + FACE * .012, .01)
	for side in [-1.0, 1.0]:
		var hand := seat + Vector3(side * .085, -.024, -.079)
		var elbow := seat + Vector3(side * .079, -.016, -.014)
		beam("linen", seat + Vector3(side * .052, .043, 0), elbow, .028, .034)
		beam("jacket", elbow, hand, .026, .026)
		box("skin", hand, Vector3.ONE * .027)
		beam("iron", hand, seat + Vector3(side * .101, -.093, -.033), .017, .017)
		beam("bronze", seat + Vector3(side * .042, -.059, -.01), seat + Vector3(side * .048, .055, -.04), .015, .015)
	box("dark", seat + Vector3(0, -.08, -.087), Vector3(.205, .052, .05))
	for i in range(-2, 3):
		box("amber" if i % 2 else "lamp", seat + Vector3(i * .034, -.066, -.115), Vector3(.019, .011, .008))

func cockpit() -> void:
	begin_part("Head", WAIST)
	var c := Vector3(0, 1.842, -.449)
	rod("bronze", c - FACE * .13, c + FACE * .034, .309)
	rod("gold", c + FACE * .034, c + FACE * .056, .285)
	rod("dark", c + FACE * .056, c + FACE * .062, .249)
	for i in range(16):
		var a := i * TAU / 16
		box("soot", c + Vector3(.269 * sin(a), .269 * cos(a), -.056), Vector3.ONE * .022, Basis(Vector3.BACK, -a))
	# Dark cabin lining, an amber backlight and a seated operator in silhouette.
	var back := c + FACE * .067
	var glow := surface("amber")
	for i in 24:
		var a := i * TAU / 24
		var b := (i + 1) * TAU / 24
		for v in [Vector3.ZERO, Vector3(cos(a), sin(a), 0), Vector3(cos(b), sin(b), 0)]:
			glow.set_normal(FACE)
			glow.set_color(Color("ffcf7f") if v == Vector3.ZERO else Color("623219").lerp(Color("ac5d26"), .5 + .5 * v.y))
			glow.set_uv(Vector2.ZERO)
			glow.add_vertex(back + v * .223 - origin)
	var seat := c + Vector3(0, -.028, -.154)
	seat_operator(seat)
	var dome := SphereMesh.new()
	dome.radius = .25
	dome.height = .50
	dome.radial_segments = 20
	dome.rings = 10
	for i in range(12):
		var a := i * PI / 12
		var b := (i + 1) * PI / 12
		beam("bronze", c + Vector3(.21 * cos(a), -.135, -.058 - .21 * sin(a)),
			c + Vector3(.21 * cos(b), -.135, -.058 - .21 * sin(b)), .021, .021)
		for x in [-.149, .149]:
			beam("bronze", c + Vector3(x, .207 * cos(a), -.058 - .207 * sin(a)),
				c + Vector3(x, .207 * cos(b), -.058 - .207 * sin(b)), .018, .018)
	finish_part()
	# Leave the glass out of the opaque hull outline. Face the window slightly
	# upwards to keep the operator visible from the game camera.
	var canopy := MeshInstance3D.new()
	canopy.name = "Glass"
	dome.material = materials["glass"]
	canopy.mesh = dome
	canopy.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	part.add_child(canopy)
	canopy.owner = rig
	var tilt := Basis(Vector3.RIGHT, .73)
	var swivel := Transform3D(tilt, c - WAIST - tilt * (c - WAIST))
	part.get_node("Mesh").transform = swivel
	canopy.position = swivel * (c + FACE * .058 - WAIST)
	part.basis = LEAN
	part.position += HUNKER

func walking_leg(side: float) -> void:
	var hip := Vector3(side * .272, .94, 0) + HUNKER
	var knee := Vector3(side * .506, .515, -.257)
	var ankle := Vector3(side * .556, .164, .082)
	var out := Vector3.RIGHT * side
	begin_part("LeftLeg" if side < 0 else "RightLeg", hip)
	hub(hip, out, .14, .17)
	beam("soot", hip, knee, .155, .15)
	beam("gunmetal", hip + FACE * .072, knee + FACE * .069, .212, .121)
	var crest := hip.lerp(knee, .49) + FACE * .147
	for sign_x in [-1.0, 1.0]:
		beam("gold", crest, crest + Vector3(.065 * sign_x, .044 + .029 * side * sign_x, 0), .024, .033)
	for t in [.19, .78]:
		box("brass", hip.lerp(knee, t) + FACE * .138, Vector3(.219, .035, .036), Basis(Vector3.BACK, side * .48))
	finish_part()
	var thigh := part
	begin_part("Shin", knee)
	hub(knee, out, .129, .228)
	beam("bronze", knee, ankle, .124, .135)
	piston(knee + FACE * .058, ankle + FACE * .092, .055)
	piston(knee + Vector3.BACK * .068, ankle + Vector3.BACK * .08, .045)
	finish_part()
	var shin := part
	begin_part("Foot", ankle)
	# Inside rear corner is the low point when the unit leans into a slide.
	rig_marker(part, "Heel", Vector3(-side * .308 * .36, -ankle.y, .05 + .344 * .5 - ankle.z))
	hub(ankle, out, .095, .265)
	chamfered("iron", Vector3(ankle.x, .07, .05), Vector2(.308, .344), Vector2(.23, .22), .14)
	for dx in [-.089, .089]:
		chamfered("iron", Vector3(ankle.x + dx, .055, -.148), Vector2(.164, .296), Vector2(.125, .15), .11)
	finish_part()
	rig_reparent(part, shin)
	rig_reparent(shin, thigh)

func hip_winch(side: float) -> void:
	var center := Vector3(.172 * side, .946, 0) + HUNKER
	begin_part("LeftWinch" if side < 0 else "RightWinch", center)
	chamfered("bronze", Vector3(side * .102, .951, 0) + HUNKER, Vector2(.204, .326), Vector2(.204, .416), .235)
	rod("iron", center, center + FACE * .239, .065)
	rod("dark", center + FACE * .239, center + FACE * .244, .044)
	finish_part()
	var winch := part
	rig_marker(winch, "CableExit", FACE * .25)
	begin_part("Gear", center + FACE * .14)
	gear(origin, Vector3.RIGHT * side, .099, 9)
	finish_part()
	rig_reparent(part, winch)

func automaton_arm(side: float) -> void:
	var hammer := side > 0
	var shoulder := WAIST + HUNKER + LEAN * Vector3(side * .60, .86, 0)
	var elbow := Vector3(.99, 1.30, -.515) if hammer else Vector3(-1.37, 1.01, -.465)
	var out := Vector3.RIGHT * side
	begin_part("RightArm" if hammer else "LeftArm", shoulder)
	hub(shoulder, out, .226, .265)
	beam("bronze", shoulder, elbow, .154, .15)
	piston(shoulder + FACE * .11, elbow + FACE * .11, .064)
	piston(shoulder + Vector3.BACK * .091, elbow + Vector3.BACK * .082, .049)
	# Mantle and gold piping over the shoulder bearing.
	var cap := shoulder + out * .059 + Vector3.UP * .082
	# Rounded cast shoulder with a recessed enamel rim.
	var dome := SphereMesh.new()
	dome.is_hemisphere = true
	dome.radius = .284
	dome.height = .27
	dome.radial_segments = 16
	dome.rings = 5
	primitive("team", dome, cap - Vector3.UP * .082)
	cylinder("brass", cap - Vector3.UP * .104, .295, .30, .046)
	cylinder("team", cap - Vector3.UP * .027, .27, .295, .107)
	cylinder("gold", cap + Vector3.UP * .034, .27, .278, .045)
	cylinder("bronze", cap + Vector3.UP * .186, .012, .067, .124)
	# Raised sunburst on both faces of the mantle.
	for normal in [FACE, Vector3.BACK]:
		var badge: Vector3 = cap + normal * .277
		rod("bronze", badge - normal * .024, badge + normal * .02, .061)
		rod("gold", badge + normal * .02, badge + normal * .028, .04)
		for sign_x in [-1.0, 1.0]:
			for i in range(2):
				var root := badge + Vector3(.041 * sign_x, -.038 + i * .035, 0)
				beam("gold", root, root + Vector3(sign_x * (.061 + i * .025), .048, 0), .032, .034)
	box("brass", cap + out * .26, Vector3(.046, .19, .14))
	box("gold", cap + out * .284, Vector3(.027, .096, .096), Basis(Vector3.RIGHT, PI / 4))
	hose([shoulder + out * .144, shoulder.lerp(elbow, .51) + out * .197,
		elbow + out * .12 + Vector3.UP * .135, elbow + out * .071], .024)
	finish_part()
	var upper := part
	begin_part("Hammer" if hammer else "Brace", elbow)
	gear(elbow + FACE * .104, FACE, .135, 13)
	hub(elbow, out, .101, .166)
	if hammer:
		steam_hammer(elbow)
		finish_part()
	else:
		support(elbow)
	rig_reparent(part, upper)

func hammer_face(center: Vector3, r: float, width: float, frame: Basis, key := "iron") -> void:
	var bevel := minf(.034, width * .24)
	var offset := frame.y * width * .5
	var inset := frame.y * bevel
	var corners := [Vector2(-.77, -1), Vector2(.77, -1), Vector2(1, -.77), Vector2(1, .77),
		Vector2(.77, 1), Vector2(-.77, 1), Vector2(-1, .77), Vector2(-1, -.77)]
	for i in range(8):
		var a: Vector2 = corners[i]
		var b: Vector2 = corners[(i + 1) % 8]
		var da := frame * Vector3(a.x, 0, a.y)
		var db := frame * Vector3(b.x, 0, b.y)
		var va := center + da * r
		var vb := center + db * r
		var ia := va - da * bevel
		var ib := vb - db * bevel
		quad(key, va - offset + inset, va + offset - inset, vb + offset - inset, vb - offset + inset)
		quad(key, ia - offset, va - offset + inset, vb - offset + inset, ib - offset)
		quad(key, va + offset - inset, ia + offset, ib + offset, vb + offset - inset)
		triangle(key, center + offset, ib + offset, ia + offset)
		triangle(key, center - offset, ia - offset, ib - offset)

func steam_hammer(elbow: Vector3) -> void:
	var block := Vector3(1.095, .482, -.765)
	rig_marker(part, "Contact", block - elbow - Vector3.UP * .45)
	var axis := (block - elbow).normalized()
	var frame := Basis(Quaternion(Vector3.UP, axis))
	rod("steel", elbow, block, .073)
	for band in [.14, .434]:
		cylinder("brass", elbow + axis * band, .143, .143, .055, frame)
	cylinder("gunmetal", elbow + axis * .29, .131, .146, .29, frame)
	cylinder("gold", elbow + axis * .34, .145, .145, .033, frame)
	piston(elbow + Vector3(.135, -.046, -.02), block + Vector3(.14, .12, 0), .06)
	hose([elbow + Vector3(-.092, -.24, 0), elbow + Vector3(-.19, -.52, 0),
		block + Vector3(-.19, .32, 0), block + Vector3(-.10, .23, 0)], .022)
	# Scale the entire head about the piston mount without changing the elbow.
	var mount := Transform3D(Basis.IDENTITY.scaled(Vector3.ONE * HAMMER_SCALE), block * (1.0 - HAMMER_SCALE))
	hammer_head(block, mount)

func hammer_head(block: Vector3, mount: Transform3D) -> void:
	bake_transform = mount
	var line := Vector3(-.205, .114, .972).normalized()
	var cross_section := Basis.looking_at(line, Vector3.UP) * Basis(Vector3.RIGHT, -PI / 2)
	cylinder("soot", block, .223, .223, 1.02, cross_section)
	cylinder("bronze", block, .263, .263, .39, cross_section)
	cylinder("team", block, .27, .27, .18, cross_section)
	for side in [-1.0, 1.0]:
		var end: Vector3 = block + line * side * .399
		hammer_face(end, .282, .315, cross_section)
		for d in [.23, .474]:
			hammer_face(block + line * side * d, .293, .041, cross_section, "brass")
		for i in range(8):
			var radial := cross_section * Vector3(cos(i * PI / 4), 0, sin(i * PI / 4))
			box("gold", block + line * side * .557 + radial * .234, Vector3.ONE * .038, cross_section)
		hub(block + Vector3.RIGHT * side * .246, Vector3.RIGHT * side, .083, .076)
		for i in range(8):
			var spoke := cross_section * Vector3(cos(i * PI / 4), 0, sin(i * PI / 4))
			beam("gold", end + line * side * .16 + spoke * .092, end + line * side * .16 + spoke * .156, .012, .013)
		rod("bronze", end + line * side * .155, end + line * side * .167, .087)
		rod("soot", end + line * side * .167, end + line * side * .17, .061)
		piston(block + Vector3.RIGHT * side * .27, end + Vector3.RIGHT * side * .288, .036)

	bake_transform = Transform3D.IDENTITY

func support(elbow: Vector3) -> void:
	var wrist := Vector3(-1.205, .238, -1.055)
	var offset := Vector3(.098, 0, 0)
	for side in [-1.0, 1.0]:
		var v: Vector3 = offset * side
		beam("bronze", elbow + v, wrist + v, .063, .123)
		beam("brass", elbow + v + FACE * .061, wrist + v + FACE * .061, .034, .026)
		piston(elbow + 1.56 * v, wrist + 1.55 * v, .048)
	for i in range(5):
		var v := offset if i % 2 == 0 else -offset
		beam("iron", elbow.lerp(wrist, .12 + i * .15) + v, elbow.lerp(wrist, .27 + i * .15) - v, .047, .056)
	finish_part()
	var forearm := part
	begin_part("Claw", wrist)
	hub(wrist, FACE, .102, .174)
	cylinder("bronze", wrist - Vector3.UP * .071, .136, .187, .105)
	for i in range(4):
		var frame := Basis(Vector3.UP, PI * .25 + i * PI * .5)
		var mid := wrist + frame.z * .234 - Vector3.UP * .098
		beam("brass", wrist - Vector3.UP * .046, mid, .082, .083)
		beam("iron", mid, wrist + frame.z * .328 - Vector3.UP * .20, .09, .068)
	finish_part()
	rig_reparent(part, forearm)
	part = forearm

func pressure_dial(body: Node3D) -> void:
	# Rear-facing pressure gauge: a real articulated needle points into a painted red sector.
	var gauge_center := Vector3(-.29, 1.76, .434)
	begin_part("PressureGauge", gauge_center)
	cylinder("gold", gauge_center, .183, .183, .065, Basis(Vector3.RIGHT, PI / 2))
	cylinder("linen", gauge_center + Vector3(0, 0, .038), .151, .151, .016, Basis(Vector3.RIGHT, PI / 2))
	for i in range(9):
		var angle := deg_to_rad(-120.0 + i * 30.0)
		var radial := Vector3(sin(angle), cos(angle), 0)
		beam("pressure_red" if i >= 6 else "dark", gauge_center + radial * .112 + Vector3(0, 0, .051), gauge_center + radial * .143 + Vector3(0, 0, .051), .018, .018)
	finish_part()
	var gauge := part
	begin_part("Needle", gauge_center + Vector3(0, 0, .064))
	beam("pressure_red", gauge_center + Vector3(0, -.024, .064), gauge_center + Vector3(0, .119, .064), .018, .015)
	cylinder("gold", gauge_center + Vector3(0, 0, .066), .034, .034, .025, Basis(Vector3.RIGHT, PI / 2))
	finish_part()
	rig_reparent(part, gauge)
	part.rotation.z = deg_to_rad(120)
	rig_reparent(gauge, body)
	gauge.scale = Vector3.ONE * .69

func rig_reparent(node: Node3D, parent: Node3D) -> void:
	var position := node.position - parent.position
	node.owner = null
	for child in node.find_children("*", "", true, false): child.owner = null
	rig.remove_child(node)
	parent.add_child(node)
	node.position = position
	node.owner = rig
	for child in node.find_children("*", "", true, false): child.owner = rig

func rig_marker(parent: Node3D, marker_name: String, position: Vector3) -> void:
	var marker := Marker3D.new()
	marker.name = marker_name
	parent.add_child(marker)
	marker.position = position
	marker.owner = rig

# Light rebar walker. Keep the human rig used by HeroRanger independent.
const RAIL := Vector3(0, 1.205, -.48)
const LEFT_HANDLE := Vector3(-.066, 1.455, -.79)
const RIGHT_HANDLE := Vector3(.066, 1.455, -1.183)
const ROD_TIP := Vector3(0, 1.205, -2.50)
const TANK_PORT := Vector3(.38, 1.58, .29)
const RAIL_PORT := Vector3(.177, 1.18, -.49)
const ARM_UPPER := .61
const ARM_LOWER := .84

func build_archer() -> void:
	var saved := begin_walker("res://visuals/WalkerGlass.gdshader")
	vertex_palette = PALETTE.merged(ARCHER_TONES, true)
	walker_chassis()
	walker_cab()
	walker_rail()
	for side in [-1.0, 1.0]:
		walker_leg(side, false)
		walker_leg(side, true)
		walker_arm(side)
	archer_hose(TANK_PORT, RAIL_PORT)
	save_model("res://units/models/RebarWalkerRig.tscn")
	vertex_palette = PALETTE
	materials = saved
	weathered = false

# Open girders with diagonal ties. The narrow member is visible against the sky.
func truss(a: Vector3, b: Vector3, offset: Vector3, size: float) -> void:
	for side in [-1.0, 1.0]:
		beam("bronze", a + offset * side, b + offset * side, size, size)
	for i in 4:
		var crossbar := offset if i % 2 == 0 else -offset
		beam("brass", a.lerp(b, i * .25) + crossbar, a.lerp(b, (i + 1) * .25) - crossbar, size * .80, size * .80)

func walker_chassis() -> void:
	begin_part("Undercarriage", Vector3.ZERO)
	var axle := Vector3(0, 1.04, .03)
	chamfered("gunmetal",Vector3(0,.874,0),Vector2(.65,1.52),Vector2(.53,1.38),.244)
	for z: float in [-TAKA_AXLE, TAKA_AXLE]:
		rod("soot",Vector3(-.39,.865,z),Vector3(.39,.865,z),.142)
		box("bronze",Vector3(0,.89,z),Vector3(.664,.142,.114))
	cylinder("soot",Vector3(0,.936,0),.55,.54,.106)
	for side: float in [-1.,1.]:
		var center := Vector3(side*.54,.78,.65)
		beam("iron",center,Vector3(0,.86,.65),.21,.21)
		cylinder("bronze",center,.132,.132,.32)
	finish_part()
	begin_part("Stakes",Vector3.ZERO)
	for side: float in [-1.,1.]:
		var pin := Vector3(side*.54,0,.65)
		cylinder("steel",pin+Vector3.UP*.615,.082,.082,.46)
		cylinder("iron",pin+Vector3.UP*.35,.115,.164,.10)
		cylinder("bronze",pin+Vector3.UP*.45,.113,.113,.06)
	finish_part()
	begin_part("Turntable",Vector3.ZERO)
	cylinder("brass",Vector3(0,1.018,0),.54,.54,.082)
	for i in 16:
		var angle := Basis(Vector3.UP,TAU*i/16)
		box("brass",Vector3.UP*1.018+angle.x*.548,Vector3(.09,.086,.112),angle)
	cylinder("gunmetal",Vector3(0,1.087,0),.49,.51,.072)
	finish_part()
	begin_part("Body",Vector3(0,1.09,0))
	chamfered("bronze", axle, Vector2(.40,.33), Vector2(.53,.38), .24)
	chamfered("team", axle + FACE * .038, Vector2(.28,.38), Vector2(.39,.42), .177)
	for i in 4:
		cylinder("dark" if i % 2 else "bronze", Vector3(0, 1.179 + .049 * i, 0), .213, .205, .052)
	chamfered("gunmetal", Vector3(0, 1.625, .02), Vector2(.565, .51), Vector2(.77, .70), .612)
	chamfered("bronze", Vector3(0, 1.94, .02), Vector2(.8,.75), Vector2(.70,.63), .12)
	chamfered("team", Vector3(0, 1.545, -.035), Vector2(.60,.526), Vector2(.725,.64), .31)
	for side in [-1.0, 1.0]:
		var out: Vector3 = Vector3.RIGHT * side
		hub(Vector3(.43 * side,1.872,0), out, .186, .305)
		truss(Vector3(.343 * side,1.395,-.208), Vector3(.399 * side,1.94,-.374), Vector3(0,0,.103), .039)
		truss(Vector3(.344 * side,1.46,.27), Vector3(.365 * side,1.57,-.185), Vector3.UP * .075,.043)
		# Angular mantles with curved brass hems and riveted enamel panels.
		var cap := Vector3(side * .56, 1.925, .008)
		for i in 6:
			var a := (i-3) * .435
			var b := a + .435
			var v := Vector3(0, cos(a), sin(a)) * .24
			var w := Vector3(0, cos(b), sin(b)) * .24
			var rot := Basis(Vector3.RIGHT, a + .2175)
			box("team", cap + (v + w) * .5, Vector3(.343,.048,.108), rot)
			for dx in [-.169,.169]:
				box("brass", cap + (v + w) * .5 + Vector3.RIGHT * dx, Vector3(.031,.062,.118), rot)
		rod("bronze", cap + out * .161, cap + out * .178, .155)
		hub(cap + out * .18, out, .11, .043)
		rod("brass", Vector3(side * .10,1.675,-.327), Vector3(side * .10,1.675,-.498), .053)
		rod("lamp", Vector3(side * .10,1.675,-.50), Vector3(side * .10,1.675,-.51), .036)
	# Riveted reservoir, exhaust and copper drum behind the cabin.
	var tank := Vector3(.194,1.79,.397)
	cylinder("bronze", tank, .162,.162,.59)
	for h: float in [-.25,.25]:
		cylinder("brass",tank + Vector3.UP * h,.174,.174,.031)
	cylinder("team",tank,.167,.167,.245)
	rod("brass", tank - Vector3.UP * .19, TANK_PORT,.049)
	var drum := Vector3(-.115,2.135,.292)
	rod("bronze", drum - Vector3.RIGHT * .234, drum + Vector3.RIGHT * .234,.176)
	for x in [-.2,.2]:
		rod("brass",drum + Vector3.RIGHT * (x-.014),drum + Vector3.RIGHT * (x+.014),.19)
	hub(drum + Vector3.LEFT * .24,Vector3.LEFT,.128,.062)
	stack(.238,2.57,.066)
	hose([Vector3(.29,1.45,.28),Vector3(.32,1.38,.41),Vector3(.21,1.363,.421),tank - Vector3.UP * .24],.026)
	finish_part()
	rig_marker(part,"HoseTankExit",TANK_PORT - origin)
	var steam := MeshInstance3D.new()
	steam.name = "Exhaust"
	var wisp := QuadMesh.new()
	wisp.size = Vector2(.84,.84)
	wisp.center_offset = Vector3.UP * .42
	var mist := ShaderMaterial.new()
	mist.shader = load("res://visuals/WalkerExhaust.gdshader")
	wisp.material = mist
	steam.mesh = wisp
	steam.position = Vector3(.238,2.56,.18) - origin
	steam.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	part.add_child(steam)
	steam.owner = rig

	# The pressure manifold and its two rows of steel rotate as a single launcher.
	var pack := Vector3(-.358,1.51,.35)
	begin_part("MortarLift",pack)
	cylinder("steel",pack+Vector3.UP*.5,.103,.103,1.)
	cylinder("bronze",pack+Vector3.UP*.23,.142,.142,.46)
	for side: float in [-1.,1.]:
		var edge := pack + Vector3.RIGHT*.174*side
		beam("gunmetal",edge,edge+Vector3.UP,.082,.18)
		beam("brass",edge+Vector3.UP*.61,edge+Vector3.UP*.71,.105,.201)
	finish_part()
	begin_part("Mortar",pack)
	var rack := Basis(Vector3.RIGHT,-PI*.5)
	hub(pack,Vector3.LEFT,.165,.55)
	# Cast pressure chest, flanged accumulator and two return rams.
	box("iron",pack + rack.y * .39,Vector3(.48,.67,.255),rack)
	var drum_axis := pack + rack.y*.31
	rod("bronze",drum_axis-Vector3.RIGHT*.296,drum_axis+Vector3.RIGHT*.296,.201)
	for side: float in [-1.,1.]:
		var out := Vector3.RIGHT*side
		var flange := drum_axis+out*.241
		rod("brass",flange,flange+out*.048,.217)
		hub(drum_axis+out*.308,out,.132,.07)
		var ram := pack+out*.253
		piston(ram+rack.y*.44,ram+rack.y*.97,.079)
		var elbow := drum_axis+out*.181+rack.z*.26
		rod("bronze",elbow-rack.z*.13,elbow,.049)
		rod("bronze",elbow,elbow+rack.y*.421,.049)
		rod("bronze",elbow+rack.y*.421,elbow+rack.y*.421-rack.z*.146,.049)
		rod("brass",elbow+rack.y*.32,elbow+rack.y*.379,.068)
	# The steel face and dark sockets leave just the rebar tips exposed.
	box("gunmetal",pack+rack.y*.89,Vector3(.535,.44,.26),rack)
	box("steel",pack+rack.y*1.116,Vector3(.581,.057,.287),rack)
	for j in 2:
		for i in 5:
			var bore := pack+rack*Vector3((i-2)*.103,1.145,(j-.5)*.103)
			rod("soot",bore,bore+rack.y*.04,.051)
			if i == 2 and j == 1: continue
			var base := pack + rack * Vector3((i-2)*.083,0,(j-.5)*.089)
			var length := 1.20 + .045 * ((i * 3 + j) % 4)
			var tip := base + rack.y * length + rack.x * (i-2)*.023
			ribbed_steel(base.lerp(tip,.33),tip,.035,4)
	for h: float in [.14,.47,.991]:
		var width := .51 + h * .071
		var center := pack + rack.y * h
		for side: float in [-1.0,1.0]:
			box("brass",center + rack.x * side * width * .5, Vector3(.046,.083,.286),rack)
			box("team" if h > .9 else "bronze",center + rack.z * side * .132, Vector3(width,.235 if h > .9 else .083,.041),rack)
	finish_part()
	var mortar := part
	var mouth := pack + Vector3(0,.0445,-1.335)
	rig_marker(mortar,"Muzzle",mouth-pack)
	begin_part("Round",mouth)
	ribbed_steel(mouth+Vector3.BACK*.89,mouth,.04,4)
	finish_part()
	rig_reparent(part,mortar)
	mortar.basis = Basis(Vector3.RIGHT,.82)*Basis(Vector3.BACK,.15)*Basis(Vector3.RIGHT,PI*.5)
	mortar.scale = Vector3.ONE*1.05

func ribbed_steel(a: Vector3,b: Vector3,r: float, count: int) -> void:
	var axis := (b-a).normalized()
	var frame := Basis(Quaternion(Vector3.UP,axis))
	rod("gunmetal",a,b,r)
	for i in count:
		var pos := a.lerp(b,(i+.5)/count)
		cylinder("steel", pos, r*1.14, r*1.14, r*.50,frame * Basis(Vector3.RIGHT,.58))
	rod("steel", b, b + axis * .012,r*.94)

func walker_cab() -> void:
	begin_part("Head",Vector3(0,1.855,-.35))
	# Wide raked windscreen, lower vision panel, two side panes and skylight.
	var bottom := [Vector3(-.20,1.775,-.629),Vector3(.20,1.775,-.629),Vector3(.20,1.775,-.175),Vector3(-.20,1.775,-.175)]
	var belt := [Vector3(-.248,1.959,-.742),Vector3(.248,1.959,-.742),Vector3(.248,1.959,-.136),Vector3(-.248,1.959,-.136)]
	var roof := [Vector3(-.221,2.382,-.542),Vector3(.221,2.382,-.542),Vector3(.221,2.382,-.111),Vector3(-.221,2.382,-.111)]
	box("bronze",Vector3(0,1.768,-.397),Vector3(.449,.057,.507))
	box("soot",Vector3(0,2.128,-.158),Vector3(.435,.471,.045))
	box("amber",Vector3(0,2.131,-.185),Vector3(.278,.267,.017))
	chamfered("dark",Vector3(0,1.91,-.321),Vector2(.36,.312),Vector2(.214,.193),.25)
	for side in [-1.0,1.0]:
		var knee := Vector3(side*.059,2.005,-.459)
		beam("jacket",knee,Vector3(side*.045,2.024,-.367),.053,.051)
		beam("leather_pad",knee,Vector3(side*.082,1.91,-.511),.049,.053)
		var edge := Vector3(side*.214,2.155,-.193)
		box("bronze",edge,Vector3(.04,.44,.153))
		for d in [-.14,.0,.14]:
			box("gold",edge + Vector3(side*.024,d,0),Vector3.ONE*.023)
	seat_operator(Vector3(0,2.088,-.375))
	for i in 4:
		var k := (i+1)%4
		for row in [bottom,belt,roof]:
			beam("brass",row[i],row[k],.035,.038)
		beam("gold",belt[i]+Vector3.DOWN*.036,belt[k]+Vector3.DOWN*.036,.03,.034)
		for row in [bottom,roof]:
			beam("bronze",belt[i],row[i],.043,.043)
		box("gold",belt[i],Vector3.ONE*.048)
		beam("bronze",bottom[i],bottom[k],.062,.051)
		if i != 2:
			quad("glass",bottom[i],belt[i],belt[k],bottom[k])
			quad("glass",belt[i],roof[i],roof[k],belt[k])
	# Rear roof plate leaves the forward skylight open above the pilot.
	box("team",Vector3(0,2.382,-.237),Vector3(.425,.035,.235))
	quad("glass",roof[0],roof[0].lerp(roof[3],.45),roof[1].lerp(roof[2],.45),roof[1])
	var glazing := MeshInstance3D.new()
	glazing.name = "Glass"
	glazing.mesh = surfaces["glass"].commit()
	glazing.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	part.add_child(glazing)
	glazing.owner = rig
	surfaces.erase("glass")
	finish_part()

# Outboard knees leave the rail clear. Front and rear bogies share a low central frame.
const TAKA_AXLE := .78

func walker_leg(side: float, rear: bool) -> void:
	var out := Vector3.RIGHT * side
	var end := Vector3.BACK if rear else Vector3.FORWARD
	var hip := out * .36 + end * TAKA_AXLE + Vector3.UP * .865
	var knee := out * .94 + end * .63 + Vector3.UP * .555
	var ankle := out * .65 + end * .89 + Vector3.UP * .16
	var label := "LeftLeg" if side < 0 else "RightLeg"
	begin_part(("Rear" if rear else "") + label, hip)
	hub(hip, out, .188, .30)
	beam("iron", hip, knee, .305, .31)
	beam("gunmetal", hip.lerp(knee,.12)+Vector3.UP*.12, knee+Vector3.UP*.12, .345, .126)
	piston(hip-end*.146,knee-end*.146,.077)
	finish_part()
	var thigh := part
	begin_part("Shin", knee)
	hub(knee, out, .21, .36)
	gear(knee+out*.204,out,.147,16)
	beam("iron",knee,ankle,.315,.295)
	beam("bronze",knee.lerp(ankle,.12)+out*.125,knee.lerp(ankle,.89)+out*.125,.156,.25)
	piston(knee-out*.165,ankle-out*.165,.084)
	finish_part()
	var shin := part
	begin_part("Foot",ankle)
	hub(ankle,out,.127,.402)
	var sole := Vector3(ankle.x,.083,ankle.z)
	chamfered("gunmetal",sole,Vector2(.53,.53),Vector2(.396,.357),.166)
	for dx in [-.156, .0, .156]:
		var toe := sole + Vector3(dx,-.022,0) + end*.224
		chamfered("iron",toe,Vector2(.152,.312),Vector2(.12,.2),.122)
		box("steel",toe+end*.105,Vector3(.124,.042,.135),Basis(Vector3.RIGHT,.48*end.z))
	finish_part()
	rig_reparent(part,shin)
	rig_reparent(shin,thigh)

func walker_arm(side: float) -> void:
	var out := Vector3.RIGHT * side
	var shoulder := Vector3(.55 * side,1.871,-.029)
	var joint := shoulder + Vector3.DOWN * ARM_UPPER
	var wrist := joint + Vector3.DOWN * ARM_LOWER
	begin_part("LeftArm" if side < 0 else "RightArm",shoulder)
	beam("dark",shoulder,joint,.118,.128)
	for sign_z: float in [-1.0,1.0]:
		var offset := Vector3(0,0,sign_z*.083)
		piston(shoulder+offset,joint+offset,.056)
	finish_part()
	var upper := part
	begin_part("Elbow",joint)
	hub(joint,out,.124,.221)
	truss(joint,wrist,Vector3.FORWARD*.083,.048)
	piston(joint + out*.077,wrist + out*.069,.05)
	for t in [.16,.76]:
		box("brass",joint.lerp(wrist,t),Vector3(.174,.043,.233))
	box("team",joint.lerp(wrist,.85),Vector3(.174,.125,.219))
	hub(wrist,out,.081,.134)
	finish_part()
	var forearm := part
	if side < 0:
		begin_part("Slide",wrist)
		cylinder("steel",wrist+Vector3.DOWN*.5,.078,.078,1.)
		cylinder("bronze",wrist+Vector3.DOWN*.22,.098,.098,.44)
		finish_part()
		rig_reparent(part,forearm)
		begin_part("Hand",wrist)
		cylinder("bronze",wrist,.115,.13,.125)
		for i in 4:
			var turn := Basis(Vector3.UP,i*PI*.5)
			var tip := wrist+turn.x*.235
			box("gunmetal",wrist+turn.x*.14+Vector3.DOWN*.062,Vector3(.28,.092,.105),turn)
			box("steel",tip+Vector3.DOWN*.103,Vector3(.108,.06,.127),turn)
		finish_part()
		rig_reparent(part,forearm)
	else:
		rig_marker(forearm,"Hand",wrist - joint)
	part = forearm
	rig_reparent(part,upper)
	var reach := (LEFT_HANDLE if side < 0 else RIGHT_HANDLE) - shoulder
	var direction := reach.normalized()
	var pole := Vector3(side * .84,-.84,.22).slide(direction).normalized()
	var along := (ARM_UPPER*ARM_UPPER-ARM_LOWER*ARM_LOWER+reach.length_squared())/(2*reach.length())
	var bend := direction*along + pole*sqrt(ARM_UPPER*ARM_UPPER-along*along)
	upper.quaternion = Quaternion(Vector3.DOWN,bend.normalized())
	part.quaternion = upper.quaternion.inverse()*Quaternion(Vector3.DOWN,(reach-bend).normalized())

func walker_rail() -> void:
	begin_part("Rifle",RAIL)
	var center := Vector3(0,RAIL.y,-1.208)
	box("soot",center - Vector3.UP*.084,Vector3(.32,.099,1.698))
	# The rail turns over when raised. The lower skid becomes its top cover.
	for i in 3:
		var plate := center + Vector3(0,-.146,(i-1)*.44)
		box("gunmetal",plate,Vector3(.306,.06,.405))
		box("bronze",plate+Vector3.BACK*.145,Vector3(.326,.079,.061))
	box("bronze",RAIL,Vector3(.33,.266,.335))
	for side: float in [-1.0,1.0]:
		var out := Vector3.RIGHT * side
		box("gunmetal",center+out*.115,Vector3(.134,.20,1.67))
		box("team",center+out*.114+Vector3.UP*.107,Vector3(.105,.032,1.694))
		box("steel",center+out*.184,Vector3(.04,.119,1.32))
		for z in [-.65,-1.32,-1.91]:
			box("brass",Vector3(side*.129,RAIL.y,z),Vector3(.154,.247,.05))
		# Decorative side sprockets, a double row of links and the spinning silhouette.
		for z in [-.541,-.803]:
			gear(Vector3(side*.225,RAIL.y,z),out,.117,11)
		for h: float in [-.078,.078]:
			var row := center+out*.219+Vector3.UP*h
			beam("soot",row+FACE*.613,row-FACE*.653,.052,.054)
			for i in 11:
				box("bronze" if i%2 else "steel",row+Vector3.BACK*(.594-.116*i),Vector3(.044,.043,.1))
		var axle := Vector3(side*.296,RAIL.y,-1.99)
		beam("bronze",axle-Vector3.UP*.056,axle-out*.204-Vector3.UP*.056,.086,.075)
		cylinder("brass",axle,.069,.069,.20)
	for grip in [LEFT_HANDLE, RIGHT_HANDLE]:
		var handle := Vector3(0,grip.y,grip.z)
		for side: float in [-1.0,1.0]:
			var end := handle+Vector3.RIGHT*.144*side
			rod("steel",end,end+Vector3.DOWN*.15,.025)
			box("brass",end+Vector3.DOWN*.141,Vector3(.067,.064,.075))
		rod("steel",handle+Vector3.LEFT*.144,handle+Vector3.RIGHT*.144,.025)
		if grip == LEFT_HANDLE: continue # Left fingers travel with the sliding wrist.
		# Finger plates wrap the handle, with the wrist joint between them.
		for i in 4:
			var knuckle: Vector3 = grip+Vector3.RIGHT*(i-1.5)*.04
			box("bronze",knuckle+Vector3.UP*.04,Vector3(.035,.057,.129))
			box("brass",knuckle+FACE*.057,Vector3(.034,.085,.038))
	finish_part()
	var rail := part
	rig_marker(rail,"Muzzle",ROD_TIP-RAIL)
	rig_marker(rail,"LeftGrip",LEFT_HANDLE-RAIL)
	rig_marker(rail,"RightGrip",RIGHT_HANDLE-RAIL)
	rig_marker(rail,"HoseGunInlet",RAIL_PORT-RAIL)
	for side: float in [-1.0,1.0]:
		var axle := Vector3(side*.296,RAIL.y,-1.99)
		begin_part("LeftWheel" if side < 0 else "RightWheel",axle)
		gear(axle,Vector3.UP,.237,20)
		cylinder("iron",axle,.212,.212,.094)
		cylinder("bronze",axle+Vector3.UP*.052,.192,.192,.018)
		for i in 6:
			var spoke := Basis(Vector3.UP,TAU*i/6).x
			cylinder("soot",axle+Vector3.UP*.064+spoke*.133,.04,.04,.012)
		box("gold",axle+Vector3.UP*.071+FACE*.145,Vector3(.025,.012,.131))
		finish_part()
		rig_reparent(part,rail)
	begin_part("Rebar",ROD_TIP)
	ribbed_steel(ROD_TIP+Vector3.BACK*1.21,ROD_TIP,.043,7)
	finish_part()
	rig_reparent(part,rail)

func archer_legs() -> void:
	for side in [-1.0, 1.0]:
		var x: float = side * .235
		begin_part("LeftLeg" if side < 0 else "RightLeg", Vector3(x, 1.04, 0))
		chamfered("dark", Vector3(x, .71, 0), Vector2(.28, .29), Vector2(.32, .34), .67)
		chamfered("leather", Vector3(x, .26, -.055), Vector2(.32, .49), Vector2(.31, .31), .50)
		for y in [.34, .45]: box("warm", Vector3(x, y, -.015), Vector3(.326, .045, .34))
		box("dark", Vector3(x, .035, -.085), Vector3(.34, .07, .46))
		finish_part()

func build_ranger_base() -> void:
	begin_model("Rig")
	archer_legs()
	begin_part("Body", Vector3(0, 1.22, 0))
	chamfered("team", Vector3(0, 1.05, 0), Vector2(.79, .56), Vector2(.62, .43), .50)
	chamfered("team", Vector3(0, 1.62, 0), Vector2(.61, .45), Vector2(.80, .52), .73)
	# A short infantry coat and broad tank harness keep the human silhouette readable.
	chamfered("leather", Vector3(0, 1.59, .005), Vector2(.64, .47), Vector2(.76, .53), .47)
	for side in [-1.0, 1.0]:
		beam("dark", Vector3(side * .25, 1.91, -.25), Vector3(side * .23, 1.30, -.28), .115, .045)
		box("gold", Vector3(side * .24, 1.61, -.306), Vector3(.14, .11, .035))
		box("dark", Vector3(side * .24, 1.61, -.328), Vector3(.082, .055, .013))
		beam("leather", Vector3(side * .25, 1.92, -.24), Vector3(side * .25, 1.92, .34), .11, .07)
	chamfered("dark", Vector3(0, 1.26, 0), Vector2(.70, .52), Vector2(.70, .52), .11)
	box("gold", Vector3(-.17, 1.26, -.29), Vector3(.12, .10, .035))
	for side in [-1.0, 1.0]:
		chamfered("leather", Vector3(side * .36, 1.15, .02), Vector2(.20, .22), Vector2(.25, .24), .25)
		box("gold", Vector3(side * .36, 1.20, -.105), Vector3(.045, .055, .025))
	# One clearly visible pressure vessel replaces the quiver. The upper valve can be reached.
	box("dark", Vector3(0, 1.59, .31), Vector3(.55, .91, .16))
	cylinder("iron", Vector3(0, 1.62, .51), .255, .255, .84)
	cylinder("steel", Vector3(0, 2.08, .51), .16, .255, .14)
	cylinder("iron", Vector3(0, 1.14, .51), .255, .15, .13)
	for y in [1.29, 1.91]:
		cylinder("gold", Vector3(0, y, .51), .274, .274, .095)
		box("dark", Vector3(0, y, .795), Vector3(.10, .075, .025))
	cylinder("dark", Vector3(0, 2.19, .51), .09, .11, .09)
	beam("gold", Vector3(0, 2.19, .51), Vector3(-.36, 2.19, .31), .075, .075)
	beam("gold", Vector3(-.36, 2.19, .31), Vector3(-.36, 1.96, .31), .075, .075)
	cylinder("iron", Vector3(-.36, 1.96, .31), .125, .115, .10)
	cylinder("gold", Vector3(-.36, 2.025, .31), .095, .095, .045)
	# A rear-facing pressure gauge and right-side hose union make the mechanism legible.
	var forward_axis := Basis(Vector3.RIGHT, PI * .5)
	cylinder("gold", Vector3(.16, 2.09, .68), .105, .105, .065, forward_axis)
	cylinder("linen", Vector3(.16, 2.09, .72), .083, .083, .014, forward_axis)
	beam("dark", Vector3(.16, 2.09, .732), Vector3(.12, 2.145, .732), .015, .012)
	beam("gold", Vector3(.22, 1.90, .51), Vector3(.31, 1.90, .44), .09, .09)
	finish_part()
	archer_marker(part, "PumpButton", Vector3(-.36, 2.052, .31))
	archer_marker(part, "HoseTankExit", Vector3(.31, 1.90, .44))
	begin_part("Head", Vector3(0, 2.10, 0))
	cylinder("skin", Vector3(0, 2.10, 0), .17, .18, .23)
	chamfered("skin", Vector3(0, 2.30, -.025), Vector2(.40, .34), Vector2(.48, .39), .37)
	chamfered("hair", Vector3(0, 2.47, .055), Vector2(.51, .43), Vector2(.48, .41), .14)
	# Brass-rimmed goggles and a low leather service cap, without a heroic oversized crest.
	chamfered("leather", Vector3(0, 2.57, .025), Vector2(.61, .54), Vector2(.53, .48), .22)
	chamfered("dark", Vector3(0, 2.46, -.045), Vector2(.63, .62), Vector2(.63, .62), .07)
	box("leather", Vector3(0, 2.435, -.35), Vector3(.55, .055, .23), Basis(Vector3.RIGHT, -.1))
	box("gold", Vector3(0, 2.565, -.253), Vector3(.10, .09, .025))
	for side in [-1.0, 1.0]:
		cylinder("gold", Vector3(side * .13, 2.36, -.25), .112, .112, .07, forward_axis)
		cylinder("dark", Vector3(side * .13, 2.36, -.292), .085, .085, .018, forward_axis)
		box("steel", Vector3(side * .13 - .023, 2.386, -.308), Vector3(.036, .032, .012))
		box("leather", Vector3(side * .25, 2.36, -.005), Vector3(.035, .075, .35))
	box("gold", Vector3(0, 2.36, -.285), Vector3(.065, .035, .045))
	chamfered("skin", Vector3(0, 2.27, -.25), Vector2(.075, .13), Vector2(.065, .07), .12)
	box("hair", Vector3(0, 2.18, -.209), Vector3(.18, .035, .022))
	chamfered("linen", Vector3(0, 2.05, -.005), Vector2(.54, .46), Vector2(.44, .40), .13)
	finish_part()
	# The gun is independent of either arm: both hands follow its grip markers, and the left
	# hand can leave the forestock to press the tank valve while the right hand keeps hold.
	begin_part("Rifle", Vector3(.13, 1.68, -.40))
	chamfered("wood", Vector3(.13, 1.65, -.045), Vector2(.17, .40), Vector2(.19, .40), .20)
	box("gold", Vector3(.13, 1.65, .16), Vector3(.19, .235, .045))
	beam("wood", Vector3(.13, 1.65, -.13), Vector3(.13, 1.72, -.46), .15, .16)
	box("iron", Vector3(.13, 1.74, -.38), Vector3(.205, .16, .30))
	box("gold", Vector3(.244, 1.74, -.37), Vector3(.035, .12, .23))
	box("dark", Vector3(.13, 1.62, -.30), Vector3(.10, .105, .12))
	box("gold", Vector3(.13, 1.58, -.29), Vector3(.075, .025, .17))
	box("wood", Vector3(.13, 1.69, -.74), Vector3(.15, .12, .58))
	cylinder("dark", Vector3(.13, 1.78, -.98), .073, .073, 1.20, forward_axis)
	for z in [-.48, -.79, -1.07, -1.53]:
		cylinder("gold", Vector3(.13, 1.78, z), .086, .086, .055, forward_axis)
	cylinder("iron", Vector3(.13, 1.78, -1.61), .10, .10, .10, forward_axis)
	cylinder("dark", Vector3(.13, 1.78, -1.666), .071, .071, .012, forward_axis)
	box("gold", Vector3(.13, 1.895, -1.48), Vector3(.035, .10, .05))
	box("iron", Vector3(.13, 1.87, -.49), Vector3(.12, .065, .06))
	# The little pressure chamber below the lock is distinct from the long musket barrel.
	cylinder("gold", Vector3(.25, 1.68, -.44), .072, .072, .24, forward_axis)
	beam("gold", Vector3(.25, 1.68, -.32), Vector3(.29, 1.65, -.24), .075, .075)
	finish_part()
	archer_marker(part, "Muzzle", Vector3(.13, 1.78, -1.68))
	archer_marker(part, "LeftGrip", Vector3(.02, 1.66, -.70))
	archer_marker(part, "RightGrip", Vector3(.21, 1.65, -.25))
	archer_marker(part, "HoseGunInlet", Vector3(.29, 1.65, -.24))
	for side in [-1.0, 1.0]:
		var x: float = side * .45
		begin_part("LeftArm" if side < 0 else "RightArm", Vector3(x, 1.81, 0))
		chamfered("team", Vector3(x, 1.61, 0), Vector2(.22, .25), Vector2(.30, .32), .40)
		chamfered("leather", Vector3(x, 1.80, 0), Vector2(.30, .32), Vector2(.32, .34), .13)
		finish_part()
		var shoulder := part
		begin_part("Elbow", Vector3(x, 1.38, 0))
		chamfered("team", Vector3(x, 1.23, 0), Vector2(.19, .22), Vector2(.23, .25), .30)
		chamfered("leather", Vector3(x, 1.045, 0), Vector2(.22, .24), Vector2(.22, .24), .13)
		box("gold", Vector3(x, 1.085, -.13), Vector3(.21, .035, .022))
		chamfered("warm", Vector3(x, .935, -.005), Vector2(.18, .22), Vector2(.20, .23), .15)
		finish_part()
		part.owner = null
		part.get_node("Mesh").owner = null
		part.reparent(shoulder, false)
		part.owner = rig
		part.get_node("Mesh").owner = rig
		part.position = Vector3(0, -.43, 0)
		var hand := Marker3D.new()
		hand.name = "Hand"
		hand.position = Vector3(0, -.47, 0)
		part.add_child(hand)
		hand.owner = rig
		archer_rest_arm(shoulder, part, Vector3(.02, 1.66, -.70) if side < 0 else Vector3(.21, 1.65, -.25), side)
	archer_hose()
	save_model("res://units/models/ArcherRig.tscn")

# Archer-only helpers intentionally leave the shared knight/workshop primitives unchanged.
func archer_marker(parent: Node3D, marker_name: String, world_position: Vector3) -> void:
	var marker := Marker3D.new()
	marker.name = marker_name
	marker.position = world_position - parent.position
	parent.add_child(marker)
	marker.owner = rig

func archer_rest_arm(shoulder: Node3D, elbow: Node3D, destination: Vector3, side: float) -> void:
	var reach := destination - shoulder.position
	var distance := minf(reach.length(), .899)
	var direction := reach.normalized()
	var bend := Vector3(side * .65, -.9, .15)
	bend = (bend - direction * bend.dot(direction)).normalized()
	var along := (.43 * .43 - .47 * .47 + distance * distance) / (2.0 * distance)
	var height := sqrt(maxf(0.0, .43 * .43 - along * along))
	var upper := direction * along + bend * height
	shoulder.quaternion = Quaternion(Vector3.DOWN, upper.normalized())
	var lower_local := shoulder.basis.inverse() * (reach - upper)
	elbow.quaternion = Quaternion(Vector3.DOWN, lower_local.normalized())

func archer_hose(start := Vector3(.31, 1.90, .44), end := Vector3(.29, 1.65, -.24)) -> void:
	var hose := Node3D.new()
	hose.name = "Hose"
	rig.add_child(hose)
	hose.owner = rig
	# The twelve baked cylinders are reused by the animation, following both live endpoints.
	var hose_material := StandardMaterial3D.new()
	hose_material.resource_name = "pneumatic_hose_rubber"
	hose_material.albedo_color = Color("242925")
	hose_material.roughness = .93
	var hose_mesh := CylinderMesh.new()
	hose_mesh.top_radius = .033
	hose_mesh.bottom_radius = .033
	hose_mesh.height = 1
	hose_mesh.radial_segments = 6
	hose_mesh.material = hose_material
	var points: Array[Vector3] = []
	for i in range(13):
		var t := float(i) / 12.0
		points.append(start.bezier_interpolate(Vector3(.83, 1.68, .42), Vector3(.80, 1.19, -.14), end, t))
	for i in range(12):
		var segment := MeshInstance3D.new()
		segment.name = "Segment%d" % i
		segment.mesh = hose_mesh
		var direction := points[i + 1] - points[i]
		segment.position = (points[i + 1] + points[i]) * .5
		segment.quaternion = Quaternion(Vector3.UP, direction.normalized())
		segment.scale.y = direction.length() * 1.025
		hose.add_child(segment)
		segment.owner = rig
