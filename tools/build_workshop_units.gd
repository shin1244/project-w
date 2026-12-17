extends "res://tools/build_tier_one_units.gd"
## Original articulated brass / iron machines. Forward -Z, ground Y=0.
## Run with a real renderer (a hidden window is fine); MultiMesh buffers cannot
## be serialized by Godot's headless dummy renderer. Per-unit flags preserve the other rig.

# Separate palettes keep the two machines' finishes independent.
const FLAME_PALETTE := {
	"steel": Color("414b4b"), "edge": Color("7d7869"), "iron": Color("2b3232"),
	"dark": Color("151a19"), "gold": Color("4b5345"), "linen": Color("a29776"),
	"team": Color("798276"), "rust": Color("815b3e"), "soot": Color("101312"),
	"ember": Color("d98434"),
}
var flame_palette := false
func _initialize() -> void:
	if DisplayServer.get_name() == "headless":
		push_error("Workshop track bake requires a real renderer: omit --headless and use --rendering-method gl_compatibility.")
		quit(1)
		return
	for key in ["neutral", "team"]:
		var mat := StandardMaterial3D.new()
		mat.resource_name = "team_cloth" if key == "team" else "machine_vertex_colors"
		mat.vertex_color_use_as_albedo = true
		mat.vertex_color_is_srgb = true
		mat.albedo_color = Color("477491") if key == "team" else Color.WHITE
		mat.roughness = .56
		mat.metallic = .22
		materials[key] = mat
	for key in ["flame_neutral", "flame_team", "flame_glow"]:
		var mat := StandardMaterial3D.new()
		mat.resource_name = "team_cloth" if key == "flame_team" else key
		mat.vertex_color_use_as_albedo = true
		mat.vertex_color_is_srgb = true
		mat.albedo_color = Color("477491") if key == "flame_team" else Color.WHITE
		mat.roughness = .88
		mat.metallic = .12
		if key == "flame_glow":
			mat.emission_enabled = true
			mat.emission = Color("ad3d0b")
			mat.emission_energy_multiplier = .65
		materials[key] = mat
	var args := OS.get_cmdline_user_args()
	if "--artillery-only" not in args:
		flame_palette = true
		build_flame()
		flame_palette = false
	if "--flame-only" not in args:
		build_artillery()
	print("PASS: baked " + ("SteamArtillery only" if "--artillery-only" in args else "FlameAutomaton only" if "--flame-only" in args else "FlameAutomaton and SteamArtillery"))
	quit()

func surface(key: String) -> SurfaceTool:
	if not flame_palette and key != "polished": return super.surface(key)
	var category := "flame_team" if key == "team" else "flame_glow" if key == "ember" else "flame_neutral"
	if key == "polished": category = key
	if not surfaces.has(category):
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		st.set_material(materials[category])
		surfaces[category] = st
	return surfaces[category]

func triangle(key: String, a: Vector3, b: Vector3, c: Vector3) -> void:
	if not flame_palette:
		super.triangle(key, a, b, c)
		return
	var st := surface(key)
	var normal := (b-a).cross(c-a).normalized()
	for vertex in [a, c, b]:
		st.set_normal(normal)
		st.set_color(FLAME_PALETTE.get(key, Color.WHITE))
		st.add_vertex(vertex-origin)

func primitive(key: String, mesh: Mesh, center: Vector3, basis := Basis.IDENTITY) -> void:
	if not flame_palette:
		super.primitive(key, mesh, center, basis)
		return
	var data := mesh.surface_get_arrays(0)
	var vertices: PackedVector3Array = data[Mesh.ARRAY_VERTEX]
	var normals: PackedVector3Array = data[Mesh.ARRAY_NORMAL]
	var indices: PackedInt32Array = data[Mesh.ARRAY_INDEX]
	var st := surface(key)
	for i in indices:
		st.set_normal((basis * normals[i]).normalized())
		st.set_color(FLAME_PALETTE.get(key, Color.WHITE))
		st.add_vertex(basis * vertices[i] + center-origin)

func sphere(key: String, center: Vector3, radius: float, scale_y := 1.0) -> void:
	var mesh := SphereMesh.new()
	mesh.radius = radius
	mesh.height = radius * 2.0
	mesh.radial_segments = 12
	mesh.rings = 6
	primitive(key, mesh, center, Basis.from_scale(Vector3(1, scale_y, 1)))

func tube(key: String, a: Vector3, b: Vector3, radius: float) -> void:
	cylinder(key, (a + b) * .5, radius, radius, a.distance_to(b), Basis(Quaternion(Vector3.UP, (b-a).normalized())))

func wheel(center: Vector3, radius: float, width: float, teeth := true) -> void:
	var axis := Basis(Vector3.FORWARD, PI * .5)
	cylinder("dark", center, radius, radius, width, axis)
	cylinder("gold", center, radius * .72, radius * .72, width + .035, axis)
	cylinder("iron", center, radius * .46, radius * .46, width + .055, axis)
	cylinder("gold", center, radius * .18, radius * .18, width + .08, axis)
	for i in range(8):
		var angle := i * TAU / 8.0
		var radial := Vector3(0, cos(angle), sin(angle))
		box("gold", center + radial * radius * .55, Vector3(width + .04, radius * .54, .045), Basis(Vector3.RIGHT, angle))
		if teeth: box("iron", center + radial * radius, Vector3(width, radius * .25, radius * .25), Basis(Vector3.RIGHT, angle))

func ring_rivets(y: float, radius: float) -> void:
	for i in range(12):
		var angle := i * TAU / 12.0
		sphere("edge", Vector3(sin(angle) * radius, y, cos(angle) * radius), .032)

func marker(parent_path: String, marker_name: String, position: Vector3) -> void:
	var parent := rig.get_node(parent_path)
	var node := Marker3D.new()
	node.name = marker_name
	node.position = position
	parent.add_child(node)
	node.owner = rig

func nest(child_name: String, parent_name: String) -> void:
	var child: Node3D = rig.get_node(child_name)
	var parent: Node3D = rig.get_node(parent_name)
	child.position -= parent.position
	clear_owner_recursive(child)
	rig.remove_child(child)
	parent.add_child(child)
	set_owner_recursive(child)

func set_owner_recursive(node: Node) -> void:
	node.owner = rig
	for child in node.get_children(): set_owner_recursive(child)

func clear_owner_recursive(node: Node) -> void:
	node.owner = null
	for child in node.get_children(): clear_owner_recursive(child)

func plate(key: String, points: Array, front: float, back: float) -> void:
	var center := Vector2.ZERO
	for p: Vector2 in points: center += p
	center /= points.size()
	for i in range(points.size()):
		var a: Vector2 = points[i]
		var b: Vector2 = points[(i + 1) % points.size()]
		triangle(key, Vector3(center.x, center.y, front), Vector3(b.x, b.y, front), Vector3(a.x, a.y, front))
		triangle(key, Vector3(center.x, center.y, back), Vector3(a.x, a.y, back), Vector3(b.x, b.y, back))
		quad(key, Vector3(a.x, a.y, front), Vector3(b.x, b.y, front), Vector3(b.x, b.y, back), Vector3(a.x, a.y, back))


func track_armour(x: float, points: Array) -> void:
	# Narrow side plates follow the triangular running gear, leaving its wheels visible.
	var middle := Vector2.ZERO
	for p: Vector2 in points: middle += p
	middle /= points.size()
	for i in range(points.size()):
		var a: Vector2 = points[i]
		var b: Vector2 = points[(i+1) % points.size()]
		for side in [-1.0, 1.0]:
			var va := Vector3(x + side*.105, a.x, a.y)
			var vb := Vector3(x + side*.105, b.x, b.y)
			triangle("gold", Vector3(x + side*.105, middle.x, middle.y), va if side > 0 else vb, vb if side > 0 else va)
		quad("iron", Vector3(x-.105,a.x,a.y), Vector3(x+.105,a.x,a.y), Vector3(x+.105,b.x,b.y), Vector3(x-.105,b.x,b.y))

func flame_track(side: float) -> void:
	var x: float = side*.70
	var track_name := "LeftTrack" if side < 0 else "RightTrack"
	begin_part(track_name, Vector3(x, 0, 0))
	track_armour(x, [Vector2(.29,-.57), Vector2(.80,-.54), Vector2(.35,.61)])
	beam("iron", Vector3(x,.29,-.56), Vector3(x,.25,.65), .21, .14)
	for z in [-.46, -.10, .28, .65]:
		wheel(Vector3(x,.24,z), .145, .26, false)
	for p in [Vector2(.36,-.49), Vector2(.65,-.50), Vector2(.41,.26)]:
		sphere("edge", Vector3(x+side*.12,p.x,p.y), .026)
	# Rust traces on the armour do not alter the mechanical silhouette.
	beam("rust", Vector3(x+side*.115,.74,-.50), Vector3(x+side*.115,.41,.35), .022, .022)
	finish_part()
	var track := part
	var path := Path3D.new()
	path.name = "TrackPath"
	path.curve = Curve3D.new()
	path.curve.bake_interval = .018
	# Bottom runs rear -> front; negate travel distance to roll against the ground.
	for point in [Vector3(0,.045,.72), Vector3(0,.045,-.64), Vector3(0,.20,-.85),
		Vector3(0,.87,-.72), Vector3(0,1.02,-.53), Vector3(0,.32,.84), Vector3(0,.15,.90), Vector3(0,.045,.72)]:
		path.curve.add_point(point)
	track.add_child(path)
	path.owner = rig
	var length := path.curve.get_baked_length()
	var count := 38
	var shoe := BoxMesh.new()
	shoe.size = Vector3(.34,.09,length/count*.94)
	var tread_material := StandardMaterial3D.new()
	tread_material.resource_name = "flame_tread_iron"
	tread_material.vertex_color_use_as_albedo = true
	tread_material.vertex_color_is_srgb = true
	tread_material.roughness = .92
	tread_material.metallic = .16
	shoe.material = tread_material
	var belt := MultiMeshInstance3D.new()
	belt.name = "Belt"
	belt.multimesh = MultiMesh.new()
	belt.multimesh.transform_format = MultiMesh.TRANSFORM_3D
	belt.multimesh.use_colors = true
	belt.multimesh.instance_count = count
	belt.multimesh.mesh = shoe
	for i in range(count):
		var d := i * length / count
		var p := path.curve.sample_baked(d)
		var tangent := (path.curve.sample_baked(fposmod(d+.025,length)) - path.curve.sample_baked(fposmod(d-.025,length))).normalized()
		belt.multimesh.set_instance_transform(i, Transform3D(Basis(Vector3.RIGHT,-atan2(tangent.y,tangent.z)),p))
		belt.multimesh.set_instance_color(i, Color("434a46") if i % 5 != 0 else Color("5b5041"))
	track.add_child(belt)
	belt.owner = rig

func build_flame() -> void:
	begin_model("Rig")
	begin_part("Body", Vector3(0, 1.15, 0))
	cylinder("iron", Vector3(0, .65, 0), .54, .47, .26)
	cylinder("gold", Vector3(0, 1.18, 0), .54, .54, 1.05)
	for y in [.72, 1.02, 1.64]:
		cylinder("iron", Vector3(0, y, 0), .565, .565, .09)
		ring_rivets(y, .574)
	for side in [-1.0, 1.0]:
		box("team", Vector3(side * .37, 1.41, -.424), Vector3(.105, .24, .07), Basis(Vector3.UP, side * -.35))
		beam("iron", Vector3(side * .41, 1.10, .02), Vector3(side * .67, .53, .02), .19, .24)
		cylinder("iron", Vector3(side * .28, 1.15, .56), .18, .18, .81)
		cylinder("gold", Vector3(side * .28, 1.53, .56), .14, .18, .17)
		tube("rust", Vector3(side * .28, 1.6, .56), Vector3(side * .28, 1.91, .56), .065)
		tube("soot", Vector3(side * .28, 1.83, .56), Vector3(side * .28, 1.96, .56), .075)
		tube("soot", Vector3(side * .28, 1.91, .56), Vector3(side * .28, 1.91, .36), .065)
		# Irregular drips below the rear exhaust seam.
		box("soot", Vector3(side*.28, 1.42, .744), Vector3(.085,.34,.018))
		box("soot", Vector3(side*.33, 1.36, .734), Vector3(.045,.21,.015))
	plate("soot", [Vector2(-.23,1.62),Vector2(.15,1.65),Vector2(.27,1.43),Vector2(.18,1.06),Vector2(.04,1.12),Vector2(-.17,.99),Vector2(-.27,1.28)], -.551, -.542)
	plate("rust", [Vector2(-.23,.77),Vector2(-.05,.79),Vector2(-.09,.73),Vector2(-.25,.72)], -.57,-.554)
	box("soot",Vector3(-.11,1.77,-.535),Vector3(.13,.20,.025))
	# Furnace vent and pressure gauge leave a clear mechanical front silhouette.
	box("dark", Vector3(0, .85, -.55), Vector3(.34, .22, .05))
	box("ember", Vector3(0, .85, -.58), Vector3(.28, .115, .012))
	for x in [-.12, -.04, .04, .12]: box("iron", Vector3(x, .85, -.595), Vector3(.035, .19, .025))
	cylinder("iron", Vector3(.28, 1.61, -.44), .13, .13, .07, Basis(Vector3.RIGHT, PI*.5))
	cylinder("linen", Vector3(.28, 1.61, -.487), .10, .10, .015, Basis(Vector3.RIGHT, PI*.5))
	beam("dark", Vector3(.28, 1.61, -.505), Vector3(.32, 1.67, -.505), .016, .016)
	finish_part()
	begin_part("Head", Vector3(0, 1.75, 0))
	cylinder("iron", Vector3(0, 1.76, 0), .54, .54, .11)
	sphere("steel", Vector3(0, 1.79, 0), .52, .78)
	cylinder("gold", Vector3(0, 1.8, 0), .535, .535, .06)
	box("soot", Vector3(.13,1.83,-.495), Vector3(.12,.13,.035))
	box("soot", Vector3(.20,1.85,-.477), Vector3(.05,.20,.03))
	box("iron", Vector3(-.12, 1.99, -.412), Vector3(.48, .19, .14))
	box("dark", Vector3(-.12, 1.99, -.49), Vector3(.39, .11, .035))
	box("ember", Vector3(-.16, 1.99, -.512), Vector3(.16, .046, .02))
	cylinder("gold", Vector3(0, 2.17, .04), .09, .13, .15)
	finish_part()
	begin_part("Nozzle", Vector3(0, 1.31, -.47))
	tube("iron", Vector3(0, 1.31, -.46), Vector3(0, 1.31, -.92), .19)
	tube("rust", Vector3(0, 1.31, -.64), Vector3(0, 1.31, -.79), .155)
	tube("soot", Vector3(0, 1.31, -.79), Vector3(0, 1.31, -.935), .167)
	tube("dark", Vector3(0, 1.31, -.94), Vector3(0, 1.31, -.955), .115)
	for side in [-1.0, 1.0]: tube("rust", Vector3(side*.16, 1.23, -.48), Vector3(side*.16, 1.23, -.86), .033)
	finish_part()
	marker("Nozzle", "Muzzle", Vector3(0, 0, -.50))
	for side in [-1.0, 1.0]:
		flame_track(side)
		begin_part("LeftWheel" if side < 0 else "RightWheel", Vector3(side*.70, .80, -.55))
		wheel(origin, .19, .28)
		finish_part()
	marker("Body", "SteamLeft", Vector3(-.28, .80, .55))
	marker("Body", "SteamRight", Vector3(.28, .80, .55))
	save_model("res://units/models/FlameAutomatonRig.tscn")

func artillery_node(node_name: String, parent_path: String, position := Vector3.ZERO) -> Node3D:
	var node := Node3D.new()
	node.name = node_name
	(rig if parent_path.is_empty() else rig.get_node(parent_path)).add_child(node)
	node.owner = rig
	node.position = position
	return node

func attach_artillery_part(parent_path: String, position := Vector3.ZERO) -> void:
	finish_part()
	if not parent_path.is_empty():
		clear_owner_recursive(part)
		rig.remove_child(part)
		rig.get_node(parent_path).add_child(part)
		set_owner_recursive(part)
	part.position = position

const LONG := Basis(Vector3.RIGHT, PI / 2)
const ACROSS := Basis(Vector3.FORWARD, PI / 2)
const PIVOT := Vector3(0, .67, -.39)

# Use the shared rust mask but keep clean steel reflective. Only broad polished
# chamfers get the low roughness range, with a rougher fallback in smaller mips.
func artillery_finish() -> void:
	vertex_palette = PALETTE.duplicate()
	vertex_palette.merge({
		"iron": Color("595853"), "gunmetal": Color("787e80"), "steel": Color("90999b"),
		"brass": Color("988575"), "bronze": Color("796254"), "dark": Color("262525"),
		"hazard": Color("ffc43e"), "polished": Color("bec2bf"), "amber": Color("efe0bc")
	}, true)
	occlusion_strength = .88
	var base: StandardMaterial3D = materials["neutral"]
	var response := base.roughness_texture.get_image()
	var edge := response.duplicate() as Image
	for y in response.get_height():
		for x in response.get_width():
			var wear := clampf((response.get_pixel(x,y).g * .70 - .45) / .25, 0, 1)
			var metal := lerpf(.97, .86, wear)
			response.set_pixel(x,y,Color(1,lerpf(.45,.75,wear),metal))
			edge.set_pixel(x,y,Color(1,lerpf(.30,.75,wear * wear),metal))
	response.generate_mipmaps()
	edge.generate_mipmaps()
	var bytes := edge.get_data()
	for i in range(edge.get_mipmap_offset(1)+1, bytes.size(), 3):
		bytes[i] = maxi(bytes[i], 115)
	edge.set_data(edge.get_width(),edge.get_height(),true,Image.FORMAT_RGB8,bytes)
	var common := ImageTexture.create_from_image(response)
	materials["polished"] = base.duplicate()
	for key in ["neutral","team","polished"]:
		var mat: StandardMaterial3D = materials[key]
		if key != "team": mat.metallic = 1
		mat.roughness = 1
		mat.roughness_texture = ImageTexture.create_from_image(edge) if key == "polished" else common
		mat.metallic_texture = common

# Keep the bevel and adjoining sections on the same circular profile.
func cylinder(key: String, center: Vector3, top: float, bottom: float, height: float, basis := Basis.IDENTITY) -> void:
	if flame_palette or maxf(top,bottom) < .175:
		super.cylinder(key,center,top,bottom,height,basis)
		return
	var mesh := CylinderMesh.new()
	mesh.top_radius = top
	mesh.bottom_radius = bottom
	mesh.height = height
	mesh.radial_segments = 24
	primitive(key,mesh,center,basis)

func collar(key: String, center: Vector3, r: float, width: float) -> void:
	var bevel := minf(width * .3, .035)
	cylinder(key, center, r, r, width - 2 * bevel, LONG)
	for side in [-1,1]:
		var axis := LONG if side > 0 else Basis(Vector3.RIGHT,-PI/2)
		cylinder("polished", center + axis.y * ((width - bevel)*.5), r - bevel, r, bevel, axis)

func stabilizers() -> void:
	for side in [-1,1]:
		for end in [-1,1]:
			var path := "Hull/Jack" + ("L" if side < 0 else "R") + ("Front" if end < 0 else "Rear")
			artillery_node(path.get_file(),"Hull",Vector3(side*.61,.23,end*1.68))
			begin_part("Ram",Vector3.ZERO)
			cylinder("steel",Vector3.ZERO,.073,.073,1)
			cylinder("iron",Vector3(0,-.19,0),.119,.119,.62)
			cylinder("bronze",Vector3(0,.10,0),.131,.131,.10)
			attach_artillery_part(path)
			begin_part("Shoe",Vector3.ZERO)
			chamfered("iron",Vector3(0,.055,0),Vector2(.42,.43),Vector2(.34,.36),.11)
			cylinder("gunmetal",Vector3(0,.133,0),.105,.15,.085)
			attach_artillery_part(path,Vector3(side*.24,-.51,end*.18))

# Theo Jansen's linkage in his published proportions; units/JansenLinkage.cs solves the same pins every frame.
const JANSEN := {"a":38.0,"b":41.5,"c":39.3,"d":40.1,"e":55.8,"f":39.4,"g":36.7,"h":65.7,"i":49.0,"j":50.0,"k":61.9,"l":7.8,"m":15.0}
# Jansen units to rig units, and the pad depth below the foot pin. Must match SteamArtilleryPose (LegScale, LegPad).
const LEG_SCALE := .013
const LEG_PAD := .09
# Clear of the traverse ring teeth that stick out over the flanks.
const LEG_SIDE_X := .86
const LEG_CRANK_Z := [-.9,.9]
# Outward offset of each rod layer from the hull side; the mirrored leg of a pair sits outside the first.
const LEG_LAYERS := {"frame":-.02,"crank":.05,"inner":.13,"outer":.22}
const LEG_MIRROR_OFFSET := .25

func circle_meet(p0: Vector2, r0: float, p1: Vector2, r1: float, sign_value: float) -> Vector2:
	var delta := p1-p0
	var distance := delta.length()
	var along := (r0*r0-r1*r1+distance*distance)/(2.0*distance)
	var height := sqrt(maxf(0.0,r0*r0-along*along))
	var unit := delta/distance
	return p0+unit*along+Vector2(-unit.y,unit.x)*(sign_value*height)

func jansen_pins(angle: float) -> Dictionary:
	var k := JANSEN
	var pins := {"O":Vector2.ZERO,"A":Vector2(cos(angle),sin(angle))*k.m,"B":Vector2(-k.a,-k.l)}
	pins.C = circle_meet(pins.A,k.j,pins.B,k.b,-1)
	pins.D = circle_meet(pins.A,k.k,pins.B,k.c,1)
	pins.E = circle_meet(pins.B,k.d,pins.C,k.e,1)
	pins.F = circle_meet(pins.E,k.f,pins.D,k.g,-1)
	pins.G = circle_meet(pins.F,k.h,pins.D,k.i,-1)
	return pins

func jansen_lowest_foot() -> float:
	var lowest := 0.0
	for i in range(360): lowest = minf(lowest,jansen_pins(i*TAU/360.0).G.y)
	return lowest

# The crank axle height that puts the lowest pad on the ground.
func leg_crank_height() -> float:
	return -jansen_lowest_foot()*LEG_SCALE+LEG_PAD

# Turning +Z about X onto the rod direction, as SteamArtilleryPose does every frame.
func rod_angle(from: Vector3, to: Vector3) -> float:
	return atan2(-(to.y-from.y),to.z-from.z)

func leg_pin(x: float, at: Vector3) -> void:
	cylinder("dark",at,.09,.09,.095,ACROSS)
	cylinder("polished",at+Vector3(sign(x)*.012,0,0),.05,.05,.12,ACROSS)

# Plate rods 0.11 wide: Jansen bars are thin in life, but thin bars stair-step at match zoom.
func leg_rod(key: String, length: float, x: float) -> void:
	box(key,Vector3(x,0,length*.5),Vector3(.065,.11,length))
	for z in [0.0,length]: leg_pin(x,Vector3(x,0,z))

# One broad warning band per leg: finer repeated stripes turned into flickering specks at match zoom.
func striped_bar(from: Vector3, to: Vector3) -> void:
	beam("steel",from,to,.065,.11)
	var mid: Vector3 = from.lerp(to,.5)
	var span := (to-from)*.16
	beam("hazard",mid-span,mid+span,.076,.122)

# A rigid triangle (two Jansen bars and their web plate) with its first edge along +Z.
# a: first pin to second, b: first to third, c: second to third.
func leg_triangle(a_len: float, b_len: float, c_len: float, chirality: float, x: float, stripes: bool) -> void:
	var z3 := (b_len*b_len+a_len*a_len-c_len*c_len)/(2.0*a_len)
	var y3 := chirality*sqrt(maxf(0.0,b_len*b_len-z3*z3))
	var p1 := Vector3(x,0,0)
	var p2 := Vector3(x,0,a_len)
	var p3 := Vector3(x,y3,z3)
	var centroid := (p1+p2+p3)/3.0
	var web := []
	for p in [p1,p2,p3]: web.append(p+(centroid-p).normalized()*.07)
	for face_x in [-.02,.02]:
		var o := Vector3(face_x,0,0)
		# Both windings: the web reads from either side of the leg.
		triangle("iron",web[0]+o,web[1]+o,web[2]+o)
		triangle("iron",web[0]+o,web[2]+o,web[1]+o)
	beam("steel",p1,p2,.065,.11)
	beam("steel",p1,p3,.065,.11)
	if stripes: striped_bar(p2,p3)
	else: beam("steel",p2,p3,.065,.11)
	for p in [p1,p2,p3]: leg_pin(x,p)

func artillery_leg(side: float, index: int) -> void:
	# 0/1 share the front crank, 2/3 the rear one. The odd leg is the mirror image reaching backward,
	# as on a Strandbeest: one crank pin drives a front-reaching and a rear-reaching leg.
	var label := ("Left" if side < 0 else "Right") + str(index)
	var path := "Legs/" + label
	var mirrored := index % 2 == 1
	artillery_node(label,"Legs",Vector3(side*LEG_SIDE_X,leg_crank_height(),LEG_CRANK_Z[index/2]))
	var base := LEG_MIRROR_OFFSET if mirrored else 0.0
	var mz := -1.0 if mirrored else 1.0
	var k := JANSEN
	var pins := jansen_pins(0.0)
	var at := {}
	for pin in pins: at[pin] = Vector3(0,pins[pin].y*LEG_SCALE,mz*pins[pin].x*LEG_SCALE)
	var x := {}
	for layer in LEG_LAYERS: x[layer] = side*(base+LEG_LAYERS[layer])
	# Fixed frame: the strut from the crank bearing back to the fixed pivot B.
	begin_part("Frame",Vector3.ZERO)
	var frame := Vector3(x.frame,0,0)
	beam("iron",frame,frame+at.B,.07,.14)
	cylinder("iron",frame,.13,.13,.10,ACROSS)
	leg_pin(x.frame,frame+at.B)
	attach_artillery_part(path)
	part.get_node("Mesh").set_meta("skip_outline",true)
	# Crank disc large enough to read turning at match zoom; its pin runs through both legs of the pair.
	begin_part("Crank",Vector3.ZERO)
	var crank_r: float = k.m*LEG_SCALE
	if not mirrored:
		cylinder("brass",Vector3(x.crank,0,0),crank_r+.075,crank_r+.075,.06,ACROSS)
		cylinder("dark",Vector3(x.crank,0,0),.08,.08,.10,ACROSS)
		# A counterweight opposite the pin makes the rotation obvious.
		box("iron",Vector3(x.crank+side*.03,0,-crank_r*.7),Vector3(.06,crank_r*1.4,crank_r*.62))
	rod("polished",Vector3(side*LEG_LAYERS.crank,0,crank_r),Vector3(side*(LEG_MIRROR_OFFSET+LEG_LAYERS.outer+.05),0,crank_r),.045)
	attach_artillery_part(path)
	part.get_node("Mesh").set_meta("skip_outline",true)
	# Single rods, each named after Jansen's letter for it.
	# Weathered bronze rods over steel triangles, so the moving bars separate from the dark hull.
	for spec in [["LinkJ","A","C",k.j,"outer","bronze"],["LinkK","A","D",k.k,"outer","bronze"],
			["LinkC","B","D",k.c,"inner","gunmetal"],["LinkF","E","F",k.f,"outer","brass"]]:
		begin_part(spec[0],Vector3.ZERO)
		leg_rod(spec[5],spec[3]*LEG_SCALE,x[spec[4]])
		attach_artillery_part(path,at[spec[1]])
		part.rotation.x = rod_angle(at[spec[1]],at[spec[2]])
	# Rigid triangles: B-C-E (upper, warning-striped like the reference) and D-F-G (shin to foot).
	begin_part("UpperTriangle",Vector3.ZERO)
	leg_triangle(k.b*LEG_SCALE,k.d*LEG_SCALE,k.e*LEG_SCALE,mz,x.inner,true)
	attach_artillery_part(path,at.B)
	part.rotation.x = rod_angle(at.B,at.C)
	begin_part("LowerTriangle",Vector3.ZERO)
	leg_triangle(k.g*LEG_SCALE,k.i*LEG_SCALE,k.h*LEG_SCALE,mz,x.inner,false)
	attach_artillery_part(path,at.D)
	part.rotation.x = rod_angle(at.D,at.F)
	# Clawed pad, its sole exactly LEG_PAD below the foot pin.
	begin_part("Foot",Vector3.ZERO)
	chamfered("iron",Vector3(x.inner,-LEG_PAD+.04,0),Vector2(.34,.40),Vector2(.24,.28),.08)
	box("bronze",Vector3(x.inner,-.03,0),Vector3(.12,.07,.15))
	for toe in [-1.0,0.0,1.0]:
		box("dark",Vector3(x.inner+toe*.105,-LEG_PAD+.02,-.25),Vector3(.075,.04,.16))
	attach_artillery_part(path,at.G)

func chassis() -> void:
	begin_part("Hull", Vector3.ZERO)
	chamfered("iron", Vector3(0, .136, 0), Vector2(1.15, 3.12), Vector2(1.48, 3.75), .51)
	chamfered("gunmetal", Vector3(0, .375, 0), Vector2(1.50, 3.75), Vector2(1.27, 3.30), .28)
	chamfered("steel", Vector3(0, .52, 0), Vector2(1.325, 3.39), Vector2(1.23, 3.29), .064)
	for side: float in [-1.0, 1.0]:
		var x := side * .46
		for end in [-1,1]:
			box("team",Vector3(side*.738,.288,end*1.34),Vector3(.051,.195,.27))
			cylinder("iron",Vector3(side*.61,.23,end*1.68),.158,.158,.247,ACROSS)
		rod("brass", Vector3(x, .36, -1.69), Vector3(x, .36, -1.91), .096)
		rod("amber", Vector3(x, .36, -1.91), Vector3(x, .36, -1.93), .062)
		box("iron", Vector3(side * .678, .288, 0), Vector3(.116, .228, 3.07))
		# Bearings for the two Jansen crank axles on each flank.
		for z in LEG_CRANK_Z:
			cylinder("iron",Vector3(side*.76,leg_crank_height()-.91,z),.18,.18,.22,ACROSS)
		cylinder("brass", Vector3(x, .092, -1.72), .10, .10, .21, ACROSS)
	attach_artillery_part("", Vector3(0, .91, 0))

	water_tank()

# Front water tank of a ready-mix truck (it rinses the drum and thins the pour), with a wash hose reel,
# instead of a dozer blade: a separate bulldozer unit owns the blade silhouette.
func water_tank() -> void:
	begin_part("WaterTank", Vector3.ZERO)
	const R := .21
	const HALF := .52
	cylinder("gunmetal",Vector3.ZERO,R,R,HALF*2,ACROSS)
	for end in [-1.0,1.0]:
		cylinder("iron",Vector3(end*(HALF+.03),0,0),R-.04,R,.06,ACROSS)
		cylinder("bronze",Vector3(end*(HALF-.04),0,0),R+.025,R+.025,.07,ACROSS)
	cylinder("bronze",Vector3.ZERO,R+.025,R+.025,.07,ACROSS)
	# Warning band and a brass filler cap on top, a pressure gauge facing forward.
	for i in 6:
		box("hazard",Vector3(-.40+i*.07,0,-R-.005),Vector3(.035,.16,.02),Basis(Vector3.BACK,-.51))
	cylinder("brass",Vector3(.22,R+.03,0),.07,.08,.07)
	cylinder("dark",Vector3(.22,R+.07,0),.04,.04,.02)
	cylinder("brass",Vector3(-.26,.06,-R-.02),.085,.085,.05,LONG)
	cylinder("amber",Vector3(-.26,.06,-R-.05),.065,.065,.01,LONG)
	box("dark",Vector3(-.24,.08,-R-.056),Vector3(.012,.07,.006),Basis(Vector3.BACK,.6))
	# Cradle straps and brackets back to the hull nose.
	for x in [-.32,.32]:
		box("iron",Vector3(x,-.02,.17),Vector3(.09,.11,.26))
		box("dark",Vector3(x,-R+.02,0),Vector3(.10,.05,.36))
	# Hose reel on the right end: a drum of coiled hose ending in a brass nozzle clipped to the tank.
	cylinder("iron",Vector3(HALF+.10,0,0),.17,.17,.03,ACROSS)
	cylinder("dark",Vector3(HALF+.16,0,0),.12,.12,.10,ACROSS)
	for i in 3:
		cylinder("bronze",Vector3(HALF+.125+i*.035,0,0),.135,.135,.025,ACROSS)
	cylinder("iron",Vector3(HALF+.22,0,0),.17,.17,.03,ACROSS)
	rod("dark",Vector3(HALF+.16,-.13,-.02),Vector3(.30,-.16,-R-.02),.03)
	rod("polished",Vector3(.30,-.16,-R-.02),Vector3(.12,-.14,-R-.04),.035)
	# Low striped bumper under the tank, well clear of the ground.
	box("dark",Vector3(0,-R-.07,-.02),Vector3(1.30,.09,.12))
	for i in 9:
		box("hazard",Vector3((i-4)*.14,-R-.07,-.085),Vector3(.065,.085,.02),Basis(Vector3.BACK,-.51))
	attach_artillery_part("Hull", Vector3(0,.12,-2.13))

# Ready-mix drum like a real truck's: narrow at both ends, one broad spiral band. It lies across the deck
# behind the gun (user sketch, top view): its raised mouth on the right pours concrete down a chute into
# the breech. SteamArtilleryPose spins it about its own axis all the time.
const DRUM_LENGTH := 1.5
const DRUM_TILT := .14
const DRUM_CENTER := Vector3(0,1.15,.90)
# Drum-local +Z is the drum axis, running across the deck from the drive end (left) to the mouth (right).
const DRUM_BASIS := Basis(Vector3.BACK,DRUM_TILT)*Basis(Vector3.UP,PI/2)
var DRUM_FRAME := Transform3D(DRUM_BASIS,DRUM_CENTER-DRUM_BASIS.z*DRUM_LENGTH*.5)
# Distance along the axis from the drive end, radius.
const DRUM_PROFILE := [[0.0,.22],[.08,.34],[.20,.45],[.42,.50],[.70,.49],[.98,.42],[1.26,.30],[1.42,.22],[1.50,.20]]
# Chute from under the drum mouth forward along the right flank, then across into the breech funnel.
const CHUTE := [Vector3(.84,1.0,.92),Vector3(.84,.95,.30),Vector3(.12,.90,.18)]
const GEAR_DRUM_R := .34
const GEAR_PINION_R := .13

# Turret point to drum-local coordinates (for fixed cradle parts drawn in the drum's frame).
func drum_local(p: Vector3) -> Vector3:
	return DRUM_FRAME.affine_inverse()*p

func drum_radius(t: float) -> float:
	for i in range(DRUM_PROFILE.size()-1):
		var a: Array = DRUM_PROFILE[i]
		var b: Array = DRUM_PROFILE[i+1]
		if t >= a[0] and t <= b[0]: return lerpf(a[1],b[1],(t-a[0])/(b[0]-a[0]))
	return DRUM_PROFILE[-1][1]

# Smooth radial normals keep the big drum round instead of a ring of flat facets.
func lathe_quad(key: String, corners: Array, normals: Array) -> void:
	var st := surface(key)
	for i in [0,2,1,0,3,2]:
		var v: Vector3 = corners[i]
		var n: Vector3 = normals[i]
		st.set_normal(n)
		st.set_color(vertex_palette[key])
		if weathered: st.set_uv(metal_uv(v,n))
		st.add_vertex(bake_transform*v-origin)

func mixer_drum() -> void:
	const SEGMENTS := 28
	for i in range(DRUM_PROFILE.size()-1):
		var a: Array = DRUM_PROFILE[i]
		var b: Array = DRUM_PROFILE[i+1]
		var slope := Vector2(b[1]-a[1],b[0]-a[0]).normalized()
		for s in range(SEGMENTS):
			var u := s*TAU/SEGMENTS
			var v := (s+1)*TAU/SEGMENTS
			var ra := Vector3(cos(u),sin(u),0)
			var rb := Vector3(cos(v),sin(v),0)
			var na := (ra*slope.y-Vector3(0,0,slope.x)).normalized()
			var nb := (rb*slope.y-Vector3(0,0,slope.x)).normalized()
			lathe_quad("team",[ra*a[1]+Vector3(0,0,a[0]),rb*a[1]+Vector3(0,0,a[0]),rb*b[1]+Vector3(0,0,b[0]),ra*b[1]+Vector3(0,0,b[0])],
				[na,nb,nb,na])
	# Drive end: a big ring gear turned by the steam motor's pinion, and a clockwork winding key on the hub.
	cylinder("bronze",Vector3(0,0,-.03),.16,.16,.08,LONG)
	gear(Vector3(0,0,-.05),Vector3.FORWARD,GEAR_DRUM_R,20)
	# A wind-up toy's butterfly key, big enough to read at match zoom; it turns with the drum.
	rod("polished",Vector3(0,0,-.08),Vector3(0,0,-.40),.065)
	box("brass",Vector3(0,0,-.46),Vector3(.08,.34,.12))
	for lobe in [-1.0,1.0]:
		cylinder("brass",Vector3(0,lobe*.17,-.47),.15,.15,.08,ACROSS)
		cylinder("dark",Vector3(0,lobe*.17,-.47),.06,.06,.09,ACROSS)
	cylinder("iron",Vector3(0,0,1.50),.22,.20,.06,LONG)
	cylinder("dark",Vector3(0,0,1.53),.15,.15,.02,LONG)
	# One broad raised spiral band: a single wide stripe shows the drum turning without shimmer.
	const STEPS := 72
	var prev := []
	for n in range(STEPS+1):
		var f := float(n)/STEPS
		var t := lerpf(.14,1.30,f)
		var angle := f*1.25*TAU
		var radial := Vector3(cos(angle),sin(angle),0)
		var r := drum_radius(t)
		var half := Vector3(0,0,.06)
		var center := Vector3(0,0,t)
		var row := [radial*(r-.01)+center+half, radial*(r+.04)+center+half,
			radial*(r+.04)+center-half, radial*(r-.01)+center-half]
		if not prev.is_empty():
			for e in range(3):
				quad("brass",prev[e],row[e],row[e+1],prev[e+1])
				quad("brass",prev[e],prev[e+1],row[e+1],row[e])
		prev = row

# Fixed parts in the drum's frame: two roller saddles under the drum, the steam motor and its pinion.
func drum_cradle() -> void:
	begin_part("DrumCradle",Vector3.ZERO)
	for t in [.30,1.20]:
		var r := drum_radius(t)+.07
		for side in [-1.0,1.0]:
			var roller := Vector3(side*sin(.62)*r,-cos(.62)*r,t)
			cylinder("iron",roller,.07,.07,.14,LONG)
			var at := DRUM_FRAME*roller
			beam("iron",roller,drum_local(Vector3(at.x,.16,at.z)),.10,.10)
	# Steam motor at the drive end, with a pressure gauge facing outward.
	var motor := Vector3(0,-(GEAR_DRUM_R+GEAR_PINION_R),-.24)
	cylinder("gunmetal",motor,.15,.15,.26,LONG)
	cylinder("bronze",motor+Vector3(0,0,-.14),.16,.16,.05,LONG)
	cylinder("brass",motor+Vector3(0,.20,-.10),.10,.10,.05,LONG)
	cylinder("amber",motor+Vector3(0,.20,-.13),.08,.08,.02,LONG)
	box("dark",motor+Vector3(.02,.23,-.145),Vector3(.035,.09,.012),Basis(Vector3.BACK,-.6))
	var base := DRUM_FRAME*motor
	beam("iron",motor,drum_local(Vector3(base.x,.16,base.z)),.16,.16)
	# Copper steam feed from the left chimney foot.
	tube("bronze",drum_local(Vector3(-.324,.40,1.48)),motor+Vector3(0,0,.10),.05)
	attach_artillery_part("Hull/MainTurret",DRUM_FRAME.origin)
	part.basis = DRUM_FRAME.basis
	begin_part("DrumPinion",Vector3.ZERO)
	gear(Vector3.ZERO,Vector3.FORWARD,GEAR_PINION_R,10)
	attach_artillery_part("Hull/MainTurret/DrumCradle",Vector3(0,-(GEAR_DRUM_R+GEAR_PINION_R),-.05))

# An open brass trough, sides up, from each chute point to the next.
func chute() -> void:
	for i in range(CHUTE.size()-1):
		var a: Vector3 = CHUTE[i]
		var b: Vector3 = CHUTE[i+1]
		var along := (b-a).normalized()
		# Right-handed frame (lateral x up = along) so the boxes keep their outward faces.
		var lateral := Vector3.UP.cross(along).normalized()
		var up := along.cross(lateral).normalized()
		var frame := Basis(lateral,up,along)
		var mid := (a+b)*.5
		var length := a.distance_to(b)+.12
		box("brass",mid,Vector3(.28,.04,length),frame)
		for side in [-1.0,1.0]: box("brass",mid+lateral*side*.14+up*.06,Vector3(.045,.13,length),frame)
		box("iron",mid-up*.03,Vector3(.12,.03,length*.6),frame)
	for i in range(2):
		var p: Vector3 = CHUTE[i]
		beam("iron",p-Vector3(0,.04,0),Vector3(p.x,.16,p.z),.09,.09)
	box("hazard",CHUTE[0]+Vector3(.15,.06,0),Vector3(.04,.13,.18))

# The concrete stream (SteamArtilleryPose) runs mouth -> chute points -> the breech funnel.
func chute_markers() -> void:
	artillery_node("Chute","Hull/MainTurret")
	var mouth := DRUM_FRAME*Vector3(0,-drum_radius(DRUM_LENGTH)+.02,DRUM_LENGTH)
	var points := [mouth]
	for p in CHUTE: points.append(p+Vector3(0,.08,0))
	for i in points.size(): marker("Hull/MainTurret/Chute","P"+str(i),points[i])

func mixer() -> void:
	begin_part("MainTurret", Vector3.ZERO)
	chamfered("iron", Vector3(0,.047,.337), Vector2(1.51,3.26), Vector2(1.54,3.33),.159)
	chamfered("gunmetal",Vector3(0,.135,.337),Vector2(1.54,3.33),Vector2(1.45,3.24),.05)
	chute()
	for side: float in [-1.0,1.0]:
		for z in [.0,.89,1.86]:
			box("iron",Vector3(side*.716,.3,z),Vector3(.047,.354,.047))
		for y in [.26,.452]:
			box("iron",Vector3(side*.716,y,.92),Vector3(.052,.053,1.91))
		var top := Vector3(side*.324,1.322,1.646)
		rod("iron",Vector3(top.x,.16,top.z),top,.132)
		for y in [.28,.85,1.24]:
			cylinder("bronze",Vector3(top.x,y,top.z),.152,.152,.072)
		cylinder("gunmetal",top,.17,.129,.135)
		cylinder("dark",top+Vector3.UP*.07,.131,.131,.04)
		var smoke := MeshInstance3D.new()
		var sprite := QuadMesh.new()
		sprite.size = Vector2(1.18,1.18)
		sprite.center_offset = Vector3.UP*.59
		var mist := ShaderMaterial.new()
		mist.shader = load("res://visuals/WalkerExhaust.gdshader")
		sprite.material = mist
		smoke.mesh = sprite
		smoke.position = top + Vector3.UP*.07
		smoke.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		part.add_child(smoke)
		smoke.owner = rig
		box("bronze",Vector3(side*.286,.343,-.39),Vector3(.117,.546,.373))
	for x in [.22,.526]:
		box("iron",Vector3(x,-.145,2.01),Vector3(.053,.72,.053))
	for i in 4:
		box("gunmetal",Vector3(.373,.095-i*.184,2.01),Vector3(.322,.052,.062))
	attach_artillery_part("Hull", Vector3(0,.804,0))
	# A mode change blows off steam from the two chimney mouths (ArtilleryPressureSteam).
	artillery_node("ChimneyVents","Hull/MainTurret")
	for side: float in [-1.0,1.0]:
		marker("Hull/MainTurret/ChimneyVents","Left" if side < 0 else "Right",Vector3(side*.324,1.40,1.646))
	begin_part("Drum",Vector3.ZERO)
	mixer_drum()
	attach_artillery_part("Hull/MainTurret",DRUM_FRAME.origin)
	part.basis = DRUM_FRAME.basis
	drum_cradle()
	chute_markers()
	begin_part("TraverseBearing",Vector3.ZERO)
	cylinder("dark",Vector3.ZERO,.89,.91,.114)
	cylinder("steel",Vector3.UP*.034,.914,.914,.042)
	attach_artillery_part("Hull",Vector3(0,.598,0))
	# The traverse ring's teeth stick out past the deck on both flanks, so the turning gear shows from the side.
	begin_part("TraverseRing",Vector3.ZERO)
	cylinder("bronze",Vector3.ZERO,.914,.914,.135)
	for i in 14:
		var rot := Basis(Vector3.UP,TAU*i/14)
		box("brass",rot.z*.98,Vector3(.21,.15,.20),rot)
	attach_artillery_part("Hull/MainTurret",Vector3(0,-.092,0))
	begin_part("TraversePinion",Vector3.ZERO)
	gear(Vector3.ZERO,Vector3.UP,.19,12)
	attach_artillery_part("Hull",Vector3(-.70,.71,-.92))

func crane_cab() -> void:
	begin_part("Cab",Vector3.ZERO)
	box("gunmetal", Vector3(0,.14,0),Vector3(.477,.28,.555))
	box("bronze",Vector3(0,.299,0),Vector3(.488,.061,.576))
	box("iron",Vector3(0,.537,.239),Vector3(.45,.48,.066))
	box("amber",Vector3(0,.535,.199),Vector3(.316,.323,.033))
	seat_operator(Vector3(0,.437,.018))
	box("dark",Vector3(0,.347,0),Vector3(.19,.15,.18))
	var base := [Vector3(-.218,.32,-.284),Vector3(.218,.32,-.284),Vector3(.218,.32,.232),Vector3(-.218,.32,.232)]
	var roof := [Vector3(-.218,.724,-.168),Vector3(.218,.724,-.168),Vector3(.218,.724,.232),Vector3(-.218,.724,.232)]
	for i in 4:
		var k := (i+1)%4
		beam("brass",base[i],roof[i],.046,.046)
		if i != 2: quad("glass",base[i],roof[i],roof[k],base[k])
	box("iron",Vector3(0,.752,.024),Vector3(.506,.081,.533))
	box("team",Vector3(0,.814,.024),Vector3(.528,.04,.551))
	var glass := MeshInstance3D.new()
	glass.name = "Glass"
	glass.mesh = surfaces["glass"].commit()
	glass.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	part.add_child(glass)
	glass.owner = rig
	surfaces.erase("glass")
	attach_artillery_part("Hull/MainTurret",Vector3(.56,.16,-.781))

func carriage() -> void:
	begin_part("LeftGear",Vector3.ZERO)
	gear(Vector3.ZERO,Vector3.LEFT,.54,20)
	rod("bronze",Vector3.ZERO,Vector3.RIGHT*.285,.136)
	cylinder("iron",Vector3.ZERO,.292,.292,.151,ACROSS)
	for i in 6:
		var rot := Basis(Vector3.RIGHT,i*TAU/6)
		box("brass",Vector3.LEFT*.09+rot.y*.18,Vector3(.054,.215,.065),rot)
	box("bronze",Vector3(-.137,.202,0),Vector3(.052,.19,.081))
	hub(Vector3.LEFT*.111,Vector3.LEFT,.123,.109)
	attach_artillery_part("Hull/MainTurret",PIVOT+Vector3.LEFT*.527)
	begin_part("Barrel",Vector3.ZERO)
	cylinder("team",Vector3(0,0,-.30),.289,.278,.794,LONG)
	for z in [-.08,-.58]:
		collar("bronze",Vector3(0,0,z),.329,.108)
	for i in 6:
		var rot := Basis(Vector3.BACK,i*TAU/6)
		beam("brass",rot.y*.30+FACE*.09,rot.y*.30+FACE*.565,.052,.057)
	# Breech block with a funnel on its back: the chute pours concrete in here.
	chamfered("gunmetal",Vector3(0,0,.27),Vector2(.46,.38),Vector2(.42,.34),.44)
	box("brass",Vector3(0,.0,.46),Vector3(.30,.30,.03))
	cylinder("bronze",Vector3(0,.02,.58),.18,.09,.20)
	cylinder("dark",Vector3(0,.115,.58),.15,.15,.015)
	for side in [-1.0,1.0]: hub(Vector3(side*.23,-.05,.27),Vector3.RIGHT*side,.08,.04)
	attach_artillery_part("Hull/MainTurret",PIVOT)
	marker("Hull/MainTurret/Barrel","Funnel",Vector3(0,.12,.58))
	begin_part("Sleeve",Vector3.ZERO)
	cylinder("steel",Vector3.ZERO,.227,.227,.923,LONG)
	collar("iron",FACE*.41,.26,.105)
	attach_artillery_part("Hull/MainTurret/Barrel",FACE*.645)
	begin_part("Tube",Vector3.ZERO)
	cylinder("gunmetal",Vector3.ZERO,.187,.187,.951,LONG)
	collar("bronze",FACE*.423,.218,.112)
	cylinder("dark",FACE*.477,.163,.163,.033,LONG)
	attach_artillery_part("Hull/MainTurret/Barrel",FACE*.875)
	marker("Hull/MainTurret/Barrel/Tube","Muzzle",FACE*.502)
	begin_part("MobileTurret",Vector3.ZERO)
	beam("bronze",Vector3(.352,-.488,.461),Vector3.ZERO,.118,.122)
	hub(Vector3.ZERO,Vector3.LEFT,.104,.136)
	attach_artillery_part("Hull",Vector3(-.813,1.338,-1.35))
	begin_part("Barrel",Vector3.ZERO)
	cylinder("bronze",Vector3.ZERO,.127,.127,.404,LONG)
	cylinder("brass",Vector3(0,.176,-.058),.121,.067,.179)
	cylinder("dark",Vector3(0,.27,-.058),.09,.09,.032)
	attach_artillery_part("Hull/MobileTurret")
	begin_part("Tube",Vector3.ZERO)
	cylinder("iron",Vector3.ZERO,.078,.078,.416,LONG)
	cylinder("brass",FACE*.16,.105,.105,.074,LONG)
	attach_artillery_part("Hull/MobileTurret/Barrel",FACE*.373)
	marker("Hull/MobileTurret/Barrel/Tube","Muzzle",FACE*.216)

func build_artillery() -> void:
	var saved := begin_walker("res://visuals/WalkerGlass.gdshader")
	artillery_finish()
	artillery_node("Aim","")
	chassis()
	stabilizers()
	mixer()
	crane_cab()
	carriage()
	artillery_node("Legs","")
	for side in [-1.0,1.0]:
		for i in 4: artillery_leg(side,i)
	save_model("res://units/models/SteamArtilleryRig.tscn")
	materials = saved
	weathered = false
