extends RefCounted
## Decoration along the lane edges (art-direction.md "환경 · 소품"): gas lamps, coal heaps, crates,
## oil drums, felled log stacks and the odd abandoned cart. Placed only on lane road cells right at
## the grass or forest edge, outside the base yards, plaza, jungle, oilfields and lane fortresses. They have no
## collision and do not block vision; they are scenery only. The set is built for the top lane and
## repeated by the map's 180-degree rotation, so both teams see the same roadside.
## Every part of every prop goes into one MultiMesh per part, so the whole set is a dozen draws.

const STEP := 4.5            # Distance along the lane between candidate spots.
const EDGE_INSET := 4.6      # From the lane centre line; the road is LANE_WIDTH / 2 = 6 wide.
const LAMP_EVERY := 3        # A lamp on every third spot, alternating sides.
const CLUTTER_SHARE := 0.45  # Share of the other spots that get a heap, crates, drums or logs.
const TOWER_CLEARANCE := 6.0 # Keep props off the lane fortresses and their surroundings.
const LAMP_SCALE := 1.3      # Lamps read at the game camera's height only when a little oversized.

const IRON := Color("3B434B")
const BRASS := Color("A88349")
const SOOT := Color("2A2622")
const COAL := Color("1E1C1B")
const WOOD := Color("5A4232")
const BARK := Color("6B4A33")
const TIMBER_END := Color("B89A6E")
const RUST := Color("7A3F2A")
const LAMP_GLOW := Color("FFD37A")

var builder
var parts := {}   # name -> {mesh, material, transforms}

func build(terrain_builder, parent: Node3D) -> void:
	builder = terrain_builder
	_define_parts()
	var curve: PackedVector2Array = builder.lane_curve()
	var spots := _spots(curve)
	var index := 0
	for spot in spots:
		var p: Vector2 = spot[0]
		var out: Vector2 = spot[1]
		var side: float = spot[2]
		var h := _hash(p)
		if index % LAMP_EVERY == 0 and int(index / LAMP_EVERY) % 2 == int(side > 0.0):
			_lamp(p, out)
		elif h < CLUTTER_SHARE:
			var pick := _hash(p + Vector2(3.1, 7.7))
			if spot[3] and pick < 0.45:
				_logs(p, out, h)
			elif pick < 0.62:
				_coal(p, h)
			elif pick < 0.78:
				_crates(p, out, h)
			elif pick < 0.93:
				_drums(p, h)
			else:
				_cart(p, out, h)
		index += 1
	var props := Node3D.new()
	props.name = "LaneProps"
	builder.attach(props, parent)
	for name in parts:
		var part: Dictionary = parts[name]
		var transforms: Array = part["transforms"]
		if transforms.is_empty():
			continue
		var multimesh := MultiMesh.new()
		multimesh.transform_format = MultiMesh.TRANSFORM_3D
		multimesh.mesh = part["mesh"]
		multimesh.instance_count = transforms.size() * 2
		for i in range(transforms.size()):
			var t: Transform3D = transforms[i]
			multimesh.set_instance_transform(i * 2, t)
			# The 180-degree turn about the map centre (map symmetry).
			multimesh.set_instance_transform(i * 2 + 1, Transform3D(Basis(Vector3.UP, PI), Vector3.ZERO) * t)
		var instance := MultiMeshInstance3D.new()
		instance.name = name
		instance.multimesh = multimesh
		instance.material_override = part["material"]
		instance.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF if name == "lamp_glow" else GeometryInstance3D.SHADOW_CASTING_SETTING_ON
		builder.attach(instance, props)

# Spots along both edges of the top lane: [position, outward direction, side, borders forest].
func _spots(curve: PackedVector2Array) -> Array:
	var spots := []
	var travelled := 0.0
	var next := STEP * 0.5
	for i in range(curve.size() - 1):
		var a := curve[i]
		var b := curve[i + 1]
		var length := a.distance_to(b)
		var dir := (b - a) / length
		var normal := Vector2(-dir.y, dir.x)
		while next <= travelled + length:
			var centre := a + dir * (next - travelled)
			for side in [-1.0, 1.0]:
				var out: Vector2 = normal * side
				var p: Vector2 = centre + out * EDGE_INSET
				var beyond: Vector2 = centre + out * (EDGE_INSET + 1.8)
				if _tile(p) == "R" and _tile(beyond) != "R" and _is_plain_lane(p):
					spots.append([p, out, side, _tile(beyond) == "T"])
			next += STEP
		travelled += length
	return spots

func _is_plain_lane(p: Vector2) -> bool:
	for tower in builder.map_data.get("towers", []):
		var at := Vector2(tower["pos"][0], tower["pos"][1])
		if p.distance_to(at) < TOWER_CLEARANCE or (-p).distance_to(at) < TOWER_CLEARANCE:
			return false
	var surface: Color = builder.road_surface(p)
	if surface.r < 0.5 or surface.g > 0.5 or surface.b > 0.5:
		return false
	for field in builder.map_data.get("oilFields", []):
		if builder.oil_contains(field, p):
			return false
	# Keep the turned copy clear too: it lands on the other lane at -p.
	var turned: Color = builder.road_surface(-p)
	return turned.r > 0.5 and turned.g < 0.5 and turned.b < 0.5 and _tile(-p) == "R"

func _tile(p: Vector2) -> String:
	var cell := Vector2i(floori((p.x - builder.map_origin.x) / builder.cell_size), floori((p.y - builder.map_origin.y) / builder.cell_size))
	if cell.y < 0 or cell.y >= builder.rows.size() or cell.x < 0 or cell.x >= builder.rows[0].length():
		return "#"
	return builder.rows[cell.y][cell.x]

func _hash(p: Vector2) -> float:
	return fposmod(sin(p.dot(Vector2(12.9898, 78.233))) * 43758.5453, 1.0)

# ── Parts ──

func _material(colour: Color, metallic := 0.0, roughness := 0.9, glow := false) -> StandardMaterial3D:
	var material := StandardMaterial3D.new()
	material.albedo_color = colour
	material.metallic = metallic
	material.roughness = roughness
	if glow:
		material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		material.emission_enabled = true
		material.emission = colour
	return material

func _part(name: String, mesh: Mesh, material: Material) -> void:
	parts[name] = {"mesh": mesh, "material": material, "transforms": []}

func _cylinder(top: float, bottom: float, height: float, sides := 8) -> CylinderMesh:
	var mesh := CylinderMesh.new()
	mesh.top_radius = top
	mesh.bottom_radius = bottom
	mesh.height = height
	mesh.radial_segments = sides
	mesh.rings = 1
	return mesh

func _box(size: Vector3) -> BoxMesh:
	var mesh := BoxMesh.new()
	mesh.size = size
	return mesh

func _define_parts() -> void:
	var iron := _material(IRON, 0.5, 0.6)
	_part("lamp_post", _cylinder(0.07, 0.09, 2.8, 6), iron)
	_part("lamp_foot", _cylinder(0.18, 0.24, 0.35, 8), iron)
	_part("lamp_arm", _box(Vector3(0.7, 0.07, 0.07)), iron)
	_part("lamp_cage", _box(Vector3(0.42, 0.07, 0.42)), _material(BRASS, 0.7, 0.35))
	_part("lamp_cap", _cylinder(0.02, 0.2, 0.16, 4), iron)
	_part("lamp_glow", _box(Vector3(0.3, 0.34, 0.3)), _material(LAMP_GLOW, 0.0, 1.0, true))
	_part("coal_heap", _cylinder(0.12, 1.0, 0.6, 7), _material(COAL, 0.1, 0.75))
	_part("coal_lump", _box(Vector3(0.28, 0.2, 0.24)), _material(SOOT, 0.1, 0.7))
	_part("crate", _box(Vector3(0.75, 0.6, 0.75)), _material(WOOD))
	_part("crate_band", _box(Vector3(0.79, 0.08, 0.79)), iron)
	_part("drum", _cylinder(0.3, 0.3, 0.85, 10), _material(RUST, 0.4, 0.65))
	_part("drum_rim", _cylinder(0.32, 0.32, 0.06, 10), iron)
	_part("log", _cylinder(0.2, 0.2, 2.2, 7), _material(BARK))
	_part("log_end", _cylinder(0.17, 0.17, 2.24, 7), _material(TIMBER_END))
	_part("cart_tub", _box(Vector3(1.5, 0.55, 0.9)), _material(WOOD))
	_part("cart_wheel", _cylinder(0.38, 0.38, 0.1, 10), iron)

func _add(name: String, at: Vector2, yaw: float, local: Transform3D) -> void:
	var place := Transform3D(Basis(Vector3.UP, yaw), Vector3(at.x, 0.0, at.y))
	parts[name]["transforms"].append(place * local)

func _yaw_of(out: Vector2) -> float:
	return atan2(-out.y, out.x)

# ── Props ──

func _lamp(p: Vector2, out: Vector2) -> void:
	var yaw := _yaw_of(-out)   # The arm reaches over the road.
	var size := Basis().scaled(Vector3.ONE * LAMP_SCALE)
	_add("lamp_foot", p, yaw, Transform3D(size, Vector3(0, 0.17, 0) * LAMP_SCALE))
	_add("lamp_post", p, yaw, Transform3D(size, Vector3(0, 1.4, 0) * LAMP_SCALE))
	_add("lamp_arm", p, yaw, Transform3D(size, Vector3(0.3, 2.65, 0) * LAMP_SCALE))
	# Brass plates above and below the glass, so the flame shows from the side and from above.
	_add("lamp_cage", p, yaw, Transform3D(size, Vector3(0.62, 2.53, 0) * LAMP_SCALE))
	_add("lamp_cage", p, yaw, Transform3D(size, Vector3(0.62, 2.17, 0) * LAMP_SCALE))
	_add("lamp_glow", p, yaw, Transform3D(size, Vector3(0.62, 2.35, 0) * LAMP_SCALE))
	_add("lamp_cap", p, yaw, Transform3D(size, Vector3(0.62, 2.64, 0) * LAMP_SCALE))

func _coal(p: Vector2, h: float) -> void:
	var yaw := h * TAU * 7.0
	var s := 0.8 + h * 0.5
	_add("coal_heap", p, yaw, Transform3D(Basis().scaled(Vector3(s, s * 0.9, s * 0.8)), Vector3(0, 0.27 * s, 0)))
	for i in range(3):
		var a := yaw + i * 2.1
		_add("coal_lump", p, a, Transform3D(Basis(Vector3(1, 0, 1).normalized(), 0.5 + i), Vector3(1.05 * s, 0.08, 0.2 * i)))

func _crates(p: Vector2, out: Vector2, h: float) -> void:
	var yaw := _yaw_of(out) + (h - 0.5) * 0.6
	var spots := [Vector3(0, 0.3, 0), Vector3(0.82, 0.3, 0.1), Vector3(0.35, 0.9, 0.05)]
	var count := 2 + int(h * 4.0) % 2
	for i in range(count):
		var turn := Basis(Vector3.UP, (h * 10.0 + i) * 0.4)
		_add("crate", p, yaw, Transform3D(turn, spots[i]))
		_add("crate_band", p, yaw, Transform3D(turn, spots[i] + Vector3(0, 0.12, 0)))

func _drums(p: Vector2, h: float) -> void:
	var yaw := h * TAU * 5.0
	var spots := [Vector3(0, 0, 0), Vector3(0.62, 0, 0.12), Vector3(0.25, 0, 0.58)]
	var count := 2 + int(h * 7.0) % 2
	for i in range(count):
		var spot: Vector3 = spots[i]
		_add("drum", p, yaw, Transform3D(Basis(), spot + Vector3(0, 0.43, 0)))
		_add("drum_rim", p, yaw, Transform3D(Basis(), spot + Vector3(0, 0.8, 0)))
		_add("drum_rim", p, yaw, Transform3D(Basis(), spot + Vector3(0, 0.12, 0)))
	if h > 0.2:  # One knocked over.
		_add("drum", p, yaw, Transform3D(Basis(Vector3.FORWARD, PI * 0.5), Vector3(-0.5, 0.3, 0.5)))

# Felled trunks stacked at the forest edge, waiting for a cart.
func _logs(p: Vector2, out: Vector2, h: float) -> void:
	var yaw := _yaw_of(out) + PI * 0.5 + (h - 0.5) * 0.3
	var lying := Basis(Vector3.FORWARD, PI * 0.5)
	var rows := [Vector3(0, 0.2, -0.42), Vector3(0, 0.2, 0), Vector3(0, 0.2, 0.42), Vector3(0.1, 0.55, -0.21), Vector3(-0.05, 0.55, 0.21)]
	var count := 3 + int(h * 9.0) % 3
	for i in range(count):
		_add("log", p, yaw, Transform3D(lying, rows[i]))
		_add("log_end", p, yaw, Transform3D(lying, rows[i]))

# An abandoned coal cart, one wheel off, tipped on its side.
func _cart(p: Vector2, out: Vector2, h: float) -> void:
	var yaw := _yaw_of(out) + (h - 0.5)
	var tilt := Basis(Vector3.RIGHT, 0.22)
	_add("cart_tub", p, yaw, Transform3D(tilt, Vector3(0, 0.55, 0)))
	_add("coal_heap", p, yaw, Transform3D(tilt.scaled(Vector3(0.6, 0.35, 0.4)), Vector3(0, 0.85, 0)))
	var wheel := Basis(Vector3.RIGHT, PI * 0.5)
	_add("cart_wheel", p, yaw, Transform3D(wheel, Vector3(-0.5, 0.36, 0.5)))
	_add("cart_wheel", p, yaw, Transform3D(wheel, Vector3(0.5, 0.36, 0.5)))
	_add("cart_wheel", p, yaw, Transform3D(wheel, Vector3(-0.5, 0.3, -0.5)))
	_add("cart_wheel", p, yaw, Transform3D(Basis(), Vector3(1.0, 0.05, -0.7)))
