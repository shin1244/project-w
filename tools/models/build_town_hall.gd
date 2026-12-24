extends SceneTree
## Headquarters. The main bearing, turret and both guns use a common four-unit
## modelling grid. Only the presentation and selection shape scale to seven cells.
const OUTPUT := "res://buildings/TownHall.tscn"
const HQ_TRUNNION := 4.25
const HQ_TIP := 4.92
const HQ_FLUE := Vector3(1.43, 3.41, 1.31)
const SERVER_FOOTPRINTS := {
	0: Vector2i(7, 7),
	1: Vector2i(4, 4),
	2: Vector2i(4, 4),
	3: Vector2i(3, 3),
	4: Vector2i(4, 3),
	5: Vector2i(4, 3),
	6: Vector2i(2, 2),
}
var surfaces: Dictionary = {}
var materials: Dictionary = {}

func _initialize() -> void:
	material("iron", Color("36383b"), 0.55, 0.52)
	material("steel", Color("67696a"), 0.52, 0.51)
	material("brass", Color("a27041"), 0.52, 0.5)
	material("gold", Color("daa653"), 0.54, 0.47)
	material("copper", Color("ac5832"), 0.51, 0.5)
	material("soot", Color("1c1a1b"))
	material("ivory", Color("d4c6aa"), 0.15, 0.66)
	material("stone", Color("8e8273"))
	material("brick", Color("774337"))
	material("glass", Color("ffd37a"), 0.0, 0.54, 0.72)
	material("ember", Color("ff8a3d"), 0.0, 0.55, 0.64)
	material("banner", Color("376a94"))
	var noise := FastNoiseLite.new()
	noise.seed = 417
	noise.frequency = 0.048
	noise.fractal_octaves = 5
	var image := noise.get_seamless_image(128, 128)
	image.convert(Image.FORMAT_RGB8)
	for y in 128:
		for x in 128:
			var v := image.get_pixel(x, y).r
			var tint := Color("a29b8e").lerp(Color.WHITE, smoothstep(0.02, 0.53, v))
			image.set_pixel(x, y, tint.lerp(Color("a65c38"), smoothstep(0.762, 0.963, v)))
	image.generate_mipmaps()
	var wear := ImageTexture.create_from_image(image)
	for key in ["iron", "steel", "brass", "copper", "ivory", "brick", "banner", "stone"]:
		var mat: StandardMaterial3D = materials[key]
		mat.uv1_triplanar = true
		mat.uv1_scale = Vector3.ONE * 0.88
		mat.albedo_texture = wear
	hq_court()
	hq_engine()
	for side in [-1, 1]:
		hq_wing(side)
		hq_boiler(side)
	save_hall()
	quit()

func material(key: String, color: Color, metallic := 0.0, roughness := -1.0, glow := 0.0) -> void:
	var mat := StandardMaterial3D.new()
	mat.resource_name = key
	mat.albedo_color = color
	mat.metallic = metallic
	mat.roughness = roughness if roughness >= 0.0 else (0.82 if metallic == 0.0 else 0.48)
	if glow > 0.0: # Gaslight windows and lanterns.
		mat.emission_enabled = true
		mat.emission = color
		mat.emission_energy_multiplier = glow
	if key == "banner":
		mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	materials[key] = mat
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	st.set_material(mat)
	surfaces[key] = st

func append_mesh(key: String, mesh: Mesh, transform: Transform3D) -> void:
	var part := SurfaceTool.new()
	part.create_from(mesh, 0)
	part.deindex()
	surfaces[key].append_from(part.commit(), 0, transform)

func box(key: String, center: Vector3, size: Vector3, basis := Basis.IDENTITY) -> void:
	var mesh := BoxMesh.new()
	mesh.size = size
	append_mesh(key, mesh, Transform3D(basis, center))

func cylinder(key: String, center: Vector3, top: float, bottom: float, height: float, basis := Basis.IDENTITY, sides := 14) -> void:
	var mesh := CylinderMesh.new()
	mesh.top_radius = top
	mesh.bottom_radius = bottom
	mesh.height = height
	mesh.radial_segments = sides
	append_mesh(key, mesh, Transform3D(basis, center))

func sphere(key: String, center: Vector3, radius: float, height_scale := 1.0) -> void:
	var mesh := SphereMesh.new()
	mesh.radius = radius
	mesh.height = radius * 2.0
	mesh.radial_segments = 14
	mesh.rings = 7
	append_mesh(key, mesh, Transform3D(Basis.from_scale(Vector3(1, height_scale, 1)), center))

func face(key: String, a: Vector3, b: Vector3, c: Vector3, d: Vector3) -> void:
	# Hand-made slopes are emitted on both sides, so their winding can never hide them.
	for tri in [[a, b, c], [a, c, d], [a, c, b], [a, d, c]]:
		var normal: Vector3 = (tri[1] - tri[0]).cross(tri[2] - tri[0]).normalized()
		for point in [tri[0], tri[2], tri[1]]:
			surfaces[key].set_normal(normal)
			surfaces[key].set_uv(Vector2.ZERO)
			surfaces[key].add_vertex(point)

func beam(key: String, a: Vector3, b: Vector3, width: float, depth: float) -> void:
	box(key, (a + b) * 0.5, Vector3(width, a.distance_to(b), depth), Basis(Quaternion(Vector3.UP, (b - a).normalized())))

# Shared with the barracks, fortress and supply builders that extend this script.
func triangle(key: String, a: Vector3, b: Vector3, c: Vector3) -> void:
	var normal := (b - a).cross(c - a).normalized()
	for point in [a, c, b]: # Godot front faces are clockwise.
		surfaces[key].set_normal(normal)
		surfaces[key].set_uv(Vector2.ZERO)
		surfaces[key].add_vertex(point)

func quad(key: String, a: Vector3, b: Vector3, c: Vector3, d: Vector3) -> void:
	triangle(key, a, b, c)
	triangle(key, a, c, d)

func roof(half_width: float, front: float, back: float, eave: float, ridge: float, rows: int, columns: int) -> void:
	# A solid dark shell beneath overlapping blue slate courses.
	for side in [-1.0, 1.0]:
		var x0 := minf(0.0, side * half_width)
		var x1 := maxf(0.0, side * half_width)
		quad("roof", Vector3(x0, roof_y(x0, half_width, eave, ridge), front),
			Vector3(x0, roof_y(x0, half_width, eave, ridge), back),
			Vector3(x1, roof_y(x1, half_width, eave, ridge), back),
			Vector3(x1, roof_y(x1, half_width, eave, ridge), front))
		for row in range(rows):
			for col in range(columns):
				var lo := half_width * row / rows + 0.012
				var hi := half_width * (row + 1) / rows - 0.008
				var xa := minf(side * lo, side * hi)
				var xb := maxf(side * lo, side * hi)
				var z0 := lerpf(front, back, float(col) / columns) + 0.009
				var z1 := lerpf(front, back, float(col + 1) / columns) - 0.009
				var y0 := roof_y(xa, half_width, eave, ridge) + 0.024
				var y1 := roof_y(xb, half_width, eave, ridge) + 0.024
				var color: String = ["roof", "roof_mid", "roof_light"][(row * 7 + col * 11) % 3]
				quad(color, Vector3(xa, y0, z0), Vector3(xa, y0, z1), Vector3(xb, y1, z1), Vector3(xb, y1, z0))
		beam("wood", Vector3(side * half_width, eave - 0.025, front), Vector3(side * half_width, eave - 0.025, back), 0.085, 0.085)
	for z in [front, back]:
		beam("wood", Vector3(-half_width, eave, z), Vector3(0, ridge, z), 0.08, 0.08)
		beam("wood", Vector3(0, ridge, z), Vector3(half_width, eave, z), 0.08, 0.08)
	box("gold", Vector3(0, ridge + 0.03, (front + back) * 0.5), Vector3(0.10, 0.075, back - front + 0.04))

func roof_y(x: float, half_width: float, eave: float, ridge: float) -> float:
	return lerpf(ridge, eave, absf(x) / half_width)

# ── Hall ──

# Broad clipped corners leave the flanks open from the match camera.
func hq_block(key: String, at: Vector3, size: Vector3, cut: float) -> void:
	var x := size.x*0.5
	var z := size.z*0.5
	var foot := at-Vector3.UP*size.y*0.5
	var up := Vector3.UP*size.y
	var corners := [Vector3(-x+cut,0,-z),Vector3(x-cut,0,-z),Vector3(x,0,-z+cut),
		Vector3(x,0,z-cut),Vector3(x-cut,0,z),Vector3(-x+cut,0,z),Vector3(-x,0,z-cut),Vector3(-x,0,-z+cut)]
	for i in 8:
		var a: Vector3 = foot+corners[i]
		var b: Vector3 = foot+corners[(i+1)%8]
		quad(key,a,a+up,b+up,b)
		triangle(key,foot+up,b+up,a+up)
		triangle(key,foot,a,b)

func hq_court() -> void:
	hq_block("iron", Vector3.ZERO+Vector3.UP*.076, Vector3(3.99,.152,3.99), .66)
	hq_block("stone", Vector3(0,.174,0), Vector3(3.91,.075,3.91), .64)
	hq_block("steel", Vector3(0,.348,.036), Vector3(3.68,.30,3.55), .58)
	hq_block("iron", Vector3(0,.88,.13), Vector3(3.47,1.01,3.10), .53)
	hq_block("stone", Vector3(0,1.414,.13), Vector3(3.56,.113,3.14), .53)
	hq_block("steel", Vector3(0,1.528,.13), Vector3(3.47,.125,3.11), .55)
	# Recessed gate and facade. The company posters are mounted by Building.cs.
	for i in 5:
		var height := .066*(i+1)
		box("stone" if i%2==0 else "ivory", Vector3(0,.143+height*.5,-1.948+i*.097), Vector3(1.514-i*.078,height,.102))
	box("soot", Vector3(0,.945,-1.505), Vector3(1.43,1.09,.16))
	for side in [-1,1]:
		var x: float = side*.598
		box("steel", Vector3(side*.243,.95,-1.587), Vector3(.465,1.04,.048))
		box("brass", Vector3(side*.211,.946,-1.618), Vector3(.058,.683,.03))
		box("ivory",Vector3(x,.906,-1.535),Vector3(.21,1.164,.168))
		for y in [.444,1.37]:
			box("brass",Vector3(x,y,-1.56),Vector3(.268,.148,.233))
		box("iron",Vector3(x,.916,-1.648),Vector3(.127,.43,.105))
		box("glass",Vector3(x,.916,-1.712),Vector3(.072,.324,.051))
	box("iron",Vector3(0,1.721,-1.492),Vector3(2.04,.485,.265))
	for side in [-1,1]:
		for y in [1.651,1.788]:
			cylinder("brass",Vector3(side*.932,y,-1.635),.044,.053,.045,Basis(Vector3.RIGHT,-PI/2),6)
	for y in [1.491,1.95]:
		box("gold",Vector3(0,y,-1.565),Vector3(2.062,.053,.19))
	# Three stepped feathers on either side of the company's diamond seal.
	var front := Basis(Vector3.RIGHT,-PI/2)
	for side in [-1,1]:
		for i in 3:
			var y := 2.36-i*.106
			beam("gold" if i==0 else "brass",Vector3(side*.133,y-.095,-1.415),Vector3(side*(.967-.186*i),y+.084,-1.415),.09,.158)
	cylinder("iron",Vector3(0,2.193,-1.341),.318,.36,.294,front,16)
	cylinder("gold",Vector3(0,2.193,-1.512),.263,.283,.083,front,16)
	cylinder("soot",Vector3(0,2.193,-1.565),.208,.208,.042,front,16)
	box("glass",Vector3(0,2.193,-1.597),Vector3(.205,.205,.054),Basis(Vector3.BACK,PI/4))

func hq_wing(side: float) -> void:
	var x := side*1.08
	box("ivory",Vector3(x,.948,-1.318),Vector3(.724,1.146,.61))
	for y in [.412,1.454]:
		box("iron",Vector3(x,y,-1.319),Vector3(.819,.111,.673))
	box("steel",Vector3(x,1.807,-1.275),Vector3(.718,.6,.565))
	box("ivory",Vector3(x,2.021,-1.278),Vector3(.744,.127,.609))
	# Faceted shoulders run up to the power drum. Each team stripe is a
	# recessed inlay between two exposed iron ribs.
	hq_block("iron",Vector3(x*1.127,1.818,-1.259),Vector3(.82,.373,.734),.126)
	hq_block("brass",Vector3(x*1.127,1.966,-1.259),Vector3(.88,.1,.76),.13)
	for dx in [-.247,.247]:
		box("gold",Vector3(x+dx,.928,-1.638),Vector3(.044,.903,.048))
	for y in [.552,1.289]:
		box("brass",Vector3(x,y,-1.638),Vector3(.53,.064,.051))
	var low := Vector3(side*1.257,1.956,-1.314)
	var high := Vector3(side*.648,3.268,-.645)
	var axis := (high-low).normalized()
	var across := Vector3(-axis.z,0,axis.x).normalized()
	var frame := Basis(across,axis,across.cross(axis))
	var length := high.distance_to(low)
	var center := low.lerp(high,.5)
	box("iron",center,Vector3(.69,length,.383),frame)
	box("banner",center+frame.z*.214,Vector3(.368,length,.07),frame)
	for edge in [-1,1]:
		box("ivory",center+frame.x*edge*.267+frame.z*.184,Vector3(.14,length,.177),frame)
	for t in [.12,.84]:
		box("brass",low.lerp(high,t)+frame.z*.163,Vector3(.723,.092,.289),frame)
	for edge in [-1,1]:
		for t in [.15,.815]:
			cylinder("iron",low.lerp(high,t)+frame.z*.33+frame.x*edge*.258,.04,.047,.047,frame*Basis(Vector3.RIGHT,PI/2),6)
	# Administrative galleries over the lower ashlar plinth.
	for i in 5:
		var z := -.78+.385*i
		box("brick",Vector3(1.737*side,.924,z),Vector3(.086,.88,.368))
		box("soot",Vector3(1.788*side,.966,z),Vector3(.05,.706,.275))
		box("ember",Vector3(1.816*side,.986,z),Vector3(.023,.519,.175))
		box("iron",Vector3(1.842*side,.986,z),Vector3(.04,.069,.209))
	for z in [-.979,.178,.969]:
		box("ivory",Vector3(1.811*side,.98,z),Vector3(.154,1.055,.114))
		beam("iron",Vector3(1.913*side,.302,z),Vector3(1.797*side,.816,z),.132,.165)
	for i in 2:
		var px := (1.304+.26*i)*side
		cylinder("copper", Vector3(px,1.719,-.053),.105,.105,1.67,Basis(Vector3.RIGHT,PI/2),10)
		cylinder("iron",Vector3(px,1.719,-.88),.121,.127,.101,Basis(Vector3.RIGHT,PI/2),10)
		cylinder("soot",Vector3(px,1.719,-.937),.081,.081,.021,Basis(Vector3.RIGHT,PI/2),10)
		for z in [-.692,.45]:
			cylinder("brass",Vector3(px,1.719,z),.138,.138,.085,Basis(Vector3.RIGHT,PI/2),10)

func hq_boiler(side: float) -> void:
	var center := Vector3(HQ_FLUE.x*side,0,HQ_FLUE.z)
	cylinder("iron",center+Vector3.UP*.716,.446,.508,1.036,Basis.IDENTITY,12)
	cylinder("brick",center+Vector3.UP*1.812,.327,.41,1.438,Basis.IDENTITY,12)
	cylinder("steel",center+Vector3.UP*2.924,.229,.278,.949)
	for y in [.56,1.178,2.217,2.502]:
		var r: float = .556-y*.07
		cylinder("iron",center+Vector3.UP*y,r,r,.112,Basis.IDENTITY,12)
	cylinder("banner",center+Vector3.UP*2.809,.272,.285,.238)
	cylinder("iron",center+Vector3.UP*3.012,.267,.277,.097)
	cylinder("brass",center+Vector3.UP*3.282,.319,.26,.164)
	cylinder("iron",center+Vector3.UP*3.38,.336,.33,.083)
	cylinder("soot",center+Vector3.UP*3.429,.255,.255,.032)
	for j in 6:
		var a := j*TAU/6
		var dir := Vector3(sin(a),0,cos(a))
		beam("steel",center+dir*.407+Vector3.UP*1.178,center+dir*.322+Vector3.UP*2.518,.082,.091)
	beam("iron",center+Vector3.UP*2.496,Vector3(side*.633,3.284,.568),.103,.111)
	beam("brass",center+Vector3.UP*2.21,Vector3(side*.732,2.51,.661),.135,.142)
	# Return mains on the back wall.
	for i in 2:
		var z := 1.277+i*.293
		cylinder("copper", Vector3(side*.555,1.716,z),.123,.123,1.126,Basis(Vector3.BACK,PI/2),10)
		cylinder("brass",Vector3(side*.686,1.716,z),.153,.153,.102,Basis(Vector3.BACK,PI/2),10)

func hq_engine() -> void:
	# Stepped drum, illuminated upper works and a ring of iron load columns.
	cylinder("iron",Vector3(0,1.827,0),1.248,1.526,.674,Basis.IDENTITY,16)
	cylinder("brass",Vector3(0,2.127,0),1.302,1.321,.097,Basis.IDENTITY,16)
	cylinder("steel",Vector3(0,2.312,0),1.08,1.264,.315,Basis.IDENTITY,16)
	cylinder("iron",Vector3(0,2.499,0),1.115,1.125,.148,Basis.IDENTITY,16)
	cylinder("ember",Vector3(0,2.936,0),.845,.885,.789,Basis.IDENTITY,24)
	cylinder("glass",Vector3(0,3.018,0),.859,.884,.341,Basis.IDENTITY,24)
	for i in range(-2,3):
		var a := Basis(Vector3.UP,i*.194)
		box("ember",Vector3.UP*2.733-a.z*.906,Vector3(.123,.207,.053),a)
	for i in 16:
		var frame := Basis(Vector3.UP,i*TAU/16)
		var axis := frame.z
		box("iron",axis*.934+Vector3.UP*2.938,Vector3(.121,.829,.227),frame)
		if i%2 == 0:
			box("ivory",axis*1.036+Vector3.UP*2.907,Vector3(.163,.711,.104),frame)
			box("gold",axis*1.035+Vector3.UP*3.265,Vector3(.216,.126,.162),frame)
			box("brass",axis*1.062+Vector3.UP*2.61,Vector3(.228,.157,.208),frame)
		else:
			box("steel",axis*1.236+Vector3.UP*2.213,Vector3(.146,.357,.169),frame)
	# Upper race beneath the gun shield, with visible clearance for the brass wheel.
	cylinder("iron",Vector3(0,3.403,0),1.165,1.093,.158,Basis.IDENTITY,24)
	cylinder("gold",Vector3(0,3.487,0),1.184,1.177,.058,Basis.IDENTITY,24)
	cylinder("steel",Vector3(0,3.57,0),1.056,1.161,.119,Basis.IDENTITY,24)
	cylinder("soot",Vector3(0,3.702,0),.576,.604,.24,Basis.IDENTITY,24)
	cylinder("brass",Vector3(0,3.804,0),.683,.661,.064,Basis.IDENTITY,20)

# A hollow flywheel turns independently of the armoured gunhouse.
func hq_rotor() -> ArrayMesh:
	for i in 24:
		var a := Basis(Vector3.UP,i*TAU/24)
		var b := Basis(Vector3.UP,(i+1)*TAU/24)
		beam("brass",a.z*.931,b.z*.931,.173,.143)
		if i%2 == 0:
			box("gold",a.z*1.066,Vector3(.144,.139,.163),a)
		if i%3 == 0:
			box("brass",a.z*.736,Vector3(.13,.104,.398),a)
			cylinder("iron",a.z*.933+Vector3.UP*.079,.041,.058,.048,Basis.IDENTITY,6)
	return hq_mesh("TownHallGear_0")

func hq_gunhouse() -> ArrayMesh:
	cylinder("iron",Vector3(0,-.337,0),.665,.694,.22,Basis.IDENTITY,16)
	hq_block("steel",Vector3(0,-.048,.058),Vector3(1.414,.487,1.133),.213)
	hq_block("ivory",Vector3(0,.222,.103),Vector3(1.318,.115,.964),.212)
	hq_block("iron",Vector3(0,.306,.109),Vector3(1.218,.083,.881),.209)
	# Raised command cupola with an all-round strip of observation windows.
	for side in [-1,1]:
		box("iron",Vector3(side*.461,.337,.147),Vector3(.163,.085,.505))
		for z in [-.011,.139,.289]:
			box("ember",Vector3(side*.461,.383,z),Vector3(.105,.028,.071))
	cylinder("brass",Vector3(0,.376,.129),.428,.502,.119,Basis.IDENTITY,12)
	cylinder("glass",Vector3(0,.475,.129),.335,.337,.102,Basis.IDENTITY,12)
	for i in 8:
		var frame := Basis(Vector3.UP,i*TAU/8)
		box("iron",Vector3(0,.475,.129)+frame.z*.341,Vector3(.091,.126,.067),frame)
	cylinder("iron",Vector3(0,.53,.129),.397,.403,.075,Basis.IDENTITY,16)
	cylinder("brass",Vector3(0,.595,.129),.244,.377,.096,Basis.IDENTITY,16)
	cylinder("gold",Vector3(0,.652,.129),.184,.237,.027,Basis.IDENTITY,16)
	for side in [-1,1]:
		var x: float = side*.62
		box("iron",Vector3(x,0,-.522),Vector3(.19,.504,.823))
		cylinder("brass",Vector3(x,0,-.751),.24,.242,.275,Basis(Vector3.BACK,PI/2))
		cylinder("iron",Vector3(x*1.24,0,-.751),.164,.175,.075,Basis(Vector3.BACK,PI/2),10)
		cylinder("gold",Vector3(x*1.314,0,-.751),.089,.095,.048,Basis(Vector3.BACK,PI/2),6)
		cylinder("copper",Vector3(x*1.18,0,.134),.131,.131,.637,Basis(Vector3.RIGHT,PI/2))
		for z in [-.058,.324]:
			cylinder("brass",Vector3(x*1.18,0,z),.15,.15,.074,Basis(Vector3.RIGHT,PI/2))
	return hq_mesh("TownHallTurret")

func hq_barrel() -> ArrayMesh:
	var axis := Basis(Vector3.RIGHT,-PI/2)
	cylinder("iron",Vector3(0,0,-.453),.131,.177,1.071,axis,12)
	cylinder("brass",Vector3(0,0,-.191),.185,.211,.375,axis,12)
	for z in [-.064,-.324,-.739]:
		cylinder("steel",Vector3(0,0,z),.194,.2,.078,axis,12)
	cylinder("iron",Vector3(0,0,-.898),.18,.156,.228,axis,12)
	cylinder("gold",Vector3(0,0,-1.01),.186,.187,.067,axis,12)
	cylinder("soot",Vector3(0,0,-1.046),.132,.132,.017,axis,12)
	return hq_mesh("TownHallBarrel")

func hq_mesh(key: String) -> ArrayMesh:
	var mesh := ArrayMesh.new()
	for name: String in surfaces:
		var st: SurfaceTool = surfaces[name]
		var arrays := st.commit_to_arrays()
		if arrays[Mesh.ARRAY_VERTEX] != null and !arrays[Mesh.ARRAY_VERTEX].is_empty():
			st.commit(mesh)
		st.clear()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		st.set_material(materials[name])
	var path := "res://buildings/meshes/" + key + ".res"
	assert(ResourceSaver.save(mesh,path,ResourceSaver.FLAG_COMPRESS) == OK)
	return load(path)

func hq_mount(hall: Node3D) -> void:
	var turret := MeshInstance3D.new()
	turret.name = "Turret"
	turret.mesh = hq_gunhouse()
	turret.position.y = HQ_TRUNNION
	hall.add_child(turret)
	turret.owner = hall
	var cradle := Node3D.new()
	cradle.name = "Cradle"
	cradle.position.z = -.751
	turret.add_child(cradle)
	cradle.owner = hall
	var barrel := hq_barrel()
	for side in [-1,1]:
		var gun := MeshInstance3D.new()
		gun.name = "Left" if side < 0 else "Right"
		gun.mesh = barrel
		gun.position.x = side*.236
		cradle.add_child(gun)
		gun.owner = hall
		var muzzle := Marker3D.new()
		muzzle.name = "Muzzle"
		muzzle.position.z = -1.061
		gun.add_child(muzzle)
		muzzle.owner = hall

func gear_mesh(radius: float, teeth: int) -> ArrayMesh:
	var saved := surfaces
	surfaces = {}
	for key in ["brass", "iron", "gold"]:
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		st.set_material(materials[key])
		surfaces[key] = st
	var thickness := 0.07
	var root := radius - 0.05
	cylinder("brass", Vector3.ZERO, root, root, thickness, Basis.IDENTITY, teeth * 2)
	cylinder("iron", Vector3.ZERO, root * 0.74, root * 0.74, thickness + 0.012, Basis.IDENTITY, teeth * 2)
	for i in range(teeth):
		var a := TAU * i / teeth
		box("brass", Vector3(cos(a), 0, sin(a)) * (root + 0.03), Vector3(0.07, thickness, 0.065), Basis(Vector3.UP, -a))
	for i in range(5): # Spokes over the dark web.
		var a := TAU * i / 5.0
		box("brass", Vector3(cos(a), 0, sin(a)) * root * 0.4, Vector3(root * 0.75, thickness + 0.02, 0.05), Basis(Vector3.UP, -a))
	cylinder("gold", Vector3.ZERO, radius * 0.18, radius * 0.18, thickness + 0.04, Basis.IDENTITY, 10)
	var mesh := ArrayMesh.new()
	for key in surfaces:
		surfaces[key].commit(mesh)
	surfaces = saved
	return mesh

func smoke(name: String, at: Vector3) -> CPUParticles3D:
	# Black coal smoke from the stacks: thick near the top, thinning as it drifts. The ramp is
	# linear colour (particle vertex colours), so these small values read as near-black soot.
	var particles := CPUParticles3D.new()
	particles.name = name
	particles.position = at
	particles.amount = 14
	particles.lifetime = 5.0
	particles.preprocess = 3.6
	particles.direction = Vector3(0, 1, 0)
	particles.spread = 10.0
	particles.gravity = Vector3(0.18, 0.22, 0.05)
	particles.initial_velocity_min = 0.7
	particles.initial_velocity_max = 1.05
	particles.scale_amount_min = 0.65
	particles.scale_amount_max = 0.95
	var growth := Curve.new()
	growth.add_point(Vector2(0, 0.45))
	growth.add_point(Vector2(1, 1.6))
	particles.scale_amount_curve = growth
	var ramp := Gradient.new()
	ramp.set_color(0, Color(0.03, 0.028, 0.026, 0.95))
	ramp.add_point(0.35, Color(0.06, 0.056, 0.052, 0.78))
	ramp.set_color(ramp.get_point_count() - 1, Color(0.13, 0.12, 0.11, 0.0))
	particles.color_ramp = ramp
	var quad := QuadMesh.new()
	quad.size = Vector2(0.9, 0.9)
	var mat := StandardMaterial3D.new()
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
	mat.vertex_color_use_as_albedo = true
	var puff := GradientTexture2D.new() # A round, soft-edged puff rather than a square card.
	puff.fill = GradientTexture2D.FILL_RADIAL
	puff.fill_from = Vector2(0.5, 0.5)
	puff.fill_to = Vector2(0.5, 0.0)
	var falloff := Gradient.new()
	falloff.set_color(0, Color(1, 1, 1, 1))
	falloff.set_color(1, Color(1, 1, 1, 0))
	puff.gradient = falloff
	mat.albedo_texture = puff
	mat.roughness = 1.0
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	quad.material = mat
	particles.mesh = quad
	particles.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	return particles

# ── Save ──

func save_hall() -> void:
	DirAccess.make_dir_recursive_absolute("res://buildings/meshes")
	var mesh := hq_mesh("TownHall")
	var bounds := mesh.get_aabb()
	assert(bounds.position.x >= -2.001 and bounds.end.x <= 2.001)
	assert(bounds.position.z >= -2.001 and bounds.end.z <= 2.001)
	assert(bounds.position.y >= -0.001)
	var hall := Node3D.new()
	hall.set_script(load("res://buildings/Building.cs"))
	hall.name = "TownHall"
	hall.set("HealthBarHeight", HQ_TIP + 0.35)
	hall.set("ShotWidth", 0.18)
	hall.set("ShotDuration", 0.2)
	hall.set("ImpactRadius", 0.35)
	hall.set_meta("footprint", Vector2i(4, 4))
	hall.set_meta("front", "-Z")
	var visual := MeshInstance3D.new()
	visual.name = "Visual"
	visual.mesh = mesh
	hall.add_child(visual)
	visual.owner = hall
	var wheel := MeshInstance3D.new()
	wheel.name = "CrownWheel"
	wheel.mesh = hq_rotor()
	wheel.set_script(load("res://visuals/SpinningPart.cs"))
	wheel.set("Speed",0.74)
	wheel.position.y = 3.706
	visual.add_child(wheel)
	wheel.owner = hall
	hq_mount(hall)
	for side in [-1,1]:
		var stack := smoke("Smoke" + ("Left" if side < 0 else "Right"), HQ_FLUE*Vector3(side,1,1))
		stack.preprocess = 0
		stack.lifetime = 3.35
		stack.gravity = Vector3(.247,.115,.092)
		stack.scale_amount_min = .45
		stack.scale_amount_max = .71
		visual.add_child(stack)
		stack.owner = hall
		var steam := smoke("Relief" + ("Left" if side < 0 else "Right"),Vector3(side*1.564,1.719,-.912))
		steam.amount = 6
		steam.lifetime = 2.3
		steam.explosiveness = .865
		steam.preprocess = 0.0
		steam.direction = Vector3(.37*side,.62,-1)
		steam.gravity = Vector3(.16,.63,0)
		steam.scale_amount_min = .32
		steam.scale_amount_max = .67
		steam.color_ramp.colors = PackedColorArray([Color(.86,.86,.87,.76),Color(.82,.82,.84,.23),Color(.74,.81,.82,0)])
		steam.color_ramp.offsets = PackedFloat32Array([0,.235,.54])
		visual.add_child(steam)
		steam.owner = hall
	var selection := Area3D.new()
	selection.name = "SelectionArea"
	selection.collision_layer = 8
	selection.collision_mask = 0
	selection.monitoring = false
	selection.monitorable = false
	hall.add_child(selection)
	selection.owner = hall
	var collision := CollisionShape3D.new()
	collision.name = "CollisionShape3D"
	collision.position.y = HQ_TIP * .5
	var shape := BoxShape3D.new()
	shape.size = Vector3(4, HQ_TIP, 4)
	collision.shape = shape
	selection.add_child(collision)
	collision.owner = hall
	var entrance_marker := Marker3D.new()
	entrance_marker.name = "Entrance"
	entrance_marker.position = Vector3(0, 0, -2)
	hall.add_child(entrance_marker)
	entrance_marker.owner = hall
	apply_server_footprint(hall)
	var scene := PackedScene.new()
	assert(scene.pack(hall) == OK)
	assert(ResourceSaver.save(scene, OUTPUT) == OK)
	print("PASS: TownHall footprint ", hall.get_meta("footprint"), ", source mesh bounds ", bounds, ", gun height ", HQ_TIP * visual.scale.y)
	hall.free()

func apply_server_footprint(building: Node3D) -> void:
	# Keep mesh resources and the gameplay root unchanged; scale only their presentation.
	var original: Vector2i = building.get_meta("footprint")
	var target: Vector2i = SERVER_FOOTPRINTS[int(building.get("BuildingType"))]
	var width_scale := float(target.x) / original.x
	var depth_scale := float(target.y) / original.y
	var model_scale := Vector3(width_scale, minf(width_scale, depth_scale), depth_scale)
	if int(building.get("BuildingType")) in [4, 5]:
		model_scale.y = depth_scale
	var visual := building.get_node("Visual") as Node3D
	visual.scale *= model_scale
	var turret := building.get_node_or_null("Turret") as Node3D
	if turret != null:
		turret.scale *= model_scale
		turret.position *= model_scale
	var collision := building.get_node("SelectionArea/CollisionShape3D") as CollisionShape3D
	var shape := collision.shape as BoxShape3D
	shape.size *= model_scale
	collision.position *= model_scale
	var entrance := building.get_node("Entrance") as Marker3D
	entrance.position *= model_scale
	building.set("HealthBarHeight", float(building.get("HealthBarHeight")) * model_scale.y)
	building.set_meta("footprint", target)
