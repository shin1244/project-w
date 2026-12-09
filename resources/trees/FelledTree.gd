@tool
extends Node3D

# What is left of a felled tree: a stump with a fresh cut, chips and the logging company's tag.
# Like Dota 2 there are no in-between stages: the stump stays until the server regrows the tree,
# then the full tree returns at once. A felled cell is open ground that can be built on, and
# a building or road on it removes this node. Visual only.

const Sculpt := preload("res://resources/trees/SculptedTree.gd")

## Oak, Pine, Birch, Linden: the same order as ResourceNode.VisualVariant.
@export_enum("Oak", "Pine", "Birch", "Linden") var species: int = 0:
	set(value):
		species = value
		_refresh()

const BARK := [Color(0.29, 0.235, 0.16), Color(0.275, 0.22, 0.16), Color(0.72, 0.725, 0.635), Color(0.43, 0.375, 0.31)]
const RADIUS := [0.29, 0.23, 0.205, 0.23]
const FRESH_WOOD := [Color(0.84, 0.66, 0.42), Color(0.88, 0.72, 0.47), Color(0.9, 0.8, 0.6), Color(0.85, 0.7, 0.5)]
const HEART_WOOD := [Color(0.6, 0.4, 0.22), Color(0.72, 0.5, 0.28), Color(0.78, 0.66, 0.46), Color(0.66, 0.5, 0.32)]
const TAG := Color(0.86, 0.82, 0.7)
const INK := Color(0.085, 0.11, 0.15)

static var _meshes: Dictionary = {}

var _stump: MeshInstance3D

func _ready() -> void:
	_refresh()

func _refresh() -> void:
	if not is_inside_tree():
		return
	if _stump == null or not is_instance_valid(_stump):
		_stump = MeshInstance3D.new()
		_stump.name = "Stump"
		add_child(_stump)
	# The same deterministic shape choice SculptedTree makes from the Visual rotation.
	var parent := get_parent() as Node3D
	var variant := posmod(int(parent.rotation.y * 137.0), 4) if parent != null else 0
	var key := species * 4 + variant
	if not _meshes.has(key):
		_meshes[key] = _stump_mesh(species, variant)
	_stump.mesh = _meshes[key]

static func _stump_mesh(tree: int, variant: int) -> ArrayMesh:
	var rng := RandomNumberGenerator.new()
	rng.seed = 5113 + tree * 907 + variant * 3061
	var wood := SurfaceTool.new()
	wood.begin(Mesh.PRIMITIVE_TRIANGLES)
	var radius: float = RADIUS[tree] * 1.12
	var bark: Color = BARK[tree]
	var height := rng.randf_range(0.34, 0.42)
	# The direction the tree fell: chips and the sawn branch lie that way, the hinge stands opposite.
	var fall := rng.randf() * TAU
	Sculpt._bough(wood, Vector3.ZERO, Vector3(0, height, 0), radius * 1.06, radius * 0.97, bark, rng)
	for i in 4:
		var angle := i * TAU / 4.0 + rng.randf_range(-0.3, 0.3)
		Sculpt._bough(wood, Vector3(0, height * 0.55, 0), Vector3(cos(angle), 0, sin(angle)) * radius * 1.55 + Vector3(0, 0.03, 0), radius * 0.42, 0.03, bark * 0.95, rng)
	var face_light: Color = FRESH_WOOD[tree]
	var face_dark: Color = HEART_WOOD[tree]
	_cut_face(wood, Vector3(0, height, 0), radius * 0.95, face_light, face_dark)
	# The hinge: splinters left standing on the high side of the cut.
	for i in 3:
		var angle := fall + PI + (i - 1) * 0.35
		var base := Vector3(cos(angle) * radius * 0.55, height, sin(angle) * radius * 0.55)
		Sculpt._bough(wood, base, base + Vector3(rng.randf_range(-0.03, 0.03), rng.randf_range(0.1, 0.18), rng.randf_range(-0.03, 0.03)), 0.045, 0.006, face_light * 0.92, rng)
	# The logging company's tin tally tag, nailed to the side.
	var tag_angle := fall + PI * 0.5
	var out := Vector3(cos(tag_angle), 0, sin(tag_angle))
	var side := out.cross(Vector3.UP)
	var tag_center := out * (radius * 1.02 + 0.012) + Vector3(0, height * 0.55, 0)
	_plate(wood, tag_center, side * 0.08, Vector3(0, 0.055, 0), out * 0.012, TAG)
	for d in [-1, 1]:
		_plate(wood, tag_center + side * 0.03 * d + out * 0.014, side * 0.011, Vector3(0, 0.032, 0), out * 0.004, INK)
	# Chips and sawdust thrown out on the side the tree fell.
	for i in 8:
		var a := fall + rng.randf_range(-0.9, 0.9)
		var d := rng.randf_range(radius * 1.4, radius * 3.6)
		var c := Vector3(cos(a) * d, 0.012, sin(a) * d)
		var r := rng.randf() * TAU
		var u := Vector3(cos(r), 0, sin(r)) * rng.randf_range(0.03, 0.06)
		var v := Vector3(-sin(r), 0, cos(r)) * rng.randf_range(0.02, 0.035)
		_flat(wood, c, u, v, face_light * rng.randf_range(0.85, 1.05))
	# A sawn-off branch lying where the crown came down.
	var a2 := fall + rng.randf_range(-0.3, 0.3)
	var start := Vector3(cos(a2), 0, sin(a2)) * radius * 1.6 + Vector3(0, 0.05, 0)
	var finish := start + Vector3(cos(a2 + 0.4), 0, sin(a2 + 0.4)) * 0.75 + Vector3(0, 0.03, 0)
	Sculpt._bough(wood, start, finish, 0.05, 0.018, bark * 0.95, rng)
	wood.set_material(Sculpt._material(true, tree == 2))
	return wood.commit()

# Growth rings on the cut: light sapwood outside, darker rings, heartwood in the middle.
static func _cut_face(surface: SurfaceTool, center: Vector3, radius: float, light: Color, dark: Color) -> void:
	var segments := 10
	var bands := [1.0, 0.78, 0.6, 0.38, 0.18]
	var colors := [light, light * 0.9, light, dark.lerp(light, 0.4), dark]
	for b in bands.size():
		var outer: float = bands[b]
		var inner: float = bands[b + 1] if b + 1 < bands.size() else 0.0
		for i in segments:
			var a0 := float(i) / segments * TAU
			var a1 := float(i + 1) / segments * TAU
			var p0 := _ring_point(center, radius * outer, a0)
			var p1 := _ring_point(center, radius * outer, a1)
			if inner <= 0.0:
				Sculpt._triangle(surface, center + Vector3(0, 0.005, 0), p0, p1, colors[b])
			else:
				var q0 := _ring_point(center, radius * inner, a0)
				var q1 := _ring_point(center, radius * inner, a1)
				Sculpt._quad(surface, p0, p1, q1, q0, colors[b])

static func _ring_point(center: Vector3, r: float, angle: float) -> Vector3:
	return center + Vector3(cos(angle) * r, 0.004, sin(angle) * r)

# A quad wound so it faces `outward` (SculptedTree._triangle culls the other side).
static func _facing_quad(surface: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, d: Vector3, outward: Vector3, color: Color) -> void:
	if (c - a).cross(b - a).dot(outward) < 0.0:
		Sculpt._quad(surface, a, d, c, b, color)
	else:
		Sculpt._quad(surface, a, b, c, d, color)

# A thin box: centre, half extents along three axes.
static func _plate(surface: SurfaceTool, c: Vector3, u: Vector3, v: Vector3, w: Vector3, color: Color) -> void:
	var corners := []
	for sz in [-1, 1]:
		for sy in [-1, 1]:
			for sx in [-1, 1]:
				corners.append(c + u * sx + v * sy + w * sz)
	var faces := [[0, 1, 3, 2], [4, 6, 7, 5], [0, 2, 6, 4], [1, 5, 7, 3], [2, 3, 7, 6], [0, 4, 5, 1]]
	for f in faces:
		var mid: Vector3 = (corners[f[0]] + corners[f[1]] + corners[f[2]] + corners[f[3]]) * 0.25
		_facing_quad(surface, corners[f[0]], corners[f[1]], corners[f[2]], corners[f[3]], mid - c, color)

# A flat chip or ash patch lying on the ground, visible from above.
static func _flat(surface: SurfaceTool, c: Vector3, u: Vector3, v: Vector3, color: Color) -> void:
	_facing_quad(surface, c - u - v, c - u + v, c + u + v, c + u - v, Vector3.UP, color)
