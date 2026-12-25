extends RefCounted
## 제철소 부품 묶음(maps/models/WorksKit.glb)을 종류별 MultiMesh로 놓는다. 부품마다 메시와 재질이 하나씩이라
## 그리기 한 번으로 끝난다. 부품의 앞은 +z(화면 아래쪽), 옆은 x이고 원점은 땅에 닿는 가운데다.

var _meshes := {}
var _spots := {} # [부품 이름, 묶음 번호] -> Array[[Transform3D, Color]]

func mesh(piece: String) -> Mesh:
	if _meshes.is_empty():
		var root: Node = load("res://maps/models/WorksKit.glb").instantiate()
		for node: MeshInstance3D in root.find_children("*", "MeshInstance3D", true, false):
			_meshes[String(node.name)] = node.mesh
		root.free()
	return _meshes[piece]

## haze는 바깥 연무에 잠기는 정도(0~1), tone은 부품마다 살짝 다른 밝기(-1~1)다.
## group이 다르면 따로 묶여, 화면 밖에 있는 묶음은 그리지 않는다.
func add(piece: String, at: Transform3D, haze := 0.0, tone := 0.0, group := 0) -> void:
	_spots.get_or_add([piece, group], []).append([at, Color(haze, tone, 0, 0)])

## 지금까지 놓은 부품을 parent 아래에 만들고 비운다. smooth이면 블록 그래픽에서도 매끈하게 남긴다.
func commit(builder, parent: Node3D, smooth := false) -> void:
	for key: Array in _spots:
		var spots: Array = _spots[key]
		var multimesh := MultiMesh.new()
		multimesh.transform_format = MultiMesh.TRANSFORM_3D
		multimesh.use_custom_data = true
		multimesh.mesh = mesh(key[0])
		multimesh.instance_count = spots.size()
		for i in spots.size():
			multimesh.set_instance_transform(i, spots[i][0])
			multimesh.set_instance_custom_data(i, spots[i][1])
		var instance := MultiMeshInstance3D.new()
		instance.name = key[0] if key[1] == 0 else "%s%d" % key
		instance.multimesh = multimesh
		if smooth:
			instance.set_meta("block_look", true) # BlockLook이 이 표시를 건너뛴다.
		builder.attach(instance, parent)
	_spots.clear()
