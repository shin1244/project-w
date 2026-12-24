extends SceneTree

# 램머(윈치 레킹볼) 등판 덧붙이기. 사용자 지적(2026-12-19 "뒤쪽이 너무 평평"):
# 상체 등판이 무늬 없는 회색 판 하나라 뒤·위에서 밋밋했다. 등판에 물탱크·배기관·덧댄 판·보강대·
# 밸브·사다리·호스를 왼쪽으로 치우치게 붙여 비대칭 실루엣을 만든다. 오른쪽 뒤는 보일러와 굴뚝이 있어 비운다.
# 차체 뒤 갑판에도 평형추·감은 사슬·상자를 얹는다(Body 아래 Rear*).
# 상체 부품은 Chest 아래 "Rear*" 메시라 상체를 따라 움직이고, RammerAnimation.MergeParts가 Chest와 함께 합친다.
# 다시 돌려도 Rear* 부품을 지우고 새로 붙인다.
#   godot --headless -s res://tools/models/build_winch_rammer_rear.gd

const PATH := "res://units/models/WinchRammer.glb"
var _mats := {}
var _chest: Node3D
var _body: Node3D
var _parent: Node3D

func _init() -> void:
	var doc := GLTFDocument.new()
	var state := GLTFState.new()
	var err := doc.append_from_file(ProjectSettings.globalize_path(PATH), state)
	if err != OK:
		push_error("load failed %s" % err); quit(1); return
	var root := doc.generate_scene(state) as Node3D
	for mesh in root.find_children("*", "MeshInstance3D", true, false):
		for i in mesh.mesh.get_surface_count():
			var m: Material = mesh.mesh.surface_get_material(i)
			if m and not _mats.has(m.resource_name): _mats[m.resource_name] = m
	_chest = root.get_node("RammerRig/Body/Torso/Chest")
	_body = root.get_node("RammerRig/Body")
	for part in [_chest, _body]:
		for child in part.get_children():
			if String(child.name).begins_with("Rear"):
				part.remove_child(child); child.free()
	_build()
	var out := GLTFDocument.new()
	var out_state := GLTFState.new()
	err = out.append_from_scene(root, out_state)
	if err == OK: err = out.write_to_filesystem(out_state, ProjectSettings.globalize_path(PATH))
	print("rear kit written: ", err)
	root.free()
	quit(0 if err == OK else 1)

func _mat(name: String) -> Material:
	return _mats.get(name, _mats["Iron_aged"])

func _add(name: String, mesh: Mesh, mat: String, pos: Vector3, rot := Vector3.ZERO, scale := Vector3.ONE) -> MeshInstance3D:
	mesh.surface_set_material(0, _mat(mat))
	var node := MeshInstance3D.new()
	node.name = "Rear" + name
	node.mesh = mesh
	node.position = pos
	node.rotation_degrees = rot
	node.scale = scale
	_parent.add_child(node)
	return node

func _box(size: Vector3) -> BoxMesh:
	var b := BoxMesh.new(); b.size = size; return b

func _cyl(radius: float, height: float, sides := 16, top := -1.0) -> CylinderMesh:
	var c := CylinderMesh.new()
	c.top_radius = radius if top < 0 else top
	c.bottom_radius = radius
	c.height = height
	c.radial_segments = sides
	c.rings = 1
	return c

func _sphere(radius: float) -> SphereMesh:
	var m := SphereMesh.new(); m.radius = radius; m.height = radius * 2
	m.radial_segments = 20; m.rings = 10; return m

func _torus(inner: float, outer: float) -> TorusMesh:
	var t := TorusMesh.new(); t.inner_radius = inner; t.outer_radius = outer
	t.rings = 16; t.ring_segments = 8; return t

func _build() -> void:
	_parent = _chest
	# Chest 좌표: 등판 면 z=0.66, 폭 x -0.8~0.8, 높이 y 0.35~2.42. 앞 = -Z.
	# 1) 등 위에 걸친 가로 물탱크(왼쪽으로 치우침), 끈 두 줄과 마개
	_add("Tank", _cyl(0.28, 1.05, 18), "Rust_aged", Vector3(-0.3, 2.42, 0.48), Vector3(0, 0, 90))
	_add("TankCapL", _cyl(0.3, 0.08, 18), "Cast_aged", Vector3(-0.85, 2.42, 0.48), Vector3(0, 0, 90))
	_add("TankCapR", _cyl(0.24, 0.1, 18), "Iron_aged", Vector3(0.25, 2.42, 0.48), Vector3(0, 0, 90))
	_add("TankStrapA", _cyl(0.3, 0.07, 18), "Brass_aged", Vector3(-0.62, 2.42, 0.48), Vector3(0, 0, 90))
	_add("TankStrapB", _cyl(0.3, 0.07, 18), "Brass_aged", Vector3(0.02, 2.42, 0.48), Vector3(0, 0, 90))
	_add("TankFiller", _cyl(0.08, 0.16, 10), "Brass", Vector3(-0.1, 2.72, 0.5))
	_add("TankSaddle", _box(Vector3(1.0, 0.12, 0.36)), "Cast_aged", Vector3(-0.3, 2.18, 0.45))
	# 2) 왼쪽 뒤 배기관: 등판을 타고 올라가 탱크 위로 비스듬히 솟음
	_add("Exhaust", _cyl(0.1, 1.75, 12), "Iron_aged", Vector3(-0.66, 1.75, 0.8), Vector3(-6, 0, 4))
	_add("ExhaustCap", _cyl(0.13, 0.18, 12, 0.16), "Soot_aged", Vector3(-0.72, 2.68, 0.75), Vector3(-6, 0, 4))
	_add("ExhaustClampA", _cyl(0.125, 0.06, 12), "Brass_aged", Vector3(-0.65, 1.2, 0.79), Vector3(-6, 0, 4))
	_add("ExhaustClampB", _cyl(0.125, 0.06, 12), "Brass_aged", Vector3(-0.67, 1.85, 0.79), Vector3(-6, 0, 4))
	_add("ExhaustElbow", _cyl(0.1, 0.36, 12), "Iron_aged", Vector3(-0.56, 0.86, 0.74), Vector3(0, 0, 60))
	# 3) 덧댄 판: 기울고 크기가 제각각
	_add("PlateA", _cyl(0.42, 0.7, 20), "Iron_aged", Vector3(-0.2, 1.0, 0.66), Vector3(0, 0, 4), Vector3(1, 1, 0.35))
	_add("PlateB", _cyl(0.26, 0.5, 18), "Primer_aged", Vector3(0.42, 1.45, 0.66), Vector3(0, 0, -7), Vector3(1, 1, 0.4))
	_add("PlateC", _sphere(0.3), "Cast_aged", Vector3(0.1, 1.85, 0.64), Vector3.ZERO, Vector3(1.1, 0.75, 0.45))
	# 4) 세로 보강대 세 줄(간격 고르지 않음)
	_add("RibA", _box(Vector3(0.09, 1.75, 0.12)), "Cast_aged", Vector3(-0.42, 1.3, 0.72))
	_add("RibB", _box(Vector3(0.09, 1.45, 0.12)), "Cast_aged", Vector3(0.12, 1.15, 0.72))
	_add("RibC", _box(Vector3(0.09, 1.2, 0.12)), "Steel_aged", Vector3(0.7, 1.1, 0.72))
	_add("Crossbar", _box(Vector3(1.5, 0.08, 0.1)), "Steel_aged", Vector3(0.0, 0.55, 0.73))
	# 5) 밸브 바퀴와 압력계
	_add("Valve", _torus(0.1, 0.16), "Brass", Vector3(-0.14, 1.42, 0.8), Vector3(90, 0, 0))
	_add("ValveHub", _cyl(0.04, 0.16, 8), "Brass_aged", Vector3(-0.14, 1.42, 0.76), Vector3(90, 0, 0))
	_add("Gauge", _cyl(0.12, 0.08, 16), "Brass_aged", Vector3(0.38, 1.85, 0.76), Vector3(90, 0, 0))
	_add("GaugeFace", _cyl(0.09, 0.02, 16), "Glass", Vector3(0.38, 1.85, 0.8), Vector3(90, 0, 0))
	# 6) 오른쪽 호스 두 가닥이 등판에서 보일러 쪽으로 처짐
	_add("HoseA", _cyl(0.06, 0.7, 8), "Rubber", Vector3(0.48, 0.95, 0.86), Vector3(35, 0, -10))
	_add("HoseB", _cyl(0.05, 0.6, 8), "Rubber", Vector3(0.62, 1.0, 0.84), Vector3(28, 0, 14))
	# 7) 왼쪽 정비 사다리
	_add("LadderL", _box(Vector3(0.05, 1.25, 0.05)), "Steel_aged", Vector3(-0.92, 1.0, 0.74))
	_add("LadderR", _box(Vector3(0.05, 1.25, 0.05)), "Steel_aged", Vector3(-0.92, 1.0, 0.52))
	for i in 4:
		_add("Rung%d" % i, _box(Vector3(0.05, 0.05, 0.26)), "Steel_aged", Vector3(-0.92, 0.55 + i * 0.3, 0.63))
	# 8) 어깨 위 공구함과 기름때
	_add("Toolbox", _cyl(0.15, 0.42, 14), "Primer_aged", Vector3(0.45, 2.57, 0.15), Vector3(0, 12, 90))
	_add("ToolboxBand", _cyl(0.16, 0.05, 14), "Iron_aged", Vector3(0.45, 2.57, 0.15), Vector3(0, 12, 90))
	_add("Grime", _box(Vector3(0.5, 0.02, 0.4)), "Grime", Vector3(0.0, 2.43, -0.1))

	# 9) 차체 뒤: 왼쪽 뒤에 매단 콘크리트 평형추, 감아 둔 예비 사슬, 덧댄 상자
	_parent = _body
	_add("Counterweight", _cyl(0.5, 0.55, 22), "Cast_aged", Vector3(-0.4, 0.25, 1.2), Vector3(0, 0, -3), Vector3(1, 1, 0.55))
	_add("CounterweightBand", _cyl(0.51, 0.08, 22), "HazardBlack", Vector3(-0.4, 0.42, 1.2), Vector3(0, 0, -3), Vector3(1, 1, 0.56))
	_add("CounterweightHook", _torus(0.05, 0.09), "Steel_aged", Vector3(-0.2, 0.56, 1.3), Vector3(90, 0, 0))
	_add("ChainCoilA", _torus(0.1, 0.19), "Iron_aged", Vector3(-0.8, 0.8, 0.66))
	_add("ChainCoilB", _torus(0.08, 0.16), "Iron_aged", Vector3(-0.79, 0.86, 0.67), Vector3(0, 0, 8))
	_add("Crate", _cyl(0.16, 0.34, 14), "Primer_aged", Vector3(-0.42, 0.94, 1.0))
	_add("CrateBand", _cyl(0.17, 0.05, 14), "Brass_aged", Vector3(-0.42, 0.98, 1.0))
	_add("DeckPlate", _cyl(0.3, 0.03, 18), "Rust_aged", Vector3(-0.55, 0.78, 0.45), Vector3.ZERO, Vector3(1.2, 1, 0.9))
	# 10) 모서리 둥글리기(사용자 "너무 사각형"): 상자 몸통의 뒤 세로 모서리·위 옆 모서리·차체 뒤 모서리를 굵은 원통으로 덮는다.
	_add("HullCornerL", _cyl(0.26, 1.0, 16), "Cast_aged", Vector3(-0.98, 0.15, 1.0))
	_add("HullCornerR", _cyl(0.26, 1.0, 16), "Cast_aged", Vector3(0.98, 0.15, 1.0))
	_add("HullCornerFL", _cyl(0.24, 0.9, 16), "Cast_aged", Vector3(-0.98, 0.15, -1.0))
	_add("HullCornerFR", _cyl(0.24, 0.9, 16), "Cast_aged", Vector3(0.98, 0.15, -1.0))
	_add("HullRearRoll", _cyl(0.2, 1.5, 16), "Iron_aged", Vector3(0.2, 0.62, 1.15), Vector3(0, 0, 90))
	_parent = _chest
	_add("ChestCornerL", _cyl(0.22, 1.95, 16), "Cast_aged", Vector3(-0.78, 1.35, 0.58))
	_add("ChestCornerR", _cyl(0.22, 1.95, 16), "Cast_aged", Vector3(0.78, 1.35, 0.58))
	_add("ChestRollL", _cyl(0.2, 1.3, 16), "Iron_aged", Vector3(-0.72, 2.32, 0.0), Vector3(90, 0, 0))
	_add("ChestRollR", _cyl(0.2, 1.3, 16), "Iron_aged", Vector3(0.72, 2.32, 0.0), Vector3(90, 0, 0))
	_add("Hump", _sphere(0.55), "Iron_aged", Vector3(0.05, 2.36, -0.05), Vector3.ZERO, Vector3(1.1, 0.35, 1.0))
