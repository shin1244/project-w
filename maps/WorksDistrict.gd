extends RefCounted
## 성벽 밖의 제철소 구역(docs/art-direction.md "제철소 구역"). 경기장은 옹벽 위에 돋운 땅이고, 그 아래로 석탄 야적장과
## 철로, 공장이 석탄 연무 속까지 이어진다. 보여 주기만 하는 배경이라 충돌이 없고 고를 수 없다.
##
## 배치는 경기장 테두리를 고르게 편 윤곽선(outline)을 따라 정한다. at(s, d)는 윤곽선을 따라 s만큼 가서 바깥으로 d만큼
## 떨어진 곳이다. 전장보다 뒤에 있어 보이도록 부품 꼭대기는 y = -5 아래에 둔다.

const GROUND := -15.5
const POINTS := 256
const SECTORS := 10
const TRACKS := [4.4, 7.4, 10.4]  # 옹벽에서 철로 중심까지
const ROAD := 14.4                # 철로와 공장 사이 짐수레 길
const PLANE := Vector2(460, 420)
const HAZE_FROM := 24.0           # 여기부터 연무에 잠기기 시작해
const HAZE_TO := 62.0             # 여기서는 거의 보이지 않는다.
const HAZE_NEAR := 0.16           # 경기장보다 흐려 보이게 가까운 건물도 이만큼은 잠긴다.
const PLUME := Vector3(0.6, 0.95, -0.12) # 연기가 흐르는 방향. 어디서나 같은 바람이고 위로 더 오른다.

# 공장 줄: [부품, 길이(윤곽선 방향), 깊이, 연기가 나는 곳들]
const WORKS := {
	"SawHall": [17.0, 11.0, []],
	"RollingShed": [8.5, 17.0, []],
	"BoilerHouse": [12.5, 10.0, [Vector3(-3.6, 9.2, 2.6), Vector3(-3.6, 9.8, -0.4)]],
	"BlastFurnace": [15.5, 19.0, [Vector3(0, 9.3, 0)]],
	"Gasholder": [13.5, 11.0, []],
	"CoalBunker": [14.0, 13.0, []],
	"Chimney": [6.0, 6.0, [Vector3(0, 10.4, 0)]],
	"WaterTower": [6.0, 6.0, []],
}
# 앞줄은 이 차례를 되풀이한다. 같은 건물이 한 화면에 둘 이상 들지 않게 길게 잡았다.
const FRONT_ROW := ["BoilerHouse", "SawHall", "Chimney", "BlastFurnace", "WaterTower", "Gasholder", "Chimney",
	"RollingShed", "CoalBunker", "SawHall", "WaterTower", "BoilerHouse", "Gasholder", "Chimney", "RollingShed"]
const BACK_ROW := ["Chimney", "RollingShed", "Gasholder", "Chimney", "SawHall", "BoilerHouse", "Chimney", "RollingShed", "SawHall"]

var builder
var kit
var rng := RandomNumberGenerator.new()
var outline := PackedVector2Array()
var normals := PackedVector2Array()
var runs := PackedFloat32Array() # 윤곽선 시작점부터 잰 길이
var taken := []  # 맡아 둔 건물 자리: [자리, 반지름]
var smoke := []  # [자리, 크기, 진하기]

func build(terrain_builder) -> void:
	builder = terrain_builder
	kit = builder.kit
	rng.seed = 1925
	trace_outline(builder.rim_radii())
	var root := Node3D.new()
	root.name = "WorksDistrict"
	builder.attach(root)
	build_yard(root)
	for d: float in TRACKS:
		build_track(root, d)
	place_wall_parts()
	place_row(FRONT_ROW, ROAD + 2.6, 1.5)
	place_row(BACK_ROW, ROAD + 24.0, 2.0)
	place_trackside()
	fill_gaps()
	kit.commit(builder, root, true)
	build_smoke(root)

# 테두리의 칸 계단과 짧은 굴곡을 바깥쪽으로 펴서, 철로가 완만하게 돌고 옹벽을 파고들지 않게 한다.
func trace_outline(rim: PackedFloat32Array) -> void:
	var wide := PackedFloat32Array()
	for i in POINTS:
		var most := 0.0
		for k in range(-5, 6):
			most = maxf(most, sample(rim, (float(i + k) / POINTS)))
		wide.append(most)
	var points := PackedVector2Array()
	for i in POINTS:
		var total := 0.0
		for k in range(-7, 8):
			total += wide[posmod(i + k, POINTS)]
		points.append(Vector2.from_angle(TAU * i / POINTS) * (total / 15.0 + 0.6))
	outline = points
	var run := 0.0
	for i in POINTS:
		var along := (outline[(i + 1) % POINTS] - outline[posmod(i - 1, POINTS)]).normalized()
		normals.append(Vector2(along.y, -along.x))
		runs.append(run)
		run += outline[i].distance_to(outline[(i + 1) % POINTS])
	runs.append(run)

func sample(values: PackedFloat32Array, turn: float) -> float:
	var x := fposmod(turn, 1.0) * values.size()
	var i := int(x)
	return lerpf(values[i % values.size()], values[(i + 1) % values.size()], x - i)

func length() -> float:
	return runs[POINTS]

# [자리, 바깥 방향]
func at(s: float, d: float) -> Array:
	s = fposmod(s, length())
	var i := clampi(runs.bsearch(s) - 1, 0, POINTS - 1)
	var t := (s - runs[i]) / maxf(0.001, runs[i + 1] - runs[i])
	var out := normals[i].lerp(normals[(i + 1) % POINTS], t).normalized()
	return [outline[i].lerp(outline[(i + 1) % POINTS], t) + out * d, out]

func distance(p: Vector2) -> float:
	var best := INF
	for i in POINTS:
		best = minf(best, p.distance_squared_to(outline[i]))
	return sqrt(best)

func haze(d: float) -> float:
	return lerpf(HAZE_NEAR, 0.88, clampf((d - HAZE_FROM) / (HAZE_TO - HAZE_FROM), 0.0, 1.0)) if d > 1.0 else 0.0

func place(piece: String, p: Vector2, yaw: float, d: float, size := 1.0, lift := 0.0) -> Transform3D:
	var where := Transform3D(Basis(Vector3.UP, yaw).scaled(Vector3.ONE * size), Vector3(p.x, GROUND + lift, p.y))
	var sector := int(fposmod(p.angle() / TAU, 1.0) * SECTORS) + 1
	kit.add(piece, where, haze(d), rng.randf_range(-1, 1), sector)
	return where

# 부품의 옆(x)을 윤곽선에 나란히 놓되 앞(+z)이 카메라 쪽을 보게 고른다.
func facing(out: Vector2) -> float:
	var along := Vector2(-out.y, out.x)
	if along.x < 0.0:
		along = -along
	return atan2(-along.y, along.x)

func place_row(kinds: Array, near: float, gap: float) -> void:
	var s := rng.randf_range(0.0, 6.0)
	var index := 0
	while s < length() - 6.0:
		var piece: String = kinds[index % kinds.size()]
		var spec: Array = WORKS[piece]
		index += 1
		# 바깥쪽으로 갈수록 둘레가 길어진다. 안쪽 모서리가 벌어지지 않게 윤곽선 길이로 잰다.
		var d := near + float(spec[1]) * 0.5 + rng.randf_range(0.0, 1.6)
		var spot := at(s + float(spec[0]) * 0.5, d)
		var p: Vector2 = spot[0]
		var reach := (float(spec[0]) + float(spec[1])) * 0.25 + 0.6
		s += float(spec[0]) * 0.9 + rng.randf_range(gap * 0.5, gap * 1.4)
		if not claim(p, reach, near + 1.0):
			continue
		var where := place(piece, p, facing(spot[1]) + rng.randf_range(-0.05, 0.05), d)
		for top: Vector3 in spec[2]:
			smoke.append([where * top, 1.0 if piece != "BlastFurnace" else 1.25, 1.0 - haze(d) * 0.8])

# 윤곽선에서 near보다 떨어지고 먼저 놓은 건물과 겹치지 않으면 자리를 맡는다.
func claim(p: Vector2, reach: float, near: float) -> bool:
	if distance(p) < near or taken.any(func(other): return p.distance_to(other[0]) < reach + other[1]):
		return false
	taken.append([p, reach])
	return true

# 길이 12인 배관 선반의 자리. 먼저 놓은 건물에 걸리면 놓지 않는다.
func claim_strip(p: Vector2, out: Vector2) -> bool:
	var along := Vector2(-out.y, out.x)
	var spots := [p - along * 4.5, p, p + along * 4.5]
	for spot: Vector2 in spots:
		if taken.any(func(other): return spot.distance_to(other[0]) < 1.0 + other[1]):
			return false
	for spot: Vector2 in spots:
		taken.append([spot, 2.4])
	return true

# 건물 사이 빈터를 작은 굴뚝과 물탱크, 석탄 산으로 메운다.
func fill_gaps() -> void:
	for i in 700:
		var d := rng.randf_range(ROAD + 4.5, HAZE_TO - 8.0)
		var spot := at(rng.randf_range(0.0, length()), d)
		var pick := rng.randf()
		if pick < 0.45:
			if claim(spot[0], 3.3, ROAD + 4.0):
				place("CoalHeap", spot[0], rng.randf() * TAU, d, rng.randf_range(2.0, 2.8))
		elif pick < 0.62:
			if claim(spot[0], 3.0, ROAD + 4.0):
				place("WaterTower", spot[0], rng.randf() * TAU, d, 0.9)
		elif pick < 0.82:
			if claim(spot[0], 3.4, ROAD + 4.0):
				var where := place("Chimney", spot[0], facing(spot[1]), d)
				smoke.append([where * Vector3(0, 10.4, 0), 1.0, 1.0 - haze(d) * 0.8])
		elif claim(spot[0], 2.4, ROAD + 4.0):
			place(["PipeStack", "ScrapGears", "Logs"][i % 3], spot[0], rng.randf() * TAU, d, 1.5)

# 옹벽 바깥면. 카메라에 보이는 남쪽 비탈에만 부벽과 화구, 활송로, 배관을 붙인다.
func place_wall_parts() -> void:
	var parts := ["WallPipes", "WallArch", "WallChute", "WallArch", "WallPipes", "WallArch"]
	var s := 2.0
	var index := 0
	while s < length() - 3.0:
		var spot := at(s, 0.0)
		s += 5.6
		index += 1
		var out: Vector2 = spot[1]
		if out.y < 0.12:
			continue
		var piece: String = "WallPier" if index % 2 == 0 else parts[(index / 2) % parts.size()]
		var face := wall_face(spot[0], out, 2.6 if piece == "WallArch" else 1.3)
		# 넓은 화구는 옹벽이 크게 꺾이는 곳에 묻히므로 좁은 배관으로 바꾼다.
		if piece == "WallArch" and face.y - face.x > 2.0:
			piece = "WallPipes"
			face = wall_face(spot[0], out, 1.3)
		if piece == "WallPier" or builder.wall_hash(spot[0], 5.0) < 0.8:
			place(piece, spot[0] + out * (face.y + 0.1), atan2(out.x, out.y), 0.0)

# 폭 2 * half 안에서 옹벽이 가장 들어간 곳과 나온 곳을 p부터 out 방향으로 잰 거리.
func wall_face(p: Vector2, out: Vector2, half: float) -> Vector2:
	var side := Vector2(-out.y, out.x)
	var near := INF
	var far := -INF
	for i in range(-4, 5):
		var from := p + side * (half * i / 4.0)
		var d := 2.0
		while d > -9.0 and not builder.inside(from + out * d):
			d -= 0.25
		near = minf(near, d)
		far = maxf(far, d)
	return Vector2(near, far)

# 철로 옆: 세워 둔 화차 줄, 문형 크레인, 석탄 더미와 자재, 배관 선반.
func place_trackside() -> void:
	var s := 6.0
	while s < length() - 40.0:
		var d: float = TRACKS[1 + rng.randi() % 2]
		var cars := rng.randi_range(3, 7)
		var engine := rng.randf() < 0.45
		for i in cars:
			var spot := at(s, d)
			var out: Vector2 = spot[1]
			place("Loco" if engine and i == 0 else "Wagon", spot[0], atan2(-out.y, out.x), d)
			s += 6.0 if engine and i == 0 else 4.9
		s += rng.randf_range(12.0, 30.0)
	var gantries := []
	s = 17.0
	while s < length() - 8.0:
		gantries.append(s)
		var spot := at(s, 7.9)
		var out: Vector2 = spot[1]
		place("Gantry", spot[0], atan2(-out.y, out.x), 8.0)
		s += rng.randf_range(46.0, 70.0)
	var clutter := ["CoalHeap", "PipeStack", "Crates", "CoalHeap", "Drums", "Logs", "ScrapGears"]
	var turn := 0
	s = 3.0
	while s < length() - 3.0:
		var spot := at(s, ROAD - 1.4 + rng.randf_range(-0.2, 0.3))
		# 크레인 다리가 선 자리는 비운다.
		if rng.randf() < 0.62 and not gantries.any(func(other): return absf(s - other) < 5.0):
			# 가장 바깥 철로에 걸치지 않게 긴 자재는 철로와 나란히 눕힌다.
			place(clutter[turn % clutter.size()], spot[0], facing(spot[1]) + rng.randf_range(-0.12, 0.12), 12.0, rng.randf_range(0.95, 1.2))
			turn += 1
		s += rng.randf_range(4.0, 9.0)
	s = 30.0
	while s < length() - 30.0:
		var count := rng.randi_range(2, 4)
		for i in count:
			var spot := at(s, ROAD + 22.0)
			if claim_strip(spot[0], spot[1]):
				place("PipeRack", spot[0], facing(spot[1]), ROAD + 22.0)
			s += 12.4
		s += rng.randf_range(24.0, 52.0)

# ── 땅과 철로 ──

# 야적장 바닥. 윤곽선까지의 거리를 셰이더에서 쓰도록 각도별 반지름과 기울기를 텍스처에 담는다.
func build_yard(root: Node3D) -> void:
	var radii := PackedFloat32Array()
	for i in POINTS:
		radii.append(outline[i].length())
		radii.append(normals[i].dot(outline[i].normalized()))
	var image := Image.create_from_data(POINTS, 1, false, Image.FORMAT_RGF, radii.to_byte_array())
	var material := ShaderMaterial.new()
	material.shader = load("res://maps/materials/WorksYard.gdshader")
	material.set_shader_parameter("outline", ImageTexture.create_from_image(image))
	material.set_shader_parameter("road", ROAD)
	material.set_shader_parameter("haze_range", Vector2(HAZE_FROM, HAZE_TO))
	var plane := PlaneMesh.new()
	plane.size = PLANE
	plane.material = material
	var yard := MeshInstance3D.new()
	yard.name = "Yard"
	yard.mesh = plane
	yard.position.y = GROUND
	yard.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	yard.set_meta("block_look", true)
	builder.attach(yard, root)

# 자갈 도상과 침목, 레일을 띠 하나에 그린다(UV.x 길이, UV.y 중심에서 잰 거리).
func build_track(root: Node3D, d: float) -> void:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var steps := roundi(length() / 2.0)
	var run := 0.0
	var before := at(0.0, d)
	for i in range(1, steps + 1):
		var after := at(length() * i / steps, d)
		var step: float = (after[0] as Vector2).distance_to(before[0])
		var corners := []
		for end in [[before, run], [after, run + step]]:
			for side: float in [-1.5, 1.5]:
				var p: Vector2 = end[0][0] + end[0][1] * side
				corners.append([Vector3(p.x, GROUND + 0.04, p.y), Vector2(end[1], side)])
		for k: int in [0, 1, 2, 1, 3, 2]:
			st.set_normal(Vector3.UP)
			st.set_uv(corners[k][1])
			st.add_vertex(corners[k][0])
		run += step
		before = after
	var material := ShaderMaterial.new()
	material.shader = load("res://maps/materials/WorksTrack.gdshader")
	st.set_material(material)
	var track := MeshInstance3D.new()
	track.name = "Track%d" % roundi(d)
	track.mesh = st.commit()
	track.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	builder.attach(track, root)

# ── 연기 ──

# 굴뚝마다 바람을 따라 오르는 띠 하나. 경기장에 닿기 전에 흩어지도록 짧게 둔다.
func build_smoke(root: Node3D) -> void:
	if smoke.is_empty():
		return
	var quad := QuadMesh.new()
	var material := ShaderMaterial.new()
	material.shader = load("res://maps/materials/WorksSmoke.gdshader")
	quad.material = material
	var multimesh := MultiMesh.new()
	multimesh.transform_format = MultiMesh.TRANSFORM_3D
	multimesh.use_custom_data = true
	multimesh.mesh = quad
	multimesh.instance_count = smoke.size()
	for i in smoke.size():
		var plume: Array = smoke[i]
		var size: float = plume[1]
		# x축은 연기가 흐르는 방향과 길이, y축의 길이는 끝 폭이다(셰이더가 카메라 쪽으로 돌린다).
		var axis := PLUME.normalized() * 15.0 * size
		multimesh.set_instance_transform(i, Transform3D(axis, Vector3.UP * 8.0 * size, Vector3.BACK, plume[0]))
		multimesh.set_instance_custom_data(i, Color(rng.randf() * 40.0, plume[2], 0, 0))
	var instance := MultiMeshInstance3D.new()
	instance.name = "Smoke"
	instance.multimesh = multimesh
	instance.custom_aabb = AABB(Vector3(-140, GROUND, -130), Vector3(280, 40, 260))
	instance.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	builder.attach(instance, root)
