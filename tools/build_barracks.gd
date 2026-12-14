extends "res://tools/build_town_hall.gd"
## The labour office (인력 사무소, server type 4), rebuilt 2026-12-14 as the company's walker hangar:
## every barracks unit is now a walker a worker climbs into (docs/art-direction.md). An arched ivory
## hangar with an open front bay, a yellow gantry crane over the apron that reads from the match
## camera, a half-assembled walker in the bay, and the company sign over the door. Posters still hang
## on the two front piers (Building.AddPropaganda). Modelled on a 3x2 grid, then scaled to the
## server's 4x3 footprint.

const BAY := 0.62      # Half width of the open bay.
const FRONT := -0.6   # Front face of the hangar.
const BACK := 0.96

func _initialize() -> void:
	material("concrete", Color("8a867e"))
	material("concrete_dark", Color("615e58"))
	material("plaster", Color("dccdab")) # Ivory render (sky-city look).
	material("plaster_trim", Color("b4a27c"))
	material("zinc", Color("9aa3a6"), 0.55, 0.6)
	material("soot", Color("1e2226"))
	material("interior", Color("23272b"))
	material("iron", Color("2f363d"), 0.5, 0.6)
	material("iron_light", Color("8f979c"), 0.55, 0.5)
	material("brass", Color("a88349"), 0.6, 0.5)
	material("safety", Color("d9a62e"), 0.1, 0.75)
	material("hazard", Color("26231f"), 0.0, 0.8)
	material("lamp", Color("ffc06a"), 0.0, 0.6, 1.4)
	material("paper", Color("d9cfb4"))
	material("banner", Color("376a94")) # Company colour (team tint).
	apron()
	hangar()
	bay()
	gantry()
	signage()
	save_barracks()
	quit()

func apron() -> void:
	box("concrete_dark", Vector3(0, 0.03, 0), Vector3(3.0, 0.06, 2.0))
	box("concrete", Vector3(0, 0.065, 0), Vector3(2.96, 0.012, 1.96))
	# Wide hazard bands on the threshold, broad enough not to shimmer at match zoom.
	for i in range(5):
		var x := -BAY + (i + 0.5) * BAY * 2 / 5.0
		box("safety" if i % 2 == 0 else "hazard", Vector3(x, 0.074, FRONT - 0.07), Vector3(BAY * 2 / 5.0, 0.006, 0.12))
	box("soot", Vector3(0, 0.073, FRONT - 0.07), Vector3(1.0, 0.003, 0.12)) # Worn where walkers stride out.

func hangar() -> void:
	# Quonset-style arched shell along Z, ivory render over corrugated zinc ribs.
	var radius := 1.0
	var axis := Basis(Vector3.RIGHT, PI * 0.5)
	var depth := BACK - FRONT
	var mid := (BACK + FRONT) * 0.5
	cylinder("plaster", Vector3(0, 1.05, mid), radius, radius, depth, axis, 18)
	for i in range(5): # Zinc ribs.
		var z := FRONT + 0.12 + i * (depth - 0.24) / 4.0
		cylinder("zinc", Vector3(0, 1.05, z), radius + 0.03, radius + 0.03, 0.06, axis, 18)
	# Skylight strip along the crown.
	box("iron_light", Vector3(0, 1.05 + radius + 0.02, mid + 0.1), Vector3(0.36, 0.04, depth - 0.5))
	# Squared piers either side of the bay; the arch springs from a straight wall.
	box("plaster", Vector3(0, 0.55, mid), Vector3(2.0, 1.0, depth))
	for side in [-1.0, 1.0]:
		var x: float = side * (BAY + (1.0 - BAY) * 0.5 + 0.04)
		box("plaster_trim", Vector3(x, 0.8, FRONT - 0.04), Vector3(1.0 - BAY + 0.12, 1.6, 0.1))
		box("concrete", Vector3(x, 0.12, FRONT - 0.05), Vector3(1.0 - BAY + 0.16, 0.12, 0.14))
		# Steam vent on the shoulder of the arch.
		cylinder("iron", Vector3(side * 0.62, 1.95, mid + 0.35), 0.07, 0.08, 0.32)
		cylinder("soot", Vector3(side * 0.62, 2.12, mid + 0.35), 0.075, 0.075, 0.03)
	# Soot streaks down from the vents.
	for side in [-1.0, 1.0]:
		box("soot", Vector3(side * 0.86, 1.4, mid + 0.35), Vector3(0.05, 0.5, 0.2), Basis(Vector3.BACK, side * 0.75))
	# Front gable that closes the arch above the bay.
	box("plaster_trim", Vector3(0, 1.75, FRONT - 0.02), Vector3(1.6, 0.5, 0.08))

func bay() -> void:
	# Dark open bay and a roll-up shutter left half raised.
	box("interior", Vector3(0, 0.78, FRONT + 0.02), Vector3(BAY * 2, 1.42, 0.06))
	box("zinc", Vector3(0, 1.36, FRONT - 0.03), Vector3(BAY * 2 + 0.04, 0.26, 0.04))
	box("banner", Vector3(0, 1.36, FRONT - 0.055), Vector3(BAY * 2 - 0.04, 0.08, 0.01))
	# A half-built walker on its maintenance stand, stepping out of the bay.
	var at := Vector3(0, 0.07, FRONT - 0.15)
	box("iron", at + Vector3(0, 0.03, 0), Vector3(0.7, 0.06, 0.34)) # Stand.
	for side in [-1.0, 1.0]:
		beam("iron", at + Vector3(side * 0.18, 0.06, -0.06), at + Vector3(side * 0.2, 0.42, 0.04), 0.09, 0.09)
		beam("iron_light", at + Vector3(side * 0.2, 0.42, 0.04), at + Vector3(side * 0.16, 0.7, -0.04), 0.1, 0.1)
		cylinder("brass", at + Vector3(side * 0.2, 0.42, 0.04), 0.06, 0.06, 0.12, Basis(Vector3.BACK, PI * 0.5), 10)
	cylinder("brass", at + Vector3(0, 0.86, 0), 0.2, 0.22, 0.3, Basis.IDENTITY, 14) # Open boiler hull.
	cylinder("soot", at + Vector3(0, 1.02, 0), 0.16, 0.16, 0.03, Basis.IDENTITY, 14)

func gantry() -> void:
	# Yellow gantry crane on four legs over the apron and the bay: the shape seen from above.
	var top := 2.32
	var xs := [-1.36, 1.36]
	var zs := [-0.88, 0.45]
	for x in xs:
		for z in zs:
			box("safety", Vector3(x, top * 0.5 + 0.03, z), Vector3(0.12, top - 0.06, 0.12))
			box("concrete_dark", Vector3(x, 0.09, z), Vector3(0.2, 0.06, 0.2))
		# Runway girder along Z on each side.
		box("safety", Vector3(x, top, (zs[0] + zs[1]) * 0.5), Vector3(0.14, 0.16, zs[1] - zs[0] + 0.14))
		# Knee braces.
		beam("iron", Vector3(x, top - 0.45, zs[0]), Vector3(x, top - 0.08, zs[0] + 0.35), 0.06, 0.06)
	# Bridge across X, parked over the apron, with broad hazard bands and a trolley.
	var bz := -0.66
	for i in range(7):
		var x0 := -1.42 + i * 2.84 / 7.0
		box("safety" if i % 2 == 0 else "hazard", Vector3(x0 + 1.42 / 7.0, top + 0.13, bz), Vector3(2.84 / 7.0, 0.14, 0.22))
	box("iron", Vector3(0.0, top - 0.0, bz), Vector3(0.3, 0.14, 0.3)) # Trolley.
	for dx in [-0.06, 0.06]:
		beam("iron", Vector3(dx, top - 0.06, bz), Vector3(dx, 1.32, bz), 0.03, 0.03) # Hoist cables.
	box("iron", Vector3(0, 1.28, bz), Vector3(0.16, 0.1, 0.12))
	cylinder("lamp", Vector3(1.36, top + 0.14, zs[0]), 0.06, 0.07, 0.1, Basis.IDENTITY, 10) # Work beacon.

func signage() -> void:
	# Company board over the bay, letters as ivory blocks on the team colour.
	var z := FRONT - 0.08
	box("iron", Vector3(0, 1.6, z), Vector3(1.4, 0.24, 0.04))
	box("banner", Vector3(0, 1.6, z - 0.025), Vector3(1.32, 0.18, 0.012))
	var widths := [0.07, 0.06, 0.08, 0.06, 0.07, 0.0, 0.08, 0.06, 0.07, 0.06]
	var x := -0.5
	for w in widths:
		if w > 0.0:
			box("paper", Vector3(x + w * 0.5, 1.6, z - 0.034), Vector3(w * 0.75, 0.1, 0.004))
		x += maxf(w, 0.05) + 0.03

func save_barracks() -> void:
	DirAccess.make_dir_recursive_absolute("res://buildings/meshes")
	var mesh := ArrayMesh.new()
	var triangles := 0
	for key: String in surfaces:
		var arrays: Array = surfaces[key].commit_to_arrays()
		if arrays[Mesh.ARRAY_VERTEX] == null or arrays[Mesh.ARRAY_VERTEX].is_empty(): continue
		triangles += arrays[Mesh.ARRAY_VERTEX].size() / 3
		surfaces[key].commit(mesh)
	var bounds := mesh.get_aabb()
	assert(bounds.position.x >= -1.501 and bounds.end.x <= 1.501, "Walker hangar exceeds 3-wide footprint")
	assert(bounds.position.z >= -1.001 and bounds.end.z <= 1.001, "Walker hangar exceeds 2-deep footprint")
	assert(bounds.position.y >= -.001, "Walker hangar extends below ground")
	assert(mesh.get_surface_count() <= 24 and triangles < 35000)
	assert(ResourceSaver.save(mesh, "res://buildings/meshes/Barracks.res", ResourceSaver.FLAG_COMPRESS) == OK)
	var barracks := Node3D.new()
	barracks.name = "Barracks"
	barracks.set_script(load("res://buildings/Building.cs"))
	barracks.set("BuildingType", 4)
	barracks.set("HealthBarHeight", bounds.end.y + 0.25)
	barracks.set_meta("footprint", Vector2i(3, 2))
	barracks.set_meta("front", "-Z")
	barracks.set_meta("role", "barracks")
	barracks.set_meta("tier", 1)
	var visual := MeshInstance3D.new()
	visual.name = "Visual"
	visual.mesh = load("res://buildings/meshes/Barracks.res")
	barracks.add_child(visual)
	visual.owner = barracks
	var selection := Area3D.new()
	selection.name = "SelectionArea"
	selection.collision_layer = 8
	selection.collision_mask = 0
	selection.monitoring = false
	selection.monitorable = false
	barracks.add_child(selection)
	selection.owner = barracks
	var collision := CollisionShape3D.new()
	collision.name = "CollisionShape3D"
	collision.position.y = bounds.end.y * .5
	var shape := BoxShape3D.new()
	shape.size = Vector3(3, bounds.end.y, 2)
	collision.shape = shape
	selection.add_child(collision)
	collision.owner = barracks
	var entrance_marker := Marker3D.new()
	entrance_marker.name = "Entrance"
	entrance_marker.position = Vector3(0, 0, -1)
	barracks.add_child(entrance_marker)
	entrance_marker.owner = barracks
	apply_server_footprint(barracks)
	var scene := PackedScene.new()
	assert(scene.pack(barracks) == OK)
	assert(ResourceSaver.save(scene, "res://buildings/Barracks.tscn") == OK)
	print("PASS: Barracks footprint ", barracks.get_meta("footprint"), "; source bounds ", bounds, "; triangles ", triangles, "; material surfaces ", mesh.get_surface_count())
	barracks.free()
