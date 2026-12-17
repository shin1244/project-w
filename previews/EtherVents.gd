extends Node3D
## Art study only. Six fixed illustrations; no pickups, timers or collision.
const SITES := [Vector2(-11,-18), Vector2(14,-0.5), Vector2(0,-35)]
const IRON := Color("373735")
const BRASS := Color("c08b4f")
const COPPER := Color("8b5130")
const MINT := Color("55ffdb")
const DARK := Color("151e20")

func part(parent: Node3D, mesh: PrimitiveMesh, pos: Vector3, color: Color) -> MeshInstance3D:
	var mat := StandardMaterial3D.new()
	mat.albedo_color = color
	mat.metallic = 0.68
	mat.roughness = 0.58
	if color == MINT:
		mat.emission_enabled = true
		mat.emission = color
		mat.emission_energy_multiplier = 1.7
	mesh.material = mat
	var node := MeshInstance3D.new()
	node.mesh = mesh
	node.position = pos
	parent.add_child(node)
	return node

func disk(parent: Node3D, radius: float, y: float, depth: float, color: Color) -> void:
	var mesh := CylinderMesh.new()
	mesh.top_radius = radius
	mesh.bottom_radius = radius + 0.025
	mesh.height = depth
	mesh.radial_segments = 32
	part(parent, mesh, Vector3.UP*y, color)

func vent(point: Vector2, lit: bool) -> void:
	var base := Node3D.new()
	add_child(base)
	base.position = Vector3(point.x,0,point.y)
	disk(base,1.13,0.04,0.07,DARK)
	disk(base,1.06,0.095,0.07,BRASS)
	disk(base,0.97,0.15,0.08,IRON)
	disk(base,0.84,0.20,0.05,MINT if lit else COPPER)
	disk(base,0.70,0.25,0.08,DARK)
	disk(base,0.55,0.31,0.08,BRASS)
	disk(base,0.44,0.36,0.06,MINT if lit else DARK)
	for i in range(8):
		var a := TAU*i/8
		var radial := Vector3(sin(a),0,cos(a))
		var shoe := BoxMesh.new()
		shoe.size = Vector3(0.22,0.17,0.49)
		part(base,shoe,radial*0.86+Vector3.UP*0.25,COPPER if i%2 else IRON).rotation.y = a
		var bolt := CylinderMesh.new()
		bolt.radial_segments = 6
		bolt.top_radius = 0.074
		bolt.bottom_radius = 0.074
		bolt.height = 0.065
		part(base,bolt,radial*0.96+Vector3.UP*0.36,BRASS)
	for i in range(-2,3):
		var grate := BoxMesh.new()
		grate.size = Vector3(0.085,0.055,0.89-0.07*i*i)
		part(base,grate,Vector3(i*0.16,0.41,0),IRON)
	if lit:
		var vapour := MeshInstance3D.new()
		var quad := QuadMesh.new()
		quad.size = Vector2(4.2,4.3)
		var mist := ShaderMaterial.new()
		mist.shader = preload("res://previews/EtherMist.gdshader")
		quad.material = mist
		vapour.mesh = quad
		vapour.position = Vector3(0,1.65,-1.72)
		vapour.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		base.add_child(vapour)

func _ready() -> void:
	await get_tree().process_frame
	await get_tree().process_frame
	var floor_mesh := get_parent().find_child("TerrainSurface",true,false) as MeshInstance3D
	var ground := floor_mesh.get_active_material(0).duplicate() as ShaderMaterial
	ground.set_shader_parameter("junctions",PackedVector2Array(SITES))
	floor_mesh.material_override = ground
	for i in range(SITES.size()):
		vent(SITES[i],i!=2)
		vent(-SITES[i],i==2)
	var camera := get_node("../Camera3D") as Camera3D
	get_node("../SelectionUI").hide()
	camera.size = 80.0
	if "--ether-capture" not in OS.get_cmdline_user_args():
		return
	var origin := camera.position
	for view in [["field",80.0,Vector2.ZERO],["idle",11.0,-SITES[0]],["live",11.0,SITES[0]]]:
		camera.size = view[1]
		camera.position = origin + Vector3(view[2].x,0,view[2].y)
		for frame in range(3):
			await get_tree().process_frame
		await RenderingServer.frame_post_draw
		get_viewport().get_texture().get_image().save_png("res://.godot/ether-"+view[0]+".png")
	get_tree().quit()
