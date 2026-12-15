extends RefCounted
## A single decorative surface outside the playable cells. The original walls
## still own the entire collision mesh. All dimensions are in map units.
const IVORY := Color("c0b8a6")
const SHADE := Color("888985")
const GOLD := Color("bc8939")
const BRONZE := Color("72502e")
const IRON := Color("393e45")
const COPPER := Color("743d28")
const UP := Vector3.UP
const MAINS := [[-1.0, 0.31, COPPER], [-2.0, 0.2, BRONZE]]
var mesh := SurfaceTool.new()

func build(builder) -> void:
	mesh.begin(Mesh.PRIMITIVE_TRIANGLES)
	var step: float = builder.cell_size
	var rows: Array = builder.rows
	var edges := {}
	for z in rows.size():
		for x in rows[z].length():
			if rows[z][x] != "W":
				continue
			var p: Vector2 = builder.map_origin + Vector2(x + 0.5, z + 0.5) * step
			for dir: Vector2i in [Vector2i.UP, Vector2i.DOWN, Vector2i.LEFT, Vector2i.RIGHT]:
				var next := Vector2i(x, z) + dir
				if next.y >= 0 and next.y < rows.size() and next.x >= 0 and next.x < rows[next.y].length() and rows[next.y][next.x] != "#":
					continue
				var out := Vector3(dir.x, 0, dir.y)
				var along := UP.cross(out)
				var edge := Vector3(p.x, 0, p.y) + out * step * 0.5
				var start := edge - along * step * 0.5
				var index := roundi(start.dot(along) / step)
				var local: Vector2 = (Vector2(start.x, start.z) - builder.map_origin) / step
				edges[Vector3i(roundi(local.x), roundi(local.y), dir.x + 2 * dir.y)] = out
				support(start, out, index)
				# The north and south monuments face the avenue.
				# A half-turn repeats them on the opposite side of the island.
				if dir.y != 0 and index % 30 == 0 and absf(p.x) < 64.0 and absf(p.y) > 30.0:
					victory(edge - out * 0.92 + UP * 2.6, -along, -out)
	if edges.is_empty():
		return
	# Continuous rails and pipes share one section per straight run.
	for key: Vector3i in edges:
		var out: Vector3 = edges[key]
		var along := UP.cross(out)
		var delta := Vector3i(int(along.x), int(along.z), 0)
		if edges.has(key - delta):
			continue
		var count := 1
		while edges.has(key + delta * count):
			count += 1
		var start := Vector3(key.x, 0, key.y) * step + Vector3(builder.map_origin.x, 0, builder.map_origin.y)
		balcony(start, along, count * step)
	for site in builder.map_data.get("industrialSites", []):
		var base := Vector3(site.center[0], 2.6, site.center[1])
		if site.kind == "glasshouse":
			glasshouse(base)
		elif site.kind == "boiler":
			boiler(base)
	mesh.index()
	var material := StandardMaterial3D.new()
	material.vertex_color_use_as_albedo = true
	material.roughness = 0.62
	material.metallic = 0.24
	mesh.set_material(material)
	var node := MeshInstance3D.new()
	node.name = "SkyRampart"
	node.mesh = mesh.commit()
	builder.attach(node)

# Profiled stone, rail and pipe sections. The radial vectors are perpendicular
# to the axis. Flattening one radius gives the pinions their blade-like shape.
func segment(a: Vector3, b: Vector3, r: float, end: float, color: Color, sides := 8, flat := 1.0, close_base := false) -> void:
	var axis := (b - a).normalized()
	var u := axis.cross(Vector3.FORWARD if absf(axis.z) < 0.95 else UP).normalized()
	var v := axis.cross(u) * flat
	var prev := u
	mesh.set_color(color)
	for i in range(1, sides + 1):
		var t := TAU * i / sides
		var point := u * cos(t) + v * sin(t)
		var p := a + prev * r
		var q := a + point * r
		var h := b + prev * end
		var k := b + point * end
		mesh.set_normal((q - p).cross(h - p).normalized())
		for vertex in [p, h, q, q, h, k]:
			mesh.add_vertex(vertex)
		mesh.set_normal(axis)
		for vertex in [b, k, h]:
			mesh.add_vertex(vertex)
		if close_base:
			mesh.set_normal(-axis)
			for vertex in [a, p, q]:
				mesh.add_vertex(vertex)
		prev = point

func balcony(a: Vector3, along: Vector3, length: float) -> void:
	var b := a + along * length
	# Broad cornice, open brass guard rail and cast-iron stanchions.
	for spec in [[2.42, 0.13, BRONZE], [2.59, 0.1, IVORY], [3.05, 0.065, BRONZE], [3.49, 0.095, GOLD]]:
		var lift := UP * float(spec[0])
		segment(a + lift, b + lift, spec[1], spec[1], spec[2], 6)
	# Oxidised steam mains below the limestone, joined at the stepped corners.
	for spec in MAINS:
		var offset := UP * float(spec[0])
		var r: float = spec[1]
		segment(a + offset - along * r, b + offset + along * r, r, r, spec[2])

func support(a: Vector3, out: Vector3, index: int) -> void:
	var post := a + UP * 2.6
	segment(post, post + UP * 0.89, 0.085, 0.07, IRON, 5)
	if index % 3 == 0:
		var along := UP.cross(out)
		for spec in MAINS:
			var offset := UP * float(spec[0])
			var r: float = spec[1]
			segment(a + offset - along * 0.1, a + offset + along * 0.1, r + 0.075, r + 0.075, IRON)
	if index % 5 != 0:
		return
	segment(a - UP * 3.55, a + UP * 0.15, 0.23, 0.28, IRON, 6)
	segment(a - UP * 3.6, a + out * 0.65 - UP * 0.55, 0.14, 0.14, IRON, 6)
	segment(a + out * 0.65 - UP * 0.55, a - UP * 0.55, 0.15, 0.15, IRON, 6)
	# Engaged column and stepped capital continuing above the handrail.
	var base := a + UP * 0.1
	for spec in [[0, 0.32, 0.48, 0.4, SHADE], [0.32, 0.46, 0.4, 0.4, GOLD],
			[0.46, 2.02, 0.32, 0.26, IVORY], [2.02, 2.18, 0.32, 0.42, GOLD],
			[2.18, 2.5, 0.48, 0.48, IVORY], [2.5, 3.46, 0.29, 0.25, SHADE],
			[3.46, 3.6, 0.36, 0.36, IVORY], [3.6, 3.94, 0.25, 0.065, GOLD]]:
		segment(base + UP * float(spec[0]), base + UP * float(spec[1]), spec[2], spec[3], spec[4])

func victory(base: Vector3, right: Vector3, front: Vector3) -> void:
	# A winged foundry worker holding a golden wheel, carved in pale stone.
	segment(base, base + UP * 0.32, 1.04, 0.94, SHADE)
	segment(base + UP * 0.32, base + UP * 1.05, 0.8, 0.7, IRON)
	segment(base + UP * 1.05, base + UP * 1.2, 0.86, 0.86, GOLD)
	var feet := base + UP * 1.2
	var waist := feet + UP * 1.75
	var chest := waist + UP * 1.07
	segment(feet, waist, 0.68, 0.39, IVORY, 12)
	segment(waist, chest, 0.4, 0.62, IVORY, 10, 0.75)
	segment(waist, waist + UP * 0.19, 0.48, 0.46, GOLD)
	var head := chest + UP * 0.55 + front * 0.12
	segment(chest, head, 0.23, 0.24, SHADE)
	segment(head - UP * 0.31, head + UP * 0.13, 0.23, 0.38, IVORY)
	segment(head + UP * 0.13, head + UP * 0.44, 0.41, 0.18, GOLD)
	segment(head + UP * 0.1, head + UP * 0.17, 0.47, 0.47, BRONZE)
	# A sun disc tilted up toward the match camera.
	var sun := head - front * 0.64 + UP * 0.1
	var normal := (UP + front).normalized()
	segment(sun, sun + normal * 0.12, 0.83, 0.83, BRONZE, 16, 1.0, true)
	segment(sun + normal * 0.12, sun + normal * 0.17, 0.76, 0.69, GOLD, 16)
	segment(sun + normal * 0.17, sun + normal * 0.19, 0.62, 0.62, IRON, 16)
	var wheel := chest + front * 0.88 - UP * 0.35
	for signum in [-1, 1]:
		var side := right * float(signum)
		var elbow := chest + side * 0.85 - UP * 0.55 + front * 0.24
		segment(chest + side * 0.42, elbow, 0.29, 0.2, IVORY)
		segment(elbow, wheel + side * 0.49, 0.21, 0.16, SHADE)
		for i in range(5):
			var root := waist + UP * (0.2 + i * 0.16) - front * 0.25 + side * 0.27
			var tip := root + side * (1.6 + i * 0.22) + UP * (0.12 + i * 0.57) - front * 0.48
			segment(root, tip, 0.46, 0.09, IVORY if i < 4 else GOLD, 6, 0.62)
		for i in range(3):
			segment(feet + side * (0.12 + i * 0.18) + front * (0.63 - i * 0.1), waist + front * 0.39 + side * i * 0.11, 0.1, 0.05, SHADE, 5)
	var up := (UP - front * 0.55).normalized()
	for i in range(12):
		var t := TAU * i / 12
		var d := right * cos(t) + up * sin(t)
		var e := right * cos(t + TAU / 12) + up * sin(t + TAU / 12)
		segment(wheel + d * 0.57, wheel + e * 0.57, 0.105, 0.105, GOLD, 6)
		if i % 2 == 0:
			segment(wheel, wheel + d * 0.67, 0.065, 0.085, GOLD, 6)

# The iron ribs have lost their glazing. Two pipe mains run through the former beds.
func glasshouse(base: Vector3) -> void:
	for z in [-1.55, 1.55]:
		var foot := base + Vector3(0, 0.17, z)
		segment(foot - Vector3.RIGHT * 4.8, foot + Vector3.RIGHT * 4.8, 0.19, 0.19, COPPER)
	for i in range(7):
		var axis := base + Vector3((i - 3) * 1.55, 0, 0)
		var prev := axis + Vector3(0, 0, 1.75)
		for j in range(11):
			var t := PI * j / 10.0
			var point := axis + Vector3(0, 0.9 + sin(t) * 1.85, cos(t) * 1.75)
			segment(prev, point, 0.12, 0.12, BRONZE if i % 3 == 0 else IRON, 6)
			prev = point
		segment(prev, axis - Vector3.BACK * 1.75, 0.12, 0.12, IRON, 6)
	for j: int in [0, 3, 5, 7, 10]:
		var t := PI * j / 10.0
		var beam := base + Vector3(0, 0.9 + sin(t) * 1.85, cos(t) * 1.75)
		segment(beam - Vector3.RIGHT * 4.75, beam + Vector3.RIGHT * 4.75, 0.09, 0.09, IRON, 6)
	boiler(base - Vector3.RIGHT * 1.25)

func boiler(base: Vector3) -> void:
	var axis := base + UP * 1.0
	segment(axis - Vector3.RIGHT * 2.3, axis + Vector3.RIGHT * 2.3, 0.98, 0.98, IRON, 12, 1.0, true)
	for x: float in [-2.15, -1.1, 1.1, 2.15]:
		var band := axis + Vector3.RIGHT * x
		segment(band - Vector3.RIGHT * 0.1, band + Vector3.RIGHT * 0.1, 1.04, 1.04, BRONZE, 12)
	for side: int in [-1, 1]:
		var flue := axis + Vector3(1.6 * side, 0, 0)
		var top := flue + UP * (2.55 + 0.4 * side)
		segment(flue, top, 0.41, 0.32, COPPER)
		segment(top, top + UP * 0.2, 0.42, 0.47, IRON)
		segment(top, top + UP * 0.21, 0.3, 0.33, Color("1b2024"))
		var offset := Vector3(0, -0.45, side * 1.42)
		segment(axis + offset - Vector3.RIGHT * 2.7, axis + offset + Vector3.RIGHT * 2.7, 0.23, 0.23, COPPER)
