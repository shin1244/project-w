extends RefCounted
## Geometry and the visible road mask both follow the authoritative JSON cells.

const SUBDIVISIONS := 2
const BASE_X := 66.0
const LANE_WIDTH := 14.0
const OUTER_BUILD_WIDTH := 3.0
const WALL_THICKNESS := 2
# Occupied plinths are real W cells on both peers. Their decoration is
# enabled by map metadata, never added to fixtures or to harvested land.
const WORKS := [
	{"kind":"glasshouse", "center":[-20,-59], "size":[10,4]},
	{"kind":"boiler", "center":[14,-52], "size":[6,4]},
]
# Keep the east/west tips while opening broad grass shoulders above and below
# each town hall. The lanes remain reserved, so these bays cannot block traffic.
const BASE_MEADOW_RADII := Vector2(18.0, 24.0)
const TOP_LANE := [
	Vector2(-66, 0), Vector2(-58, -20), Vector2(-48, -32),
	Vector2(-21, -40), Vector2(0, -39), Vector2(21, -40),
	Vector2(48, -32), Vector2(58, -20), Vector2(66, 0),
]

# Mirrored on both axes: the plaza-to-oilfield road.
const TRAIL_SEGMENTS := [
	Vector4(0, 0, 16, 0), Vector4(16, 0, 29, 0),
]
# Northern half only; the southern half is the half-turn. The plaza no longer sends a
# straight spoke north. A crooked brook runs diagonally from the plaza to the top lane
# west of centre (its turn reaches the bottom lane east of centre), so the jungle reads
# as two diagonal pairs instead of four mirrored blocks. Only the eastern oilfield spur
# continues to the top lane; the western spur stops in the terrace.
const BROOK := [Vector2(0, 0), Vector2(-6, -11), Vector2(-14, -23), Vector2(-17, -38)]
# Both spurs leave the oilfield road at a slant, so the oilfield edge has no
# straight north-south cut.
const OIL_TO_LANE := [Vector2(28, 0), Vector2(29.5, -9), Vector2(34, -27), Vector2(35, -36)]
const OIL_TO_TERRACE := [Vector2(-30, 0), Vector2(-27, -13)]
const TRAIL_WIDTH := 6.0
const EVENT_RADIUS := 9.0
# In the northern half the western terrace opens onto the brook and the oilfield spur,
# the eastern arcade turns toward the lane. Rotate the pair, never reflect it.
const TERRACE := Vector2(-27, -17)
const TERRACE_BROOK := Vector2(-11, -18)
const ARCADE := Vector2(12, -17)
const ARCADE_BEND := Vector2(18, -24)
# Continue the apron to the centre of the oil spur without extending its reserved cells.
const ARCADE_JUNCTION := Vector2(31.5, ARCADE.y)
# Ether vents (server ether.go): the northern half; each has a 180-degree twin.
const ETHER_VENTS := {"brook": Vector2(-11, -18), "plaza": Vector2(14, -0.5), "lane": Vector2(0, -35)}
# Road edges bulge by up to this many cells, so clearings and trails do not read as
# drawn with a ruler. Only widens; it never narrows a gap the tests rely on.
const EDGE_WOBBLE := 1.6
const JUNGLE_RADII := Vector2(7, 6)
const JUNGLE_ENTRANCE_WIDTH := 4.0

# Buildable pockets open on one side of a trail. Keep the forest on the far side.
# Each core has a wider apron toward its approach, rotated with its opposite.
const JUNGLE_PLOTS := [
	[Vector2(-39, -20), Vector2(-34, -19)],
	[Vector2(-5, -24), Vector2(-10, -23)],
	[Vector2(22, -10), Vector2(26, -12)],
]

func is_jungle_plot(p: Vector2) -> bool:
	var q := p if p.y < 0 else -p
	for plot in JUNGLE_PLOTS:
		var core: Vector2 = plot[0]
		if q.distance_squared_to(core) < 16.0 or segment_distance(q, core, plot[1]) < 2.35:
			return true
	return false

const MAP_ORIGIN := Vector2(-85, -75)
const MAP_SIZE := Vector2i(170, 150)
const EXPANSION_PAD_X := -35.0
# The perimeter swells gently toward each expansion instead of adding a separate bastion.
# Raised-cosine profile: zero slope where it meets the original rim.
const EXPANSION_SWELL_HEIGHT := 14.0
const EXPANSION_SWELL_HALF_WIDTH := 41.5
# A dome-shaped grass bay standing on the lane's road edge: its whole base opens onto
# the lane for easy access and harassment, and its top curves smoothly into the forest.
const EXPANSION_BAY_SHIFT := 0.5 # Along the lane, toward the map center.
const EXPANSION_BAY_HALF_WIDTH := 9.5
const EXPANSION_BAY_HEIGHT := 10.0
const EXPANSION_BAY_ROUNDNESS := 2.5 # 2 is a half-ellipse; larger values square the shoulders.
const EXPANSION_BAY_Z := 47.0 # Site marker inside the bay; a store fits around it.
const EXPANSION_BUILD_SIZE := 4.0
# Wild ground beyond the top lane's north edge and the bottom lane's south edge: the rim swells out
# around a forest clearing at the map's centre line, a place jungle monsters could live
# (2026-12-15 user request). Only terrain for now; no monster spawns there (no activity area).
const OUTER_WILD_SWELL_HEIGHT := 21.0
const OUTER_WILD_SWELL_HALF_WIDTH := 36.0
const OUTER_WILD_CENTER := Vector2(0, -55)
const OUTER_WILD_RADII := Vector2(8, 6)
const OUTER_WILD_ENTRANCE_WIDTH := 4.0
const OIL_CLEARING_CENTER := Vector2(37.0, 0.0)
const OIL_CLEARING_RADII := Vector2(6.0, 10.0)
const OIL_ENTRANCE_X := 29.0
const OIL_ENTRANCE_Z := 9.0
const OIL_CONNECTION_WIDTH := 5.0
# The central clearings lean with the brook instead of standing upright. A half turn
# keeps the lean, so both teams get the same shape. Authoring only; metadata keeps radii.
const OIL_CLEARING_TILT := 0.5
# Older, soot-stained stone stretches held with iron straps break up the rim. Chosen per
# arc around the map centre and repeated by the 180-degree rotation.
const LANE_CURVE_STEPS := 4 # Ground.gdshader's lane_points holds 8 * 4 + 1 of them
const OLD_WALL_ARCS := 56
const OLD_WALL_SHARE := 0.3

var arena: Node3D
var map_data: Dictionary
var rows: Array
var map_origin: Vector2
var cell_size: float
var mesh_step: float

func generate(data: Dictionary) -> Node3D:
	map_data = data
	rows = map_data["rows"]
	map_origin = Vector2(map_data["originX"], map_data["originZ"])
	cell_size = float(map_data["cellSize"])
	mesh_step = cell_size / SUBDIVISIONS
	assert(not rows.is_empty() and not rows[0].is_empty() and cell_size > 0.0)
	for row: String in rows:
		assert(row.length() == rows[0].length())
		for tile in row:
			assert(tile in [".", "#", "T", "R", "W"])
	arena = Node3D.new()
	arena.name = "SymmetricArena"
	arena.set_meta("dimensions", Vector2(rows[0].length(), rows.size()) * cell_size)
	arena.set_meta("origin", map_origin)
	arena.set_meta("symmetry", "180-degree rotation around the map center")
	arena.set_meta("lane_width", LANE_WIDTH)
	arena.set_meta("note", "R: walkable stone road, no construction. .: buildable grass. T: harvestable forest.")
	build_terrain()
	build_walls()
	load("res://maps/SkyRampart.gd").new().build(self)
	build_underside()
	build_oilfields()
	load("res://maps/LaneProps.gd").new().build(self, arena)
	build_guides()
	return arena

func attach(node: Node, parent: Node = null) -> void:
	if parent == null:
		parent = arena
	parent.add_child(node)
	node.owner = arena

func lane_distance(p: Vector2) -> float:
	var q := Vector2(p.x, -absf(p.y))
	var distance := INF
	for i in range(TOP_LANE.size() - 1):
		distance = minf(distance, q.distance_to(Geometry2D.get_closest_point_to_segment(q, TOP_LANE[i], TOP_LANE[i + 1])))
	return distance

func segment_distance(p: Vector2, a: Vector2, b: Vector2) -> float:
	return p.distance_to(Geometry2D.get_closest_point_to_segment(p, a, b))

func trail_distance(p: Vector2) -> float:
	var q := p.abs()
	var distance := INF
	for edge: Vector4 in TRAIL_SEGMENTS:
		distance = minf(distance, segment_distance(q, Vector2(edge.x, edge.y), Vector2(edge.z, edge.w)))
	var north := p if p.y < 0 else -p
	distance = minf(distance, polyline_distance(north, OIL_TO_LANE))
	distance = minf(distance, polyline_distance(north, OIL_TO_TERRACE))
	return minf(distance, segment_distance(north, ARCADE_BEND, Vector2(ARCADE_BEND.x, -39)))

func brook_distance(p: Vector2) -> float:
	return polyline_distance(p if p.y < 0 else -p, BROOK)

func polyline_distance(p: Vector2, points: Array) -> float:
	var distance := INF
	for i in range(points.size() - 1):
		distance = minf(distance, segment_distance(p, points[i], points[i + 1]))
	return distance

# Smooth 0..1 noise in northern-half coordinates, so both teams get the same bulges.
func edge_noise(p: Vector2) -> float:
	var q := p if p.y < 0 else -p
	var n := 0.5 * sin(q.x * 0.41 + q.y * 0.23) + 0.3 * sin(q.x * 0.17 - q.y * 0.47 + 1.7) \
		+ 0.2 * sin(q.x * 0.73 + q.y * 0.61 + 4.1)
	return clampf(n * 0.5 + 0.5, 0.0, 1.0)

func activity_areas() -> Array:
	var areas: Array = [{"id": "center_event", "kind": "event", "center": [0.0, 0.0],
		"radii": [EVENT_RADIUS, EVENT_RADIUS], "entrances": [], "entranceWidth": 0.0}]
	for side in [Vector2(-1, -1), Vector2(1, -1), Vector2(-1, 1), Vector2(1, 1)]:
		var terrace: bool = side.x == side.y
		var direction: float = -side.y
		var center: Vector2 = (TERRACE if terrace else ARCADE) * direction
		var inner: Vector2 = (TERRACE_BROOK if terrace else ARCADE_BEND) * direction
		var outer: Vector2 = (Vector2(-29, -15) if terrace else Vector2(29, ARCADE.y)) * direction
		var label := ("n" if side.y < 0 else "s") + ("w" if side.x < 0 else "e")
		areas.append({"id": "jungle_" + label, "kind": "jungle", "center": [center.x, center.y],
			"radii": [JUNGLE_RADII.x, JUNGLE_RADII.y],
			"entrances": [[inner.x, inner.y], [outer.x, outer.y]],
			"entranceWidth": JUNGLE_ENTRANCE_WIDTH})
	return areas

func area_contains(area: Dictionary, p: Vector2) -> bool:
	var center := Vector2(area["center"][0], area["center"][1])
	var radii := Vector2(area["radii"][0], area["radii"][1])
	if ((p - center) / radii).length_squared() <= 1.0:
		return true
	for entry in area.get("entrances", []):
		if segment_distance(p, center, Vector2(entry[0], entry[1])) <= float(area["entranceWidth"]) * 0.5:
			return true
	return false

func expansion_sites() -> Array:
	return [
		{"id": "team1_expansion", "center": [EXPANSION_PAD_X, -EXPANSION_BAY_Z], "buildSize": [EXPANSION_BUILD_SIZE, EXPANSION_BUILD_SIZE]},
		{"id": "team2_expansion", "center": [-EXPANSION_PAD_X, EXPANSION_BAY_Z], "buildSize": [EXPANSION_BUILD_SIZE, EXPANSION_BUILD_SIZE]},
	]

# Ether vent ids and centres for the map file (etherVents); the server schedules the gas.
func ether_vents() -> Array:
	var vents := []
	for name: String in ETHER_VENTS:
		var p: Vector2 = ETHER_VENTS[name]
		var west := p.x < 0.0 or p.x == 0.0 and p.y < 0.0
		var north_id: String = ("west_" if west else "east_") + name if name != "lane" else "top_lane"
		var south_id: String = ("east_" if west else "west_") + name if name != "lane" else "bottom_lane"
		vents.append({"id": north_id, "center": [p.x, p.y]})
		vents.append({"id": south_id, "center": [-p.x, -p.y]})
	return vents

# Terrain metadata only: these seeps have no resource stock, commands, or pickable nodes.
func oil_fields() -> Array:
	return [
		{"id": "west_oilfield", "center": [-40.0, 0.0], "radii": [2.6, 3.6],
			"clearingCenter": [-OIL_CLEARING_CENTER.x, OIL_CLEARING_CENTER.y],
			"clearingRadii": [OIL_CLEARING_RADII.x, OIL_CLEARING_RADII.y], "supplySite": [-35.0, 6.0],
			"entrances": [[-OIL_ENTRANCE_X, -OIL_ENTRANCE_Z], [-OIL_ENTRANCE_X, OIL_ENTRANCE_Z]],
			"entranceWidth": OIL_CONNECTION_WIDTH},
		{"id": "east_oilfield", "center": [40.0, 0.0], "radii": [2.6, 3.6],
			"clearingCenter": [OIL_CLEARING_CENTER.x, OIL_CLEARING_CENTER.y],
			"clearingRadii": [OIL_CLEARING_RADII.x, OIL_CLEARING_RADII.y], "supplySite": [35.0, -6.0],
			"entrances": [[OIL_ENTRANCE_X, OIL_ENTRANCE_Z], [OIL_ENTRANCE_X, -OIL_ENTRANCE_Z]],
			"entranceWidth": OIL_CONNECTION_WIDTH},
		{"id": "northwest_oilfield", "center": [-35.0, -52.0], "radii": [3.6, 2.2],
			"clearingCenter": [-35.0, -52.0], "clearingRadii": [4.6, 3.0], "supplySite": [-35.0, -47.0]},
		{"id": "southeast_oilfield", "center": [35.0, 52.0], "radii": [3.6, 2.2],
			"clearingCenter": [35.0, 52.0], "clearingRadii": [4.6, 3.0], "supplySite": [35.0, 47.0]},
	]

func is_oilfield_clearing(p: Vector2) -> bool:
	# Central pockets open only toward the central road. Their home-base edge stays forest.
	for field in oil_fields():
		var center := Vector2(field["clearingCenter"][0], field["clearingCenter"][1])
		var radii := Vector2(field["clearingRadii"][0], field["clearingRadii"][1])
		var local := (p - center).rotated(-OIL_CLEARING_TILT) if field.has("entrances") else p - center
		if (local / radii).length_squared() <= 1.0:
			return true
		for entrance in field.get("entrances", []):
			if segment_distance(p, center, Vector2(entrance[0], entrance[1])) <= float(field["entranceWidth"]) * 0.5:
				return true
	return false

func oil_contains(field: Dictionary, p: Vector2) -> bool:
	var center := Vector2(field["center"][0], field["center"][1])
	var radii := Vector2(field["radii"][0], field["radii"][1])
	return ((p - center) / radii).length_squared() <= 1.0

func expansion_local(p: Vector2) -> Vector2:
	# Team 1's upper site and team 2's lower site are rotational counterparts.
	var q := p if p.y < 0.0 else -p
	return Vector2(q.x - EXPANSION_PAD_X, -q.y)

func is_expansion_clearing(p: Vector2) -> bool:
	# Height is measured from the road edge, so the base follows the lane's curve.
	var height := lane_distance(p) - LANE_WIDTH * 0.5
	if not outside_lanes(p) or height < 0.0:
		return false
	var q := expansion_local(p)
	if absf(q.x) <= 8.0 and q.y <= EXPANSION_BAY_Z + 2.0:
		return true
	return pow(absf(q.x - EXPANSION_BAY_SHIFT) / EXPANSION_BAY_HALF_WIDTH, EXPANSION_BAY_ROUNDNESS) \
		+ pow(height / EXPANSION_BAY_HEIGHT, EXPANSION_BAY_ROUNDNESS) <= 1.0

func is_base_meadow(p: Vector2) -> bool:
	return ((p.abs() - Vector2(BASE_X, 0)) / BASE_MEADOW_RADII).length_squared() <= 1.0

# Extra rim depth along the lane, measured from the expansion pad's X.
func expansion_swell(p: Vector2) -> float:
	var q := expansion_local(p)
	if absf(q.x) >= EXPANSION_SWELL_HALF_WIDTH:
		return 0.0
	# Keep a continuous strip of woodland behind the lane between the two courts.
	var edge := maxf(0.0, absf(q.x) - 12.0) / (EXPANSION_SWELL_HALF_WIDTH - 12.0)
	return EXPANSION_SWELL_HEIGHT * 0.5 * (1.0 + cos(PI * edge))

# Extra rim depth around the outer wild clearing, mirrored onto the bottom lane by |z|.
func outer_wild_swell(p: Vector2) -> float:
	if absf(p.x) >= OUTER_WILD_SWELL_HALF_WIDTH:
		return 0.0
	return OUTER_WILD_SWELL_HEIGHT * 0.5 * (1.0 + cos(PI * p.x / OUTER_WILD_SWELL_HALF_WIDTH))

func is_outer_wild_clearing(p: Vector2) -> bool:
	var q := Vector2(p.x, -absf(p.y))
	if ((q - OUTER_WILD_CENTER) / OUTER_WILD_RADII).length_squared() <= 1.0:
		return true
	# One path from the lane's outer edge into the clearing.
	return segment_distance(q, OUTER_WILD_CENTER, Vector2(OUTER_WILD_CENTER.x, OUTER_WILD_CENTER.y + 12.0)) <= OUTER_WILD_ENTRANCE_WIDTH * 0.5

func outside_lanes(p: Vector2) -> bool:
	return not Geometry2D.is_point_in_polygon(Vector2(p.x, -absf(p.y)), PackedVector2Array(TOP_LANE))

func is_expansion_land(p: Vector2) -> bool:
	# Widen the lane-side rim band itself, so the wall keeps one continuous curve.
	return outside_lanes(p) and lane_distance(p) <= \
		LANE_WIDTH * 0.5 + OUTER_BUILD_WIDTH + WALL_THICKNESS + maxf(expansion_swell(p), outer_wild_swell(p))

# Outside the lane loop everything up to the wall is forest, except the town-hall
# meadows and the expansion bays. Lane and wall cells are excluded by their tiles.
func is_outer_forest(p: Vector2) -> bool:
	return outside_lanes(p) and not is_base_meadow(p) and not is_expansion_clearing(p) and not is_windbreak_approach(p)

# Used only when authoring the map. Gameplay and rendering read its saved R cells.
func is_road(p: Vector2) -> bool:
	# Reserve just the seep using the existing walkable/no-construction tile.
	# Its terrain material replaces paving; no new terrain or resource rule is needed.
	for field in oil_fields():
		if oil_contains(field, p):
			return true
	var wobble := EDGE_WOBBLE * edge_noise(p)
	for area in activity_areas():
		if area_contains(area, p):
			return true
		if area["kind"] == "jungle":
			var radii := Vector2(area["radii"][0], area["radii"][1])
			var center := Vector2(area["center"][0], area["center"][1])
			if ((p - center) / (radii + Vector2.ONE * wobble)).length_squared() <= 1.0:
				return true
	if outside_lanes(p) and is_outer_wild_clearing(p):
		return true
	return lane_distance(p) <= LANE_WIDTH * 0.5 \
		or trail_distance(p) <= TRAIL_WIDTH * 0.5 \
		or brook_distance(p) <= TRAIL_WIDTH * 0.5 + wobble \
		or p.abs().distance_to(Vector2(BASE_X, 0)) <= 11.0 \
		or p.length() <= 5.0

func is_initial_forest(p: Vector2) -> bool:
	# Retain the forest boundary; the road mask carves clearings inside the parcels.
	# Mirroring into the upper half lets the lane polyline enclose the full interior.
	# The planting tool excludes every road/wall cell in each complete 2x2 footprint.
	return not outside_lanes(p) or is_outer_forest(p)

func industrial_sites() -> Array:
	var sites := []
	for site in WORKS:
		for direction in [-1, 1]:
			sites.append({"kind":site.kind, "size":site.size,
				"center":[site.center[0] * direction, site.center[1] * direction]})
	return sites

# Two grass approaches stop at the windbreak, leaving the middle harvestable.
func is_windbreak_approach(p: Vector2) -> bool:
	var q := p if p.y < 0 else -p
	return absf(q.y + 52) < 2.5 and q.x > -31 and q.x < 0 and absf(q.x + 18) > 4

func is_arena_land(p: Vector2) -> bool:
	# Follow the lanes closely: retain a narrow forest strip before the wall.
	# Rounded base ends preserve the east/west extent while the north/south rim shrinks.
	return not outside_lanes(p) \
		or is_expansion_land(p) \
		or lane_distance(p) <= LANE_WIDTH * 0.5 + OUTER_BUILD_WIDTH + WALL_THICKNESS \
		or is_base_meadow(p)

# The same cells used by the Go server define the visible surface.
# T still has ground underneath; resource blocking is handled by the server.
func inside(p: Vector2) -> bool:
	var cell := Vector2i(floori((p.x - map_origin.x) / cell_size), floori((p.y - map_origin.y) / cell_size))
	return cell.y >= 0 and cell.y < rows.size() and cell.x >= 0 and cell.x < rows[0].length() and rows[cell.y][cell.x] != "#"

func vertex(x: float, z: float) -> Vector3:
	return Vector3(x, 0.0, z)

func triangle(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, cliff := false) -> void:
	var normal := (b - a).cross(c - a).normalized()
	var center := (a + b + c) / 3.0
	var color := Color.WHITE
	if cliff:
		color = Color(0.25, 0.26, 0.24).lerp(Color(0.36, 0.34, 0.29), clampf((center.y + 4.5) / 8.0, 0, 1))
	# Godot front faces use clockwise winding; the geometric normal above
	# points outward, so submit the last two vertices in reverse order.
	for point in [a, c, b]:
		if cliff:
			st.set_normal(normal)
			st.set_color(color)
		else:
			st.set_normal(Vector3.UP)
			st.set_color(Color.WHITE)
		st.add_vertex(point)

func build_terrain() -> void:
	var top := SurfaceTool.new()
	var sides := SurfaceTool.new()
	top.begin(Mesh.PRIMITIVE_TRIANGLES)
	sides.begin(Mesh.PRIMITIVE_TRIANGLES)
	var count := 0
	for x in range(rows[0].length() * SUBDIVISIONS):
		for z in range(rows.size() * SUBDIVISIONS):
			var corner := map_origin + Vector2(x, z) * mesh_step
			var center := corner + Vector2.ONE * mesh_step * 0.5
			if not inside(center):
				continue
			var a := vertex(corner.x, corner.y)
			var b := vertex(corner.x + mesh_step, corner.y)
			var c := vertex(corner.x + mesh_step, corner.y + mesh_step)
			var d := vertex(corner.x, corner.y + mesh_step)
			# Mirror the diagonal too, so the collision mesh is exactly symmetric.
			if (center.x < 0) == (center.y < 0):
				triangle(top, a, d, c)
				triangle(top, a, c, b)
			else:
				triangle(top, a, d, b)
				triangle(top, b, d, c)
			count += 2
			var edges := [[a, b, Vector2(0, -1)], [b, c, Vector2(1, 0)], [c, d, Vector2(0, 1)], [d, a, Vector2(-1, 0)]]
			for edge in edges:
				if inside(center + edge[2] * mesh_step):
					continue
				var low_a := Vector3(edge[0].x, -4.5, edge[0].z)
				var low_b := Vector3(edge[1].x, -4.5, edge[1].z)
				triangle(sides, edge[0], edge[1], low_b, true)
				triangle(sides, edge[0], low_b, low_a, true)
	var material := StandardMaterial3D.new()
	material.vertex_color_use_as_albedo = true
	material.vertex_color_is_srgb = true
	material.roughness = 0.95
	material.cull_mode = BaseMaterial3D.CULL_DISABLED
	var ground_material := ShaderMaterial.new()
	ground_material.shader = load("res://maps/materials/Ground.gdshader")
	var road_image := Image.create(rows[0].length(), rows.size(), false, Image.FORMAT_R8)
	var surface_image := Image.create(rows[0].length(), rows.size(), false, Image.FORMAT_RGBA8)
	for z in range(rows.size()):
		for x in range(rows[z].length()):
			var p := map_origin + (Vector2(x, z) + Vector2.ONE * 0.5) * cell_size
			var oil_reserved := false
			for field in map_data.get("oilFields", []):
				if oil_contains(field, p):
					oil_reserved = true
					break
			# Oilfield R cells retain their rules but show grass under the shared fissure model.
			road_image.set_pixel(x, z, Color.WHITE if rows[z][x] == "R" and not oil_reserved else Color.BLACK)
			surface_image.set_pixel(x, z, road_surface(p))
	ground_material.set_shader_parameter("road_mask", ImageTexture.create_from_image(road_image))
	ground_material.set_shader_parameter("surface_mask", ImageTexture.create_from_image(surface_image))
	ground_material.set_shader_parameter("lane_points", lane_curve())
	# Mirrored pairs. Only this arena has these clearings, not the small test maps.
	if map_data.has("industrialSites"):
		ground_material.set_shader_parameter("junctions", PackedVector2Array([
			TERRACE_BROOK, ARCADE_BEND, ARCADE_JUNCTION]))
		ground_material.set_shader_parameter("impact_sites", PackedVector3Array([
			Vector3(TERRACE.x, TERRACE.y, 5.3), Vector3(ARCADE.x, ARCADE.y, 4.7),
			Vector3(OUTER_WILD_CENTER.x, OUTER_WILD_CENTER.y, 6.2)]))
	ground_material.set_shader_parameter("map_origin", map_origin)
	ground_material.set_shader_parameter("map_size", Vector2(rows[0].length(), rows.size()) * cell_size)
	top.set_material(ground_material)
	sides.set_material(material)
	var ground := MeshInstance3D.new()
	ground.name = "TerrainSurface"
	var terrain_mesh := top.commit()
	ground.mesh = terrain_mesh
	attach(ground)
	var body := StaticBody3D.new()
	body.name = "TerrainCollision"
	attach(body)
	var shape := CollisionShape3D.new()
	shape.name = "SurfaceShape"
	var collision := ground.mesh.create_trimesh_shape()
	shape.shape = collision
	attach(shape, body)
	var edge_mesh := MeshInstance3D.new()
	edge_mesh.name = "OuterCliffs"
	edge_mesh.mesh = sides.commit()
	attach(edge_mesh)
	print("Terrain triangles: ", count)
	print("PASS: flat terrain generated from ", rows[0].length(), " x ", rows.size(), " map cells")

# The top lane's centre line rounded through its corners (Catmull-Rom, LANE_CURVE_STEPS points per
# segment), so the track in Ground.gdshader bends instead of kinking. Minions still walk the JSON lanes.
func lane_curve() -> PackedVector2Array:
	var curve := PackedVector2Array()
	var last := TOP_LANE.size() - 1
	for i in range(last):
		var p0: Vector2 = TOP_LANE[maxi(i - 1, 0)]
		var p1: Vector2 = TOP_LANE[i]
		var p2: Vector2 = TOP_LANE[i + 1]
		var p3: Vector2 = TOP_LANE[mini(i + 2, last)]
		for step in range(LANE_CURVE_STEPS):
			var t := float(step) / LANE_CURVE_STEPS
			curve.append(0.5 * ((2.0 * p1) + (p2 - p0) * t + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t * t
				+ (3.0 * p1 - p0 - 3.0 * p2 + p3) * t * t * t))
	curve.append(TOP_LANE[last])
	return curve

# Which paving a road cell shows (Ground.gdshader surface_mask): R lane brick with the track,
# G works-yard earth (bases, spawn yards, jungle clearings), B the plaza's brick rings, A coal dust.
# Road cells with none of them are cinder paths. Every cell gets a value, so the linear filter does
# not fade a surface toward its grass edge; the road mask alone decides road or grass.
func road_surface(p: Vector2) -> Color:
	var base := p.abs().distance_to(Vector2(BASE_X, 0)) <= 11.5
	var yard := base
	var coal := base
	var plaza := is_outer_wild_clearing(p)
	for area in map_data.get("activityAreas", []):
		if not area_contains(area, p):
			continue
		match area["kind"]:
			"spawn":
				yard = true
				coal = true
			"jungle":
				plaza = true
			"event":
				plaza = true
	var lane := not yard and not plaza and lane_distance(p) <= LANE_WIDTH * 0.5 + 1.5
	return Color(float(lane), float(yard), float(plaza), float(coal))

func wall_face(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, d: Vector3) -> void:
	st.set_normal((b - a).cross(c - a).normalized())
	for point in [a, c, b, a, d, c]:
		st.add_vertex(point)

func wall_box(st: SurfaceTool, lo: Vector3, size: Vector3) -> void:
	var hi := lo + size
	wall_face(st, Vector3(lo.x, hi.y, lo.z), Vector3(lo.x, hi.y, hi.z), hi, Vector3(hi.x, hi.y, lo.z))
	wall_face(st, lo, Vector3(lo.x, hi.y, lo.z), Vector3(hi.x, hi.y, lo.z), Vector3(hi.x, lo.y, lo.z))
	wall_face(st, Vector3(hi.x, lo.y, lo.z), Vector3(hi.x, hi.y, lo.z), hi, Vector3(hi.x, lo.y, hi.z))
	wall_face(st, Vector3(hi.x, lo.y, hi.z), hi, Vector3(lo.x, hi.y, hi.z), Vector3(lo.x, lo.y, hi.z))
	wall_face(st, Vector3(lo.x, lo.y, hi.z), Vector3(lo.x, hi.y, hi.z), Vector3(lo.x, hi.y, lo.z), lo)

func is_old_wall(center: Vector2) -> bool:
	var arc := posmod(floori((atan2(center.y, center.x) + PI) / TAU * OLD_WALL_ARCS), OLD_WALL_ARCS / 2)
	return absf(fmod(sin(arc * 12.9898 + 4.1) * 43758.5453, 1.0)) < OLD_WALL_SHARE

func is_wall_cell(x: int, z: int) -> bool:
	return z >= 0 and z < rows.size() and x >= 0 and x < rows[z].length() and rows[z][x] == "W"

# Rotation-invariant cell hash, so wall fittings repeat under the map's 180-degree symmetry.
func wall_hash(center: Vector2, salt: float) -> float:
	var key := Vector3(absf(center.x), absf(center.y), signf(center.x * center.y) + salt)
	return absf(fmod(sin(key.dot(Vector3(12.9898, 78.233, 37.719))) * 43758.5453, 1.0))

# Iron and gilt on every face that looks onto open ground. All of it stays within 0.15m of the
# wall, so the cells beside it keep their flat ground (tests/check_arena.gd).
func wall_fittings(iron: SurfaceTool, gold: SurfaceTool, x: int, z: int, p: Vector2, aged: bool) -> void:
	var center := p + Vector2.ONE * cell_size * 0.5
	var buttress := (floori(absf(center.x)) + floori(absf(center.y))) % 5 == 0
	var crest := not aged and not buttress and wall_hash(center, 1.0) < 0.07
	for side: Vector2i in [Vector2i(1, 0), Vector2i(-1, 0), Vector2i(0, 1), Vector2i(0, -1)]:
		var nx := x + side.x
		var nz := z + side.y
		if nz < 0 or nz >= rows.size() or nx < 0 or nx >= rows[nz].length() or rows[nz][nx] in ["W", "#"]:
			continue
		var along := Vector3(absf(side.y), 0, absf(side.x))
		var out := Vector3(side.x, 0, side.y)
		var face := Vector3(center.x, 0, center.y) + out * cell_size * 0.5
		# Riveted plate bands at the plinth and two thirds up.
		for band in [[0.38, 0.14], [1.62, 0.1]]:
			var size: Vector3 = along * cell_size + out.abs() * 0.04 + Vector3(0, band[1], 0)
			wall_box(iron, face + out * 0.02 + Vector3(0, band[0], 0) - size * 0.5, size)
		if buttress:
			# A rolled-steel I-beam: web against the brick, flange facing out.
			var web: Vector3 = along * 0.08 + out.abs() * 0.12 + Vector3(0, 2.4, 0)
			wall_box(iron, face + out * 0.06 + Vector3(0, 1.2, 0) - web * 0.5, web)
			var flange: Vector3 = along * 0.3 + out.abs() * 0.03 + Vector3(0, 2.4, 0)
			wall_box(iron, face + out * 0.135 + Vector3(0, 1.2, 0) - flange * 0.5, flange)
		if aged and not buttress and (x + z) % 2 == 0:
			# Older stretches are held together with iron straps.
			var strap: Vector3 = along * 0.14 + out.abs() * 0.05 + Vector3(0, 2.3, 0)
			wall_box(iron, face + out * 0.025 + Vector3(0, 1.2, 0) - strap * 0.5, strap)
		if crest:
			# A gilt company crest on an iron backing, with a dark bar across it.
			var top := face + Vector3(0, 2.05, 0)
			heater_shield(iron, top + out * 0.03, along, out, 0.82, 0.98)
			heater_shield(gold, top + out * 0.05 - Vector3(0, 0.05, 0), along, out, 0.68, 0.84)
			var bar: Vector3 = along * 0.5 + out.abs() * 0.02 + Vector3(0, 0.09, 0)
			wall_box(iron, top + out * 0.065 - Vector3(0, 0.36, 0) - bar * 0.5, bar)

# A flat heater shield facing out: straight top and sides curving to a point. top is its top centre.
func heater_shield(st: SurfaceTool, top: Vector3, along: Vector3, out: Vector3, width: float, height: float) -> void:
	var outline: Array[Vector2] = [Vector2(-0.5, 0), Vector2(0.5, 0), Vector2(0.5, -0.42)]
	for i in range(1, 6):
		var t := i / 6.0
		outline.append(Vector2(0.5 * cos(t * PI * 0.5), -0.42 - 0.58 * sin(t * PI * 0.5)))
	outline.append(Vector2(0, -1))
	for i in range(5, 0, -1):
		var t := i / 6.0
		outline.append(Vector2(-0.5 * cos(t * PI * 0.5), -0.42 - 0.58 * sin(t * PI * 0.5)))
	outline.append(Vector2(-0.5, -0.42))
	var middle := top + Vector3(0, -0.45 * height, 0)
	for i in range(outline.size()):
		var a: Vector2 = outline[i]
		var b: Vector2 = outline[(i + 1) % outline.size()]
		var pa := top + along * a.x * width + Vector3(0, a.y * height, 0)
		var pb := top + along * b.x * width + Vector3(0, b.y * height, 0)
		var normal := (pa - middle).cross(pb - middle)
		if normal.dot(out) < 0:
			var swap := pa
			pa = pb
			pb = swap
		st.set_normal(out)
		for point in [middle, pb, pa]:
			st.add_vertex(point)

func build_walls() -> void:
	var st := SurfaceTool.new()
	var old := SurfaceTool.new()
	var iron := SurfaceTool.new()
	var gold := SurfaceTool.new()
	for tool: SurfaceTool in [st, old, iron, gold]:
		tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	var count := 0
	var old_count := 0
	for z in range(rows.size()):
		for x in range(rows[z].length()):
			if rows[z][x] != "W":
				continue
			var p := map_origin + Vector2(x, z) * cell_size
			var center := p + Vector2.ONE * cell_size * 0.5
			var aged := is_old_wall(center)
			var target := old if aged else st
			# Keep both courses inside the original wall collider.
			wall_box(target, Vector3(p.x, 0, p.y), Vector3(cell_size, 2.4, cell_size))
			wall_box(target, Vector3(p.x, 2.4, p.y), Vector3(cell_size, 0.2, cell_size))
			wall_fittings(iron, gold, x, z, p, aged)
			if aged:
				old_count += 1
			count += 1
	if count == 0:
		return
	var material := ShaderMaterial.new()
	material.shader = load("res://maps/materials/Wall.gdshader")
	st.set_material(material)
	var old_material := ShaderMaterial.new()
	old_material.shader = material.shader
	old_material.set_shader_parameter("brick_dark", Color(0.52, 0.51, 0.48))
	old_material.set_shader_parameter("brick_light", Color(0.75, 0.73, 0.66))
	old_material.set_shader_parameter("mortar_color", Color(0.4, 0.38, 0.35))
	old_material.set_shader_parameter("cap_color", Color(0.58, 0.57, 0.52))
	old_material.set_shader_parameter("soot_strength", 0.32)
	old_material.set_shader_parameter("colour_fade", 0.3)
	old.set_material(old_material)
	var iron_material := StandardMaterial3D.new()
	iron_material.albedo_color = Color("2f363d")
	iron_material.metallic = 0.5
	iron_material.roughness = 0.55
	iron.set_material(iron_material)
	var gold_material := StandardMaterial3D.new()
	gold_material.albedo_color = Color("d9ae45")
	gold_material.metallic = 0.85
	gold_material.roughness = 0.5
	gold.set_material(gold_material)
	var wall := MeshInstance3D.new()
	wall.name = "OuterWalls"
	wall.mesh = st.commit()
	if old_count > 0:
		old.commit(wall.mesh)
	iron.commit(wall.mesh)
	gold.commit(wall.mesh)
	attach(wall)
	var body := StaticBody3D.new()
	body.name = "WallCollision"
	attach(body)
	var shape := CollisionShape3D.new()
	shape.name = "WallShape"
	shape.shape = wall.mesh.create_trimesh_shape()
	attach(shape, body)
	print("Outer wall cells: ", count, " (old: ", old_count, ")")

func build_guides() -> void:
	var guides := Node3D.new()
	guides.name = "LayoutGuides"
	attach(guides)
	# Future event/monster spawns have named anchors without adding collision props.
	for area in map_data.get("activityAreas", []):
		var marker := Marker3D.new()
		marker.name = area["id"]
		marker.position = Vector3(area["center"][0], 0, area["center"][1])
		marker.set_meta("kind", area["kind"])
		marker.set_meta("radii", Vector2(area["radii"][0], area["radii"][1]))
		attach(marker, guides)
	for site in map_data.get("expansionSites", []):
		var marker := Marker3D.new()
		marker.name = site["id"]
		marker.position = Vector3(site["center"][0], 0, site["center"][1])
		marker.set_meta("kind", "expansion")
		attach(marker, guides)
	for entry in [["BlueSpawn", Vector3(-BASE_X, 0, 0)], ["RedSpawn", Vector3(BASE_X, 0, 0)], ["Center", Vector3.ZERO], ["BlueResourceArea", Vector3(-40, 0, 14)], ["RedResourceArea", Vector3(40, 0, 14)]]:
		var marker := Marker3D.new()
		marker.name = entry[0]
		marker.position = entry[1]
		attach(marker, guides)
	for entry in [["TopLane", 1.0], ["BottomLane", -1.0]]:
		var path := Path3D.new()
		path.name = entry[0]
		path.curve = Curve3D.new()
		for point in TOP_LANE:
			path.curve.add_point(Vector3(point.x, 0.06, point.y * entry[1]))
		attach(path, guides)
	var length_top: float = guides.get_node("TopLane").curve.get_baked_length()
	var length_bottom: float = guides.get_node("BottomLane").curve.get_baked_length()
	assert(is_equal_approx(length_top, length_bottom))
	print("PASS: equal lane lengths: ", length_top)

func build_oilfields() -> void:
	if map_data.get("oilFields", []).is_empty():
		return
	var fields := Node3D.new()
	fields.name = "OilfieldTerrain"
	attach(fields)
	# Map radii reserve construction space; all sites share one unscaled, unrotated model.
	var oilfield_scene: PackedScene = load("res://maps/Oilfield.tscn")
	for field in map_data.get("oilFields", []):
		var site: Node3D = oilfield_scene.instantiate()
		site.name = field["id"]
		site.position = Vector3(field["center"][0], 0, field["center"][1])
		attach(site, fields)

# --- Underside and edge mist ---------------------------------------------------------------
# The island should read as a city floating in the sky, not a board laid on a backdrop: under the
# cliffs a dark rock keel drops steeply (so it shows below the near rim from the match camera)
# before tapering away, clamped by iron hoops and braced by girders that stick out under the cliff
# edge. Bands of drifting mist at three heights hug the rim so the wall meets the cloud sea through
# layers. All of it is unshaded (shading is baked into vertex colours) and has no collision, so
# picking, block graphics and the fog of war (island only, docs/art-direction.md) ignore it.
const UNDERSIDE_ANGLES := 192
const UNDERSIDE_RINGS := [[-4.4, 1.0], [-8.0, 0.99], [-12.0, 0.95], [-16.0, 0.82], [-20.0, 0.6], [-24.0, 0.34], [-27.0, 0.12]]
const UNDERSIDE_TIP := -30.0
const UNDERSIDE_SUN := Vector3(0.216, -0.867, -0.448) # Main's DirectionalLight3D travel direction.
# [name, height, inner and outer radius as rim fractions, opacity, noise seed]
const EDGE_MIST := [["EdgeMistWall", -0.6, 0.995, 1.1, 0.5, 0.0], ["EdgeMistKeel", -7.0, 0.98, 1.24, 0.42, 0.37],
	["EdgeMistDeep", -16.0, 0.8, 1.45, 0.6, 0.71]]

# Outer island radius along each direction from the map centre, averaged over neighbours so the
# keel and the mist follow the rim without its cell steps (the cliffs poke out past it in places).
func rim_radii() -> PackedFloat32Array:
	var raw := PackedFloat32Array()
	var limit := Vector2(rows[0].length(), rows.size()).length() * cell_size * 0.5
	for i in range(UNDERSIDE_ANGLES):
		var angle := TAU * i / UNDERSIDE_ANGLES
		var dir := Vector2(cos(angle), sin(angle))
		var edge := 0.0
		var r := 0.0
		while r < limit:
			if inside(dir * r):
				edge = r
			r += cell_size * 0.5
		raw.append(edge)
	var radii := PackedFloat32Array()
	radii.resize(UNDERSIDE_ANGLES)
	for i in range(UNDERSIDE_ANGLES):
		var total := 0.0
		for k in range(-3, 4):
			total += raw[(i + k + UNDERSIDE_ANGLES) % UNDERSIDE_ANGLES]
		radii[i] = total / 7.0
	return radii

func baked_shade(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, base: Color) -> void:
	var normal := (b - a).cross(c - a).normalized()
	var light := clampf(normal.dot(-UNDERSIDE_SUN), 0.0, 1.0)
	var colour := base * (0.42 + 0.58 * light)
	colour.a = 1.0
	st.set_color(colour)
	for point in [a, c, b]:
		st.add_vertex(point)

func rim_point(radii: PackedFloat32Array, i: int, factor: float, y: float, roughen := 0.0) -> Vector3:
	var index := (i + UNDERSIDE_ANGLES) % UNDERSIDE_ANGLES
	var angle := TAU * index / UNDERSIDE_ANGLES
	var wobble := 1.0 + roughen * (sin(angle * 7.0 + y) * 0.5 + sin(angle * 17.0 - y * 1.7) * 0.5)
	var r := radii[index] * factor * wobble
	return Vector3(cos(angle) * r, y, sin(angle) * r)

func iron_beam(st: SurfaceTool, from: Vector3, to: Vector3, width: float, colour: Color) -> void:
	var along := (to - from).normalized()
	var side := along.cross(Vector3.UP)
	if side.length_squared() < 0.0001:
		side = Vector3.RIGHT
	side = side.normalized() * width * 0.5
	var up := side.cross(along).normalized() * width * 0.5
	var corners := [side + up, -side + up, -side - up, side - up]
	for k in range(4):
		var p0: Vector3 = corners[k]
		var p1: Vector3 = corners[(k + 1) % 4]
		baked_shade(st, from + p0, to + p0, to + p1, colour)
		baked_shade(st, from + p0, to + p1, from + p1, colour)

func build_underside() -> void:
	var radii := rim_radii()
	var rock := SurfaceTool.new()
	rock.begin(Mesh.PRIMITIVE_TRIANGLES)
	var rock_top := Color(0.24, 0.23, 0.23)
	var rock_low := Color(0.13, 0.13, 0.15)
	for ring in range(UNDERSIDE_RINGS.size() - 1):
		var upper: Array = UNDERSIDE_RINGS[ring]
		var lower: Array = UNDERSIDE_RINGS[ring + 1]
		var colour := rock_top.lerp(rock_low, float(ring) / (UNDERSIDE_RINGS.size() - 2))
		for i in range(UNDERSIDE_ANGLES):
			var a := rim_point(radii, i, upper[1], upper[0], 0.0 if ring == 0 else 0.04)
			var b := rim_point(radii, i + 1, upper[1], upper[0], 0.0 if ring == 0 else 0.04)
			var c := rim_point(radii, i + 1, lower[1], lower[0], 0.04)
			var d := rim_point(radii, i, lower[1], lower[0], 0.04)
			# Outward-facing: (b - a) x (c - a) points away from the keel's axis.
			baked_shade(rock, a, c, b, colour)
			baked_shade(rock, a, d, c, colour)
	# A lid where the averaged keel reaches past a cliff step, so nothing looks into the shell.
	var top: Array = UNDERSIDE_RINGS[0]
	for i in range(UNDERSIDE_ANGLES):
		baked_shade(rock, rim_point(radii, i, 0.9, top[0]), rim_point(radii, i + 1, top[1], top[0]), rim_point(radii, i, top[1], top[0]), rock_top)
		baked_shade(rock, rim_point(radii, i, 0.9, top[0]), rim_point(radii, i + 1, 0.9, top[0]), rim_point(radii, i + 1, top[1], top[0]), rock_top)
	var tip := Vector3(0, UNDERSIDE_TIP, 0)
	var last: Array = UNDERSIDE_RINGS[UNDERSIDE_RINGS.size() - 1]
	for i in range(UNDERSIDE_ANGLES):
		baked_shade(rock, rim_point(radii, i, last[1], last[0], 0.04), tip, rim_point(radii, i + 1, last[1], last[0], 0.04), rock_low)
	# Iron hoops clamp the seam under the cliffs and the keel lower down; brackets brace the cliff
	# edge from the keel and stick out just past it, so they show as struts under the near rim.
	var iron := Color(0.17, 0.18, 0.2)
	for i in range(UNDERSIDE_ANGLES):
		iron_beam(rock, rim_point(radii, i, 1.004, -4.6), rim_point(radii, i + 1, 1.004, -4.6), 0.6, iron)
		iron_beam(rock, rim_point(radii, i, 0.975, -10.0), rim_point(radii, i + 1, 0.975, -10.0), 0.45, iron)
	for i in range(0, UNDERSIDE_ANGLES, 6):
		iron_beam(rock, rim_point(radii, i, 0.94, -13.0), rim_point(radii, i, 1.012, -4.8), 0.42, iron)
		iron_beam(rock, rim_point(radii, i + 3, 0.975, -10.0), rim_point(radii, i + 3, 0.86, -17.0), 0.3, iron)
	var material := StandardMaterial3D.new()
	material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	material.vertex_color_use_as_albedo = true
	material.vertex_color_is_srgb = true
	material.cull_mode = BaseMaterial3D.CULL_DISABLED
	rock.set_material(material)
	var underside := MeshInstance3D.new()
	underside.name = "Underside"
	underside.mesh = rock.commit()
	underside.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	attach(underside)
	var mist_shader: Shader = load("res://maps/materials/EdgeMist.gdshader")
	for band in EDGE_MIST:
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		for i in range(UNDERSIDE_ANGLES):
			var u0 := float(i) / UNDERSIDE_ANGLES
			var u1 := float(i + 1) / UNDERSIDE_ANGLES
			var inner_a := rim_point(radii, i, band[2], band[1])
			var inner_b := rim_point(radii, i + 1, band[2], band[1])
			var outer_a := rim_point(radii, i, band[3], band[1])
			var outer_b := rim_point(radii, i + 1, band[3], band[1])
			for v in [[inner_a, Vector2(u0, 0)], [outer_b, Vector2(u1, 1)], [outer_a, Vector2(u0, 1)],
					[inner_a, Vector2(u0, 0)], [inner_b, Vector2(u1, 0)], [outer_b, Vector2(u1, 1)]]:
				st.set_uv(v[1])
				st.add_vertex(v[0])
		var mist_material := ShaderMaterial.new()
		mist_material.shader = mist_shader
		mist_material.set_shader_parameter("strength", band[4])
		mist_material.set_shader_parameter("seed", band[5])
		st.set_material(mist_material)
		var mist := MeshInstance3D.new()
		mist.name = band[0]
		mist.mesh = st.commit()
		mist.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		attach(mist)
