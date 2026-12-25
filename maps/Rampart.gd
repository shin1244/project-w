extends RefCounted
## 성벽 바깥 변의 장식: 철제 난간과 받침 기둥, 배관, 그리고 성벽 위에 앉은 증기 기계(maps/WorksKit.gd).
## 모두 이동 칸 밖에 있고 충돌은 성벽(TerrainBuilder.build_walls)만 갖는다. 길이 단위는 지도 칸이다.
# 색의 a는 재료 구분이다(Works.gdshaderinc: 0.6 주철, 0.4 황동·구리, 0.8 칠한 철판).
const IRON := Color(0.247, 0.259, 0.275, 0.6)
const DARK := Color(0.153, 0.157, 0.169, 0.6)
const PLATE := Color(0.29, 0.302, 0.314, 0.8)
const RUST := Color(0.38, 0.262, 0.2, 0.8)
const BRASS := Color(0.69, 0.541, 0.227, 0.4)
const COPPER := Color(0.53, 0.345, 0.235, 0.4)
const UP := Vector3.UP
const TOP := 2.6 # 성벽 갓 윗면
const MAINS := [[-1.5, 0.34, COPPER], [-2.5, 0.22, RUST]]
# 성벽 위 기계: [부품, 성벽을 따라 차지하는 칸(한쪽)]. 차례로 놓되 자리가 좁으면 다음 것을 놓는다.
const MACHINES := [["RampartDrum", 2], ["RampartStack", 1], ["RampartFan", 1]]
const MACHINE_SHARE := 0.22
const MACHINE_SPACING := 9.0
var mesh := SurfaceTool.new()
var builder
var edges := {}   # 바깥 변의 시작 꼭짓점과 방향 -> 바깥 방향
var taken: Array[Vector2] = []

func build(terrain_builder) -> void:
	builder = terrain_builder
	mesh.begin(Mesh.PRIMITIVE_TRIANGLES)
	var step: float = builder.cell_size
	var rows: Array = builder.rows
	var candidates := []
	for z in rows.size():
		for x in rows[z].length():
			if rows[z][x] != "W":
				continue
			var p: Vector2 = builder.map_origin + Vector2(x + 0.5, z + 0.5) * step
			for dir: Vector2i in [Vector2i.UP, Vector2i.DOWN, Vector2i.LEFT, Vector2i.RIGHT]:
				if not outside(Vector2i(x, z) + dir):
					continue
				var out := Vector3(dir.x, 0, dir.y)
				var along := UP.cross(out)
				var edge := Vector3(p.x, 0, p.y) + out * step * 0.5
				var start := edge - along * step * 0.5
				var index := roundi(start.dot(along) / step)
				var local: Vector2 = (Vector2(start.x, start.z) - builder.map_origin) / step
				edges[Vector3i(roundi(local.x), roundi(local.y), dir.x + 2 * dir.y)] = out
				support(start, out, index)
				# 북쪽과 남쪽 기중기는 바깥 철로 위로 팔을 뻗는다. 반대편에도 180도 돌려 놓인다.
				if dir.y != 0 and index % 30 == 0 and absf(p.x) < 64.0 and absf(p.y) > 30.0:
					machine("RampartCrane", edge - out * 1.0, -out)
				candidates.append([Vector2i(x, z), dir, edge])
	if edges.is_empty():
		return
	place_machines(candidates)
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
	# 막힌 W 칸 받침대 위의 큰 기계. 종류 이름은 지도 JSON의 industrialSites를 따른다. 지붕을 걷은 앞쪽이
	# 카메라에서 보이도록 남쪽 것도 돌리지 않는다.
	for site in builder.map_data.get("industrialSites", []):
		var piece: String = {"glasshouse": "EngineHall", "boiler": "YardBoiler"}.get(site.kind, "")
		if piece != "":
			builder.kit.add(piece, Transform3D(Basis(), Vector3(site.center[0], TOP, site.center[1])))
	mesh.index()
	mesh.set_material(load("res://maps/materials/Works.tres"))
	var node := MeshInstance3D.new()
	node.name = "Rampart"
	node.mesh = mesh.commit()
	builder.attach(node)
	var machines := Node3D.new()
	machines.name = "RampartMachines"
	builder.attach(machines)
	builder.kit.commit(builder, machines)

func outside(cell: Vector2i) -> bool:
	var rows: Array = builder.rows
	return cell.y < 0 or cell.y >= rows.size() or cell.x < 0 or cell.x >= rows[cell.y].length() or rows[cell.y][cell.x] == "#"

# 곧은 성벽 두 칸 폭에 온전히 올라앉는 자리에만, 북쪽 절반을 고른 뒤 180도 돌려 되풀이한다.
func place_machines(candidates: Array) -> void:
	var placed := 0
	for spot: Array in candidates:
		var edge: Vector3 = spot[2]
		if edge.z > 0.0 or edge.z == 0.0 and edge.x > 0.0:
			continue
		var center := Vector2(edge.x, edge.z)
		if builder.wall_hash(center, 3.0) > MACHINE_SHARE or taken.any(func(other): return other.distance_to(center) < MACHINE_SPACING):
			continue
		var out: Vector2i = spot[1]
		for i in MACHINES.size():
			var kind: Array = MACHINES[(placed + i) % MACHINES.size()]
			if not fits(spot[0], out, kind[1]):
				continue
			for turn: float in [1.0, -1.0]:
				var direction := Vector3(out.x, 0, out.y) * turn
				machine(kind[0], edge * turn - direction, direction)
			placed += 1
			break

func fits(cell: Vector2i, out: Vector2i, half: int) -> bool:
	var along := Vector2i(-out.y, out.x)
	for i in range(-half, half + 1):
		var next := cell + along * i
		if not (outside(next + out) and builder.is_wall_cell(next.x, next.y) and builder.is_wall_cell(next.x - out.x, next.y - out.y)):
			return false
	return true

# 앞(부품의 +z)이 front를 보게 성벽 위에 세운다.
func machine(piece: String, base: Vector3, front: Vector3) -> void:
	taken.append(Vector2(base.x, base.z))
	builder.kit.add(piece, Transform3D(Basis(UP, atan2(front.x, front.z)), base + UP * TOP))

# Profiled iron, rail and pipe sections. The radial vectors are perpendicular to the axis.
func segment(a: Vector3, b: Vector3, r: float, end: float, color: Color, sides := 8) -> void:
	var axis := (b - a).normalized()
	var u := axis.cross(Vector3.FORWARD if absf(axis.z) < 0.95 else UP).normalized()
	var v := axis.cross(u)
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
		prev = point

func balcony(a: Vector3, along: Vector3, length: float) -> void:
	var b := a + along * length
	# 갓 끝의 굵은 앵글과 두 줄 난간.
	for spec in [[2.44, 0.15, DARK], [3.02, 0.06, IRON], [3.46, 0.09, PLATE]]:
		var lift := UP * float(spec[0])
		segment(a + lift, b + lift, spec[1], spec[1], spec[2], 6)
	# 성벽 밑을 도는 증기 본관과 응축수관. 계단진 모서리에서 이어진다.
	for spec in MAINS:
		var offset := UP * float(spec[0])
		var r: float = spec[1]
		segment(a + offset - along * r, b + offset + along * r, r, r, spec[2])

func support(a: Vector3, out: Vector3, index: int) -> void:
	var post := a + UP * TOP
	segment(post, post + UP * 0.86, 0.075, 0.065, IRON, 5)
	if index % 3 == 0:
		var along := UP.cross(out)
		for spec in MAINS:
			var offset := UP * float(spec[0])
			var r: float = spec[1]
			segment(a + offset - along * 0.12, a + offset + along * 0.12, r + 0.08, r + 0.08, IRON)
	if index % 5 != 0:
		return
	# 옹벽에서 난간 위까지 올라오는 리벳 기둥과 까치발.
	segment(a - UP * 3.4, a + UP * 2.5, 0.27, 0.27, IRON, 6)
	segment(a - UP * 3.4, a + out * 0.7 - UP * 0.4, 0.15, 0.15, DARK, 6)
	segment(a + out * 0.7 - UP * 0.4, a - UP * 0.4, 0.16, 0.16, DARK, 6)
	for spec in [[2.45, 2.7, 0.42, 0.42, DARK], [2.7, 3.5, 0.24, 0.22, IRON], [3.5, 3.66, 0.33, 0.33, BRASS], [3.66, 3.78, 0.3, 0.1, DARK]]:
		segment(a + UP * float(spec[0]), a + UP * float(spec[1]), spec[2], spec[3], spec[4])
