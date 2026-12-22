extends Node3D

# Blender engine origin (0, .9, 1.8), converted to Godot's Y-up axes.
const OUTLET := Vector3(.751, 1.592, -.624)
const STROKE := .248
const LIFE := 1.18
const POOL := 24
static var soot: Texture2D
var pistons: Array[Node3D] = []
var smoke: Array[Sprite3D] = []
var velocity: Array[Vector3] = []
var ages: Array[float] = []
var cursor := 0
var phase := 0.0
var speed := .75
var load_factor := 0.0
var last_position: Vector3
@onready var pack: Node3D = $"../Chassis/Turntable/PowerPack"

func _ready() -> void:
	for i in 6:
		pistons.append(pack.get_node("Piston%d" % (i+1)))
	if soot == null:
		soot = _cloud()
	for i in POOL:
		var puff := Sprite3D.new()
		puff.texture = soot
		puff.billboard = BaseMaterial3D.BILLBOARD_ENABLED
		puff.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		puff.top_level = true
		puff.visible = false
		add_child(puff)
		smoke.append(puff)
		ages.append(LIFE)
		velocity.append(Vector3.ZERO)
	last_position = global_position

static func _cloud() -> Texture2D:
	var noise := FastNoiseLite.new()
	noise.frequency = .064
	noise.fractal_octaves = 4
	var image := Image.create(96,96,false,Image.FORMAT_RGBA8)
	for y in 96:
		for x in 96:
			var r := Vector2(x-48,y-48).length()/48.0
			var n := noise.get_noise_2d(x,y)
			var density := (1.0-smoothstep(.08,1.0,r)) * clampf(.67+n,.0,1.0)
			image.set_pixel(x,y,Color(1,1,1,density))
	image.generate_mipmaps()
	return ImageTexture.create_from_image(image)

func _process(delta: float) -> void:
	# The pursuit preview loops by repositioning the walker.
	var travel := global_position-last_position
	last_position = global_position
	speed = move_toward(speed, .75 + .5*load_factor, delta*1.6)
	var previous := floori(phase)
	phase += delta*speed*6.0
	for beat in range(previous+1,floori(phase)+1):
		_exhaust(beat%6)
	phase = fposmod(phase,6.0)
	for i in 6:
		var wave := .5+.5*cos((phase-i)*TAU/6.0)
		pistons[i].position.y = .996+STROKE*wave*wave
	for i in POOL:
		if ages[i] >= LIFE: continue
		var puff := smoke[i]
		if travel.length_squared() > 4.0 and ages[i] > 0:
			puff.global_position += travel
		ages[i] += delta
		var t := minf(ages[i]/LIFE,1.0)
		puff.visible = t < 1.0
		puff.global_position += (velocity[i]+Vector3.UP*t*.64)*delta
		puff.pixel_size = (.29+1.29*t)/96.0
		var shade := .135+.38*t
		puff.modulate = Color(shade,shade*.96,shade*.92,(1.0-t*t)*.76)

func _exhaust(index: int) -> void:
	var side := -1.0 if index%2 == 0 else 1.0
	var origin := pack.to_global(Vector3(side*OUTLET.x,OUTLET.y,OUTLET.z))
	for j in 2:
		var i := cursor
		cursor = (cursor+1)%POOL
		ages[i] = 0
		smoke[i].global_position = origin
		var drift := .19*sin(i*4.7)
		velocity[i] = pack.global_basis * Vector3(side*.14+drift,1.18+.26*j,-.63-.29*j+drift)
