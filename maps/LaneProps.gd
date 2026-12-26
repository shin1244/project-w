extends RefCounted
## Decoration along the lane edges (art-direction.md "환경 · 소품"): gas lamps and signal posts, coal heaps, crates,
## oil drums, felled log stacks, pipe and scrap piles, steam standpipes and the odd broken coal cart, all from the
## works kit (maps/WorksKit.gd). Placed only on lane road cells right at the grass or forest edge, outside the base
## yards, plaza, jungle, oilfields and lane fortresses. They have no collision and do not block vision; they are
## scenery only. The set is built for the top lane and repeated by the map's 180-degree rotation, so both teams see
## the same roadside.

const STEP := 4.2            # Distance along the lane between candidate spots.
const EDGE_INSET := 5.8      # From the lane centre line; the road is LANE_WIDTH / 2 = 7 wide.
const LAMP_EVERY := 3        # A post on every third spot, alternating sides.
const CLUTTER_SHARE := 0.6   # Share of the other spots that get a prop.
const TOWER_CLEARANCE := 6.0 # Keep props off the lane fortresses and their surroundings.
const VENT_CLEARANCE := 5.0  # A post in front of an ether vent would cover it on screen.
# [piece, size], dealt out in turn so every kind shows up. Log stacks only stand where the lane borders the forest.
const FOREST_CLUTTER := [["Logs", 0.8], ["CoalHeap", 0.72], ["Cart", 0.8], ["PipeStack", 0.75], ["Crates", 0.78],
	["Logs", 0.8], ["ScrapGears", 0.75], ["Drums", 0.75]]
const OPEN_CLUTTER := [["Standpipe", 0.85], ["Drums", 0.75], ["CoalHeap", 0.72], ["ScrapGears", 0.75], ["Crates", 0.78],
	["PipeStack", 0.75], ["Cart", 0.8]]

var builder

func build(terrain_builder, parent: Node3D) -> void:
	builder = terrain_builder
	var index := 0
	var dealt := [0, 0]
	for spot in _spots(builder.lane_curve()):
		var p: Vector2 = spot[0]
		var out: Vector2 = spot[1]
		var h := _hash(p)
		if index % LAMP_EVERY == 0 and int(index / LAMP_EVERY) % 2 == int(spot[2] > 0.0):
			# The arm reaches over the road.
			_put("Signal" if h < 0.2 else "Lamp", p, _yaw_of(-out), 1.0)
		elif h < CLUTTER_SHARE:
			var kinds: Array = FOREST_CLUTTER if spot[3] else OPEN_CLUTTER
			var kind: Array = kinds[dealt[int(spot[3])] % kinds.size()]
			dealt[int(spot[3])] += 1
			# Long piles lie along the road edge, a little askew.
			_put(kind[0], p, _yaw_of(out) + PI * 0.5 + (h / CLUTTER_SHARE - 0.5) * 0.7, kind[1] * (0.92 + _hash(p + Vector2(3.1, 7.7)) * 0.16))
		index += 1
	var props := Node3D.new()
	props.name = "LaneProps"
	builder.attach(props, parent)
	builder.kit.commit(builder, props)

func _put(piece: String, at: Vector2, yaw: float, size: float) -> void:
	var where := Transform3D(Basis(Vector3.UP, yaw).scaled(Vector3.ONE * size), Vector3(at.x, 0.0, at.y))
	builder.kit.add(piece, where)
	# The 180-degree turn about the map centre (map symmetry).
	builder.kit.add(piece, Transform3D(Basis(Vector3.UP, PI), Vector3.ZERO) * where)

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
	for vent in builder.map_data.get("etherVents", []):
		var at := Vector2(vent["center"][0], vent["center"][1])
		if p.distance_to(at) < VENT_CLEARANCE or (-p).distance_to(at) < VENT_CLEARANCE:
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

func _yaw_of(out: Vector2) -> float:
	return atan2(-out.y, out.x)
