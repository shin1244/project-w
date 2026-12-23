extends Node3D

# F6 compares two poses of one GLB. No unit registration or gameplay simulation.
func _ready() -> void:
	var turret := $Site/Chassis/Turntable as Node3D
	var wrist := turret.get_node("Lift/Extension/InnerRam/Elbow/Wrist") as Node3D
	turret.rotation_degrees.y = -12
	turret.get_node("Lift").rotation_degrees.x = 19
	wrist.rotation_degrees.x = -19
	wrist.get_node("Roll").rotation_degrees.z = -90
	var camera := $Camera as Camera3D
	camera.position = Vector3(0, 10, 14)
	camera.look_at(Vector3(0, 1.52, 0))
	get_viewport().msaa_3d = Viewport.MSAA_2X
	var args := OS.get_cmdline_user_args()
	if args.has("--top"):
		camera.position = Vector3(0, 17, 9)
		camera.look_at(Vector3(0, 1.5, 0))
	if args.has("--capture"):
		await RenderingServer.frame_post_draw
		get_viewport().get_texture().get_image().save_png("res://.godot/timber.png")
		get_tree().quit()
