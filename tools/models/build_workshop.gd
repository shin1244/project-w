extends SceneTree
## Bake Blender's GLB into the shared building meshes, retaining the scene's selection and work nodes.
## godot --headless --path . --script res://tools/models/build_workshop.gd -- /tmp/works/Workshop.glb

func _initialize() -> void:
	var document := GLTFDocument.new()
	var state := GLTFState.new()
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or document.append_from_file(args[0], state) != OK:
		push_error("Expected Workshop.glb from tools/models/build_workshop.py")
		quit(1)
		return
	var scene := document.generate_scene(state)
	var ok := bake(scene)
	scene.free()
	quit(0 if ok else 1)

func bake(scene: Node) -> bool:
	var meshes := {}
	var film := patina()
	for key in ["Workshop", "WorkshopFlywheel", "WorkshopPress"]:
		var part := scene.get_node(NodePath(key)) as MeshInstance3D
		var mesh := part.mesh as ArrayMesh
		var radius := 0.0
		for surface in mesh.get_surface_count():
			var mat := mesh.surface_get_material(surface) as StandardMaterial3D
			mat.vertex_color_use_as_albedo = true
			mat.vertex_color_is_srgb = true
			mat.metallic = .41
			mat.roughness = .59
			mat.albedo_texture = film
			match mat.resource_name:
				"team_enamel":
					mat.albedo_color = Color("3466aa")
					mat.metallic = .3
					mat.roughness = .53
				"fire":
					mat.albedo_texture = null
					mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
					mat.emission_enabled = true
					mat.emission = Color("ff6720")
					mat.emission_energy_multiplier = .36
				"Mill": pass
				_:
					push_error("Unexpected material: " + mat.resource_name)
					return false
			for vertex: Vector3 in mesh.surface_get_arrays(surface)[Mesh.ARRAY_VERTEX]:
				var p := part.transform * vertex
				if key == "WorkshopFlywheel":
					# Max horizontal extent over one revolution around local Y.
					p.x = part.position.x + Vector2(vertex.x, vertex.z).length()
				radius = maxf(radius, Vector2(p.x,p.z).length())
		print(key, " turning radius ",radius)
		if radius > 2.5:
			push_error("Outside 5x5 footprint: " + key)
			return false
		meshes[key] = mesh
	for key in meshes:
		if ResourceSaver.save(meshes[key], "res://buildings/meshes/"+key+".res", ResourceSaver.FLAG_COMPRESS) != OK:
			return false
	return true

# A tileable grease and oxide mask embedded in the baked materials.
func patina() -> ImageTexture:
	var noise := FastNoiseLite.new()
	noise.seed = 45
	noise.frequency = .042
	noise.fractal_octaves = 5
	var image := noise.get_seamless_image(128,128)
	image.convert(Image.FORMAT_RGB8)
	for y in 128:
		for x in 128:
			var n := image.get_pixel(x,y).r
			var soot := smoothstep(.14,.54,n)
			var tint := Color("cabeaf").lerp(Color.WHITE,soot)
			image.set_pixel(x,y,tint.lerp(Color("ae5929"),smoothstep(.79,.94,n)))
	image.generate_mipmaps()
	return ImageTexture.create_from_image(image)
