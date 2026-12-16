extends Camera3D
## Orthographic map inspection. Does not consume right-click unit orders.

@export var pan_speed := 55.0
## Player setting (Settings.EdgeScrollSpeed, set by Main): multiplies pan_speed for edge scrolling.
var edge_speed_scale := 1.0
@export var minimum_size := 15.0
@export var maximum_size := 125.0
@export var edge_pan_enabled := false
@export var edge_margin := 18.0
var home_position: Vector3
var home_size: float
var dragging := false
var window_focused := false
var mouse_inside := false
var mouse_position := Vector2.ZERO
var ground_bounds := Rect2(-80, -44, 160, 88)
## Role cap on zooming out (Main.SetPlayerRole). 0 allows the whole map: spectators, previews.
var zoom_limit := 0.0
## Wheel zoom eases toward this instead of jumping 12% in one frame.
var target_size := 0.0
var _last_size := 0.0

func _ready() -> void:
	var viewport_size := get_viewport().get_visible_rect().size
	size = maxf(size, 184.0 * viewport_size.y / maxf(viewport_size.x, 1.0))
	home_position = position
	home_size = size
	target_size = size
	_last_size = size
	window_focused = get_window().has_focus()
	get_window().focus_entered.connect(func(): window_focused = true)
	get_window().focus_exited.connect(_focus_lost)
	get_window().mouse_entered.connect(func(): mouse_inside = true)
	get_window().mouse_exited.connect(func(): mouse_inside = false)
	call_deferred("configure_map_bounds")

func configure_map_bounds() -> void:
	var terrain := get_node_or_null("../Ground/SymmetricArena")
	if terrain == null or not terrain.has_meta("origin"):
		return
	var dimensions: Vector2 = terrain.get_meta("dimensions")
	ground_bounds = Rect2(terrain.get_meta("origin"), dimensions).grow(-4.0)
	# Include the north/south bastions when returning to the full-map view.
	var viewport_size := get_viewport().get_visible_rect().size
	var fit_width := (dimensions.x + 12.0) * viewport_size.y / maxf(viewport_size.x, 1.0)
	var fit_depth := dimensions.y * absf(sin(rotation.x)) + 12.0
	var using_home_size := is_equal_approx(size, home_size)
	home_size = maxf(home_size, maxf(fit_width, fit_depth))
	maximum_size = maxf(maximum_size, home_size)
	if using_home_size:
		size = home_size

func limit_zoom(limit: float) -> void:
	zoom_limit = limit
	size = minf(size, largest_size())
	target_size = size
	_last_size = size

func largest_size() -> float:
	return minf(maximum_size, zoom_limit) if zoom_limit > 0.0 else maximum_size

func _input(event: InputEvent) -> void:
	if event is InputEventMouseMotion:
		mouse_position = event.position
		mouse_inside = get_viewport().get_visible_rect().has_point(mouse_position)
	# UI가 놓기 입력을 소비해도 전장에서 시작한 카메라 드래그는 끝낸다.
	if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_MIDDLE and not event.pressed:
		_cancel_drag()

func _cancel_drag() -> void:
	dragging = false

func _focus_lost() -> void:
	window_focused = false
	_cancel_drag()

func _edge_direction() -> Vector3:
	# 미니맵·선택 드래그 및 가운데 버튼 이동과 가장자리 이동이 겹치지 않게 한다.
	if not edge_pan_enabled or not window_focused or not mouse_inside or dragging or Input.is_mouse_button_pressed(MOUSE_BUTTON_LEFT):
		return Vector3.ZERO
	var rect := get_viewport().get_visible_rect()
	var mouse := mouse_position
	if not rect.has_point(mouse):
		return Vector3.ZERO
	return Vector3(
		float(mouse.x >= rect.end.x - edge_margin) - float(mouse.x < rect.position.x + edge_margin),
		0,
		float(mouse.y >= rect.end.y - edge_margin) - float(mouse.y < rect.position.y + edge_margin))

func _process(delta: float) -> void:
	# Code that sets size directly (starting view, previews) wins over the wheel target.
	if not is_equal_approx(size, _last_size):
		target_size = size
	if not is_equal_approx(size, target_size):
		size = lerpf(size, target_size, 1.0 - exp(-14.0 * delta))
		if absf(size - target_size) < 0.01:
			size = target_size
	_last_size = size
	# The keyboard does not pan the camera: letters belong to commands and skills.
	# Edge scrolling, middle drag, wheel zoom, the minimap, Home and Space move it.
	var direction := _edge_direction()
	if direction.length_squared() > 0:
		position += direction.normalized() * pan_speed * edge_speed_scale * (size / home_size) * delta
		clamp_position()

func _unhandled_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		if event.button_index == MOUSE_BUTTON_MIDDLE:
			dragging = event.pressed
		if event.pressed and event.button_index == MOUSE_BUTTON_WHEEL_UP:
			target_size = maxf(minimum_size, target_size / 1.12)
		elif event.pressed and event.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			target_size = minf(largest_size(), target_size * 1.12)
	elif event is InputEventMouseMotion and dragging:
		var units_per_pixel := size / get_viewport().get_visible_rect().size.y
		position.x -= event.relative.x * units_per_pixel
		position.z -= event.relative.y * units_per_pixel / maxf(0.1, -sin(rotation.x))
		clamp_position()
	elif event is InputEventKey and event.pressed and event.keycode == KEY_HOME:
		position = home_position
		size = minf(home_size, largest_size())
		target_size = size
		_last_size = size

func clamp_position() -> void:
	position.x = clampf(position.x, ground_bounds.position.x, ground_bounds.end.x)
	position.z = clampf(position.z, home_position.z + ground_bounds.position.y, home_position.z + ground_bounds.end.y)
