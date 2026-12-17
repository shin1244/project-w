extends Node3D

const LOADER := preload("res://previews/SteamLoader.glb")

func _ready() -> void:
	for side in [-1, 1]:
		var model := LOADER.instantiate() as Node3D
		add_child(model)
		model.scale = Vector3.ONE * 0.46
		model.position = Vector3(side * 4.7, 0.02, -36.45)
		model.rotation.y = 2.54 if side == -1 else 0.60
		var paint := Color("295ebb") if side == -1 else Color("c52e27")
		for mesh in model.find_children("*", "MeshInstance3D"):
			for index in mesh.mesh.get_surface_count():
				var material := mesh.mesh.surface_get_material(index).duplicate() as StandardMaterial3D
				if material.resource_name == "team_enamel":
					material.albedo_color = paint
				material.metallic = minf(0.74, material.metallic)
				mesh.set_surface_override_material(index, material)
		_add_shadow(model)

func _add_shadow(model: Node3D) -> void:
	var shadow := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(9.6, 5.9)
	var material := ShaderMaterial.new()
	material.shader = preload("res://visuals/ContactShadow.gdshader")
	material.set_shader_parameter("round_base", true)
	material.set_shader_parameter("strength", 0.74)
	material.set_shader_parameter("shadow_color", Color("182333"))
	plane.material = material
	shadow.mesh = plane
	shadow.position = Vector3(-0.35, 0.02, 0)
	shadow.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	model.add_child(shadow)
