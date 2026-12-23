extends SceneTree

# Worker.tscn의 AnimationPlayer에서 직접 편집할 수 있는 클립을 생성합니다.
func _initialize() -> void:
	var library := AnimationLibrary.new()
	var idle := clip(2.4, true)
	track(idle, "Visual/Torso:position", [0.0, 1.2, 2.4], [Vector3(0, .36, 0), Vector3(0, .3696, 0), Vector3(0, .36, 0)])
	track(idle, "Visual/Torso:rotation", [0.0], [Vector3.ZERO])
	track(idle, "Visual/Torso/LeftArm:rotation", [0.0, 1.2, 2.4], [Vector3(0, 0, -.06), Vector3(.025, 0, -.075), Vector3(0, 0, -.06)])
	track(idle, "Visual/Torso/RightArm:rotation", [0.0], [Vector3(.05, 0, .04)])
	track(idle, "Visual/Torso/RightArm/Axe:rotation", [0.0], [Vector3(-.15, PI / 2, -.15)])
	library.add_animation("Idle", idle)

	# 가만히 서 있을 때(CrewAnimation이 멈춘 뒤에 튼다): 왼쪽을 보고, 오른쪽을 보고, 팔을 들어 이마의 땀을 닦는다.
	var rest := clip(9, true)
	var rest_times := [0.0, .5, 2.3, 2.9, 4.8, 5.3, 5.8, 6.3, 6.8, 7.3, 9.0]
	var left := Vector3(.02, .22, .07)
	var right := Vector3(.02, -.22, -.07)
	var wipe := Vector3(-.09, .08, .05)
	track(rest, "Visual/Torso:position", rest_times, [Vector3(0, .36, 0), Vector3(-.03, .352, 0), Vector3(-.03, .352, 0), Vector3(.03, .352, 0), Vector3(.03, .352, 0), Vector3(-.015, .36, 0), Vector3(-.015, .36, 0), Vector3(-.015, .36, 0), Vector3(-.015, .36, 0), Vector3(0, .36, 0), Vector3(0, .36, 0)])
	track(rest, "Visual/Torso:rotation", rest_times, [Vector3.ZERO, left, left, right, right, wipe, wipe, wipe, wipe, Vector3.ZERO, Vector3.ZERO])
	track(rest, "Visual/Torso/LeftArm:rotation", rest_times, [Vector3(0, 0, -.06), Vector3(.1, 0, -.12), Vector3(.1, 0, -.12), Vector3(-.12, 0, -.1), Vector3(-.12, 0, -.1), Vector3(2.5, 0, .5), Vector3(2.5, 0, .15), Vector3(2.5, 0, .5), Vector3(2.5, 0, .15), Vector3(0, 0, -.06), Vector3(0, 0, -.06)])
	track(rest, "Visual/Torso/RightArm:rotation", rest_times, [Vector3(.05, 0, .04), Vector3(-.06, 0, .1), Vector3(-.06, 0, .1), Vector3(.2, 0, .08), Vector3(.2, 0, .08), Vector3(.05, 0, .1), Vector3(.05, 0, .1), Vector3(.05, 0, .1), Vector3(.05, 0, .1), Vector3(.05, 0, .04), Vector3(.05, 0, .04)])
	track(rest, "Visual/Torso/RightArm/Axe:rotation", [0.0], [Vector3(-.15, PI / 2, -.15)])
	library.add_animation("Rest", rest)

	# 준비 → 내려치기 → 복귀. 다리와 유닛 루트 위치는 움직이지 않습니다.
	var swing := clip(.8, false)
	var times := [0.0, .3, .43, .53, .8]
	track(swing, "Visual/Torso:position", times, [Vector3(0, .36, 0), Vector3(0, .375, 0), Vector3(0, .351, 0), Vector3(0, .354, 0), Vector3(0, .36, 0)])
	track(swing, "Visual/Torso:rotation", times, [Vector3.ZERO, Vector3(.10, -.12, 0), Vector3(-.20, .10, 0), Vector3(-.17, .10, 0), Vector3.ZERO])
	track(swing, "Visual/Torso/RightArm:rotation", times, [Vector3(.05, 0, .04), Vector3(2.55, -.12, -.15), Vector3(1.1, 0, -.10), Vector3(1.05, 0, -.10), Vector3(.05, 0, .04)])
	track(swing, "Visual/Torso/LeftArm:rotation", times, [Vector3(0, 0, -.06), Vector3(.55, 0, -.28), Vector3(.9, 0, -.2), Vector3(.8, 0, -.2), Vector3(0, 0, -.06)])
	track(swing, "Visual/Torso/RightArm/Axe:rotation", times, [Vector3(-.15, PI / 2, -.15), Vector3(-.6, PI / 2, 0), Vector3(-2.3, PI / 2, 0), Vector3(-2.3, PI / 2, 0), Vector3(-.15, PI / 2, -.15)])
	library.add_animation("Swing", swing)

	var carry := clip(2.0, true)
	track(carry, "Visual/Torso:position", [0.0, 1.0, 2.0], [Vector3(0, .36, 0), Vector3(0, .3666, 0), Vector3(0, .36, 0)])
	track(carry, "Visual/Torso:rotation", [0.0], [Vector3(.055, 0, 0)])
	track(carry, "Visual/Torso/LeftArm:rotation", [0.0], [Vector3(1.08, 0, .14)])
	track(carry, "Visual/Torso/RightArm:rotation", [0.0], [Vector3(1.02, 0, -.14)])
	track(carry, "Visual/Torso/RightArm/Axe:rotation", [0.0], [Vector3(-.15, PI / 2, -.15)])
	library.add_animation("Carry", carry)

	# 도끼를 내려놓고 시추탑의 밸브/기름통을 손으로 다루는 낮은 작업 자세.
	var oil_work := clip(1.8, true)
	var work_times := [0.0, .45, .9, 1.35, 1.8]
	track(oil_work, "Visual/Torso:position", work_times, [Vector3(0, .36, 0), Vector3(0, .354, -.012), Vector3(0, .36, 0), Vector3(0, .354, -.012), Vector3(0, .36, 0)])
	track(oil_work, "Visual/Torso:rotation", work_times, [Vector3(-.07, 0, 0), Vector3(-.12, -.035, 0), Vector3(-.07, 0, 0), Vector3(-.12, .035, 0), Vector3(-.07, 0, 0)])
	track(oil_work, "Visual/Torso/LeftArm:rotation", work_times, [Vector3(.72, 0, .12), Vector3(.98, 0, .06), Vector3(.72, 0, .12), Vector3(.55, 0, .06), Vector3(.72, 0, .12)])
	track(oil_work, "Visual/Torso/RightArm:rotation", work_times, [Vector3(.72, 0, -.12), Vector3(.55, 0, -.06), Vector3(.72, 0, -.12), Vector3(.98, 0, -.06), Vector3(.72, 0, -.12)])
	track(oil_work, "Visual/Torso/RightArm/Axe:rotation", [0.0], [Vector3(-.15, PI / 2, -.15)])
	library.add_animation("OilWork", oil_work)
	DirAccess.make_dir_recursive_absolute("res://units/animations")
	var result := ResourceSaver.save(library, "res://units/animations/Worker.tres")
	print("Worker animation library: ", error_string(result))
	quit(0 if result == OK else 1)

func clip(duration: float, loop: bool) -> Animation:
	var animation := Animation.new()
	animation.length = duration
	animation.loop_mode = Animation.LOOP_LINEAR if loop else Animation.LOOP_NONE
	return animation

func track(animation: Animation, path: String, times: Array, values: Array) -> void:
	var index := animation.add_track(Animation.TYPE_VALUE)
	animation.track_set_path(index, NodePath(path))
	for i in times.size():
		animation.track_insert_key(index, times[i], values[i])
