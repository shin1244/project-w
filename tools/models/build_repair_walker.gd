extends "res://tools/models/build_tier_one_units.gd"
## godot --headless --path . --script res://tools/models/build_repair_walker.gd
## Coordinates in assembly space. -Z is forward. The crane is just under six standing pilots tall.
const AXLE := Basis(Vector3.FORWARD, PI/2)
const FRONT := Basis(Vector3.RIGHT, PI/2)
const HIP := Vector3(0,1.12,0)

func _initialize() -> void:
	for key in ["neutral","team"]:
		var mat := StandardMaterial3D.new()
		mat.resource_name = "machine_vertex_colors"
		mat.vertex_color_use_as_albedo = true
		mat.vertex_color_is_srgb = true
		mat.roughness = .76
		if key == "team": mat.albedo_color = Color("48779a")
		materials[key] = mat
	begin_walker("res://visuals/WalkerGlass.gdshader")
	# The lightest of the three barracks walkers at match zoom: chipped non-metal paint on the deck
	# and the crane, over the same rusty iron frame (docs/art-direction.md "병과별 명도").
	var paint: StandardMaterial3D = materials["neutral"].duplicate()
	paint.resource_name = "chipped_paint"
	paint.metallic = .08
	paint.metallic_texture = null
	paint.roughness = .78
	paint.roughness_texture = null
	materials["paint"] = paint
	vertex_palette = PALETTE.duplicate()
	vertex_palette.merge({"iron":Color("4c4b49"),"gunmetal":Color("676965"),
		"steel":Color("939890"),"brass":Color("b48b56"),"bronze":Color("966442"),
		"gold":Color("eeaf48"),"jacket":Color("744831"),"skin":Color("ca9066"),
		"ivory":Color("e2d7b8"),"safety":Color("e9b43a"),"hazard":Color("2d2925")},true)
	occlusion_strength = .78
	chassis()
	for s: int in [-1,1]:
		leg(s)
		tool_arm(s)
	basket()
	jib()
	vapor_pack()
	save_model("res://units/models/RepairWalkerRig.tscn")
	print("PASS: baked repair walker")
	quit()

func mount(path := "") -> void:
	finish_part()
	if path.is_empty(): return
	var parent := rig.get_node(path) as Node3D
	var pivot := origin
	var current := parent
	while current != rig:
		pivot -= current.position
		current = current.get_parent()
	part.owner = null
	for child in part.get_children(): child.owner = null
	part.reparent(parent,false)
	part.position = pivot
	part.owner = rig
	for child in part.get_children(): child.owner = rig

func tank(at: Vector3, r: float, h: float, paint: String) -> void:
	cylinder(paint,at,r,r,h)
	for s: int in [-1,1]:
		var cap := at + Vector3.UP * h*.5*s
		cylinder("bronze",cap,r*.78,r*1.03,.085,Basis(Vector3.RIGHT,PI if s < 0 else 0.0))
		cylinder("iron",cap-Vector3.UP*s*.064,r*1.065,r*1.065,.05)
	cylinder("brass",at+Vector3.UP*(h*.5+.066),r*.43,r*.49,.075)

func gauge(at: Vector3) -> void:
	cylinder("bronze",at,.081,.081,.068,FRONT)
	cylinder("linen",at+FACE*.037,.065,.065,.035,FRONT)
	beam("soot",at+Vector3(-.023,-.024,-.06),at+Vector3(.029,.034,-.06),.031,.031)

func chassis() -> void:
	begin_part("Body",HIP)
	rod("iron",HIP-Vector3.RIGHT*.38,HIP+Vector3.RIGHT*.38,.129)
	chamfered("bronze",HIP,Vector2(.42,.42),Vector2(.55,.49),.24)
	cylinder("dark",Vector3(0,1.28,0),.295,.237,.167)
	cylinder("brass",Vector3(0,1.326,0),.303,.303,.059)
	chamfered("ivory",Vector3(0,1.56,.08),Vector2(.72,.7),Vector2(.88,.84),.413)
	chamfered("team",Vector3(0,1.787,.08),Vector2(.894,.862),Vector2(.71,.68),.083)
	box("ivory",Vector3(0,1.527,-.324),Vector3(.664,.196,.079))
	tank(Vector3(0,1.66,.553),.257,.705,"ivory")
	cylinder("team",Vector3(0,1.62,.553),.267,.267,.132)
	for s: int in [-1,1]:
		var x := s*.326
		tank(Vector3(x,1.597,.486),.109,.522,"gunmetal")
		rod("bronze",Vector3(x,1.92,.49),Vector3(x,1.92,.23),.036)
		rod("bronze",Vector3(x,1.92,.23),Vector3(x,1.76,.23),.036)
		gear(Vector3(s*.418,1.592,.184),Vector3.RIGHT*s,.152,16)
		box("team",Vector3(s*.401,1.6,-.087),Vector3(.084,.258,.215))
		rod("iron",Vector3(s*.154,1.302,-.401),Vector3(s*.154,1.302,.055),.061)
		beam("iron",Vector3(s*.235,1.45,-.19),Vector3(s*.235,1.31,-.554),.08,.093)
	rod("iron",Vector3(0,1.95,.554),Vector3(0,2.245,.554),.091)
	cylinder("bronze",Vector3(0,2.206,.554),.119,.119,.079)
	cylinder("dark",Vector3(0,2.249,.554),.096,.096,.035)
	mount()

func leg(s: int) -> void:
	var side := "LeftLeg" if s > 0 else "RightLeg"
	var hip := HIP + Vector3.RIGHT*s*.337
	var knee := Vector3(s*.426,.665,.342)
	var ankle := Vector3(s*.473,.162,-.058)
	var outward := Vector3.RIGHT*s
	begin_part(side,hip)
	hub(hip,outward,.176,.233)
	beam("iron",hip,knee,.196,.204)
	beam("ivory",hip.lerp(knee,.18),hip.lerp(knee,.74),.239,.233)
	piston(hip+FACE*.135,knee+FACE*.167,.061)
	mount()
	begin_part("Knee",knee)
	hub(knee,outward,.149,.238)
	beam("iron",knee,ankle,.169,.161)
	piston(knee+Vector3.BACK*.093,ankle+Vector3.BACK*.153,.057)
	var tilt := Basis(Vector3.RIGHT,.68)
	var center := knee.lerp(ankle,.54)+FACE*.066
	box("ivory",center,Vector3(.28,.427,.183),tilt)
	box("gunmetal",center+tilt.y*.125,Vector3(.295,.109,.2),tilt)
	box("soot",center-tilt.y*.135,Vector3(.295,.118,.2),tilt)
	for i in [-1,0,1]:
		box("gold",center-tilt.y*.135-tilt.z*.108+Vector3.RIGHT*i*.093,Vector3(.048,.114,.034),tilt*Basis(Vector3.BACK,-.48))
	mount(side)
	begin_part("Foot",ankle)
	hub(ankle,outward,.11,.281)
	chamfered("iron",ankle-Vector3.UP*.086,Vector2(.405,.46),Vector2(.31,.302),.152)
	for i in [-1,1]:
		var toe := ankle+Vector3(i*.108,-.104,-.236)
		chamfered("gunmetal",toe,Vector2(.192,.306),Vector2(.134,.196),.116)
		box("bronze",toe+Vector3.UP*.059,Vector3(.131,.04,.094))
	mount(side+"/Knee")

func tool_arm(s: int) -> void:
	var side := "LeftArm" if s > 0 else "RightArm"
	var axis := Vector3.RIGHT*s
	var a := Vector3(s*.531,1.593,-.14)
	var b := Vector3(s*.786,1.144,.021)
	var c := Vector3(s*.776,.89,-.571)
	begin_part(side,a)
	hub(a,axis,.178,.267)
	beam("iron",a,b,.16,.18)
	beam("team",a.lerp(b,.17),a.lerp(b,.71),.197,.224)
	piston(a+FACE*.132,b+FACE*.149,.056)
	mount("Body")
	var path := "Body/"+side
	begin_part("Forearm",b)
	hub(b,axis,.129,.224)
	beam("gunmetal",b,c,.162,.172)
	piston(b+Vector3.UP*.091,c+Vector3.UP*.11,.051)
	beam("safety",b.lerp(c,.34),b.lerp(c,.82),.189,.198)
	hub(c,axis,.11,.19)
	mount(path)
	path += "/Forearm"
	begin_part("Tool",c)
	if s > 0:
		box("iron",c+FACE*.094,Vector3(.207,.234,.193))
		box("steel",c+Vector3(.108,0,-.111),Vector3(.102,.202,.178))
		for j in [-1,1]:
			var knuckle := c+Vector3(0,j*.166,-.224)
			beam("bronze",c+FACE*.11,knuckle,.138,.112)
			beam("gunmetal",knuckle,c+Vector3(0,j*.135,-.4),.115,.109)
			box("steel",c+Vector3(0,j*.098,-.402),Vector3(.121,.126,.079))
	else:
		var tip := c+Vector3(0,-.178,-.386)
		rod("iron",c,tip,.068)
		rod("bronze",c,c.lerp(tip,.65),.115)
		rod("brass",c.lerp(tip,.58),c.lerp(tip,.81),.088)
		rod("lamp",c.lerp(tip,.87),tip,.043)
		var marker := Node3D.new()
		marker.name = "BeamOrigin"
		part.add_child(marker)
		marker.position = tip-c
	mount(path)
	if s < 0: add_sparks()

func basket() -> void:
	var seat := Vector3(0,1.44,-.536)
	begin_part("Basket",seat)
	chamfered("iron",Vector3(0,1.304,-.639),Vector2(.48,.548),Vector2(.623,.674),.129)
	for s: int in [-1,1]:
		rod("steel",Vector3(s*.154,1.302,-.64),Vector3(s*.154,1.302,.03),.037)
	box("team",Vector3(0,1.333,-.958),Vector3(.516,.096,.051))
	box("leather_pad",seat,Vector3(.308,.083,.288))
	box("leather_pad",seat+Vector3(0,.123,.112),Vector3(.283,.27,.076))
	for s: int in [-1,1]:
		var x := s*.254
		rod("iron",Vector3(x,1.34,-.926),Vector3(x,1.64,-.926),.026)
		rod("iron",Vector3(x,1.64,-.926),Vector3(x,1.64,-.372),.026)
		rod("bronze",Vector3(x,1.333,-.48),Vector3(x,1.64,-.48),.032)
		var hip := seat+Vector3(s*.065,.063,0)
		var knee := hip+Vector3(s*.024,0,-.16)
		beam("jacket",hip,knee,.091,.088)
		beam("jacket",knee,knee+Vector3(0,-.114,-.031),.081,.077)
		box("leather_pad",knee+Vector3(0,-.114,-.073),Vector3(.094,.068,.142))
	rod("iron",Vector3(-.254,1.64,-.926),Vector3(.254,1.64,-.926),.025)
	gauge(Vector3(.228,1.735,-.441))
	rod("bronze",Vector3(.228,1.62,-.441),Vector3(.228,1.735,-.441),.022)
	rod("iron",Vector3(.182,1.382,-.769),Vector3(.182,1.548,-.789),.026)
	rod("bronze",Vector3(-.164,1.375,-.817),Vector3(-.164,1.707,-.817),.024)
	cylinder("pressure_red",Vector3(-.164,1.698,-.817),.077,.077,.039)
	mount("Body")
	begin_part("Pilot",seat)
	chamfered("linen",seat+Vector3(0,.154,-.026),Vector2(.146,.116),Vector2(.216,.135),.208)
	box("jacket",seat+Vector3(0,.129,-.091),Vector3(.171,.16,.039))
	for s: int in [-1,1]:
		beam("leather_pad",seat+Vector3(s*.064,.106,-.114),seat+Vector3(s*.078,.263,-.078),.033,.032)
		var shoulder := seat+Vector3(s*.114,.225,-.028)
		var elbow := seat+Vector3(s*.18,.151,-.119)
		var hand := Vector3(s*.178,1.626 if s>0 else 1.746,-.79)
		rod("skin",shoulder,elbow,.044)
		rod("skin",elbow,hand,.039)
		box("leather_pad",hand,Vector3(.083,.077,.077))
	# Hand torch and the operator's hand move as one.
	rod("bronze",Vector3(.182,1.565,-.789),Vector3(.182,1.705,-.789),.029)
	rod("brass",Vector3(.182,1.705,-.789),Vector3(.182,1.748,-.919),.023)
	rod("lamp",Vector3(.182,1.748,-.919),Vector3(.182,1.752,-.962),.017)
	var head := seat+Vector3(0,.322,-.062)
	cylinder("skin",head,.084,.061,.154)
	cylinder("hair",head+Vector3.UP*.075,.059,.089,.065)
	box("skin",head+FACE*.076,Vector3(.036,.041,.041))
	box("hair",head+Vector3(0,-.031,-.067),Vector3(.108,.032,.034),Basis(Vector3.BACK,.13))
	box("linen",head+Vector3(.009,-.046,-.079),Vector3(.077,.03,.031),Basis(Vector3.BACK,.21))
	for s: int in [-1,1]:
		var lens := head+Vector3(.041*s,.055,-.076)
		cylinder("bronze",lens,.039,.039,.039,FRONT)
		cylinder("lamp",lens+FACE*.022,.026,.026,.031,FRONT)
		box("hair",head+Vector3(.036*s,.012,-.07),Vector3(.037,.03,.03))
		cylinder("iron",head+Vector3(s*.056,-.107,-.068),.032,.032,.048,FRONT)
	box("dark",head+Vector3(0,-.11,-.072),Vector3(.089,.071,.065))
	mount("Body/Basket")
	begin_part("Wrench",Vector3(-.178,1.746,-.79))
	var jaw := origin+Vector3(-.094,.189,-.043)
	beam("brass",origin-Vector3.UP*.063,jaw,.045,.046)
	box("brass",jaw,Vector3(.122,.047,.056))
	box("bronze",jaw+Vector3(-.046,.038,0),Vector3(.042,.087,.059))
	box("brass",jaw+Vector3(0,.079,0),Vector3(.115,.038,.054))
	mount("Body/Basket/Pilot")

func jib() -> void:
	begin_part("Crane",Vector3(0,1.838,.169))
	var heel := Vector3(0,2.531,.224)
	var tip := Vector3(0,2.918,-1.335)
	var tail := Vector3(0,2.444,.531)
	cylinder("bronze",origin,.224,.239,.106)
	for s: int in [-1,1]:
		var x := s*.15
		for z in [.027,.331]:
			beam("iron",Vector3(x,1.834,z),heel+Vector3(x,0,z-.165),.074,.077)
		beam("bronze",Vector3(x,1.881,.033),Vector3(x,2.443,.365),.063,.064)
		beam("bronze",Vector3(x,1.881,.334),Vector3(x,2.443,.068),.063,.064)
		var offset := Vector3(x,0,0)
		for h: float in [-.082,.082]:
			var d := offset+Vector3.UP*h
			beam("safety" if h>0 else "iron",tail+d,tip+d,.095,.095)
		for i in 6:
			var rise := Vector3.UP*(.082 if i%2==0 else -.082)
			beam("brass",tail.lerp(tip,i/6.0)+offset+rise,tail.lerp(tip,(i+1)/6.0)+offset-rise,.055,.055)
		hub(heel+offset,Vector3.RIGHT*s,.135,.081)
		piston(Vector3(x,1.866,.037),heel.lerp(tip,.46)+offset,.055)
	for wheel in [tip,tail]:
		cylinder("iron",wheel,.119,.119,.266,AXLE)
		cylinder("bronze",wheel,.081,.081,.295,AXLE)
		cylinder("steel",wheel,.041,.041,.332,AXLE)
	# From above the open truss vanished into the ground; a broad painted walkway on top of the boom
	# gives it a solid shape, with a few wide hazard bands (wide on purpose: thin stripes alias).
	var span := tail.lerp(tip,.24)
	var boom_up := Vector3.RIGHT.cross((tip-tail).normalized())
	for i in 5:
		var a := span.lerp(tip,i/5.0)
		var b := span.lerp(tip,(i+1)/5.0)
		beam("hazard" if i%2==1 else "safety",a+boom_up*.13,b+boom_up*.13,.42,.05)
	# Amber work beacon at the boom tip: a warm dot that stays above a crowd.
	cylinder("iron",tip+Vector3.UP*.19,.085,.1,.06)
	cylinder("amber",tip+Vector3.UP*.27,.075,.085,.11)
	box("team",tail+Vector3.BACK*.091,Vector3(.479,.248,.204))
	var along := (tip-tail).normalized()
	var up := Vector3.RIGHT.cross(along)
	box("team",tail+up*.15+along*.158,Vector3(.54,.163,.43),Basis(Vector3.RIGHT,up,-along))
	mount("Body")
	begin_part("Hook",tip)
	var block := tip-Vector3.UP*.459
	for s: int in [-1,1]:
		rod("iron",tip+Vector3.RIGHT*s*.048,block+Vector3.RIGHT*s*.048,.018)
	chamfered("bronze",block,Vector2(.134,.135),Vector2(.185,.16),.184)
	cylinder("steel",block,.039,.039,.196,FRONT)
	var chain := [Vector3(0,-.077,0),Vector3(0,-.16,0),Vector3(.102,-.231,.008),
		Vector3(.081,-.321,.006),Vector3(-.008,-.37,0),Vector3(-.105,-.323,-.009),Vector3(-.121,-.24,-.01)]
	for i in chain.size()-1:
		rod("steel",block+chain[i],block+chain[i+1],.039 if i<5 else .027)
	mount("Body/Crane")

func vapor_pack() -> void:
	begin_part("Overtime",Vector3(0,1.59,.56))
	for s: int in [-1,1]:
		var x := s*.538
		var at := Vector3(x,1.786,.463)
		var tint := "mint" if s<0 else "honey"
		vertex_palette[tint] = Color("6af5a1" if s<0 else "ffc154")
		box("iron",at-Vector3.UP*.236,Vector3(.318,.142,.319))
		tank(at,.146,.603,tint)
		cylinder("brass",at,.159,.159,.04)
		for dx in [-.12,.12]:
			rod("bronze",at+Vector3(dx,-.264,.083),at+Vector3(dx,.265,.083),.019)
		rod("steel",at+Vector3(.068,-.194,.13),at+Vector3(.068,.194,.13),.017)
		for dx in [-.12,.12]:
			rod("bronze",at+Vector3(dx,-.264,-.083),at+Vector3(dx,.265,-.083),.019)
		gauge(at+Vector3(0,.252,-.145))
		var nozzle := at+Vector3(s*.184,.604,-.311)
		var bend := at+Vector3(0,.471,-.311)
		rod("bronze",at+Vector3.UP*.35,bend,.043)
		rod("brass",bend,nozzle,.047)
		rod("iron",bend.lerp(nozzle,.69),nozzle,.068)
		for i in 3:
			cylinder("dark",bend.lerp(nozzle,.74+i*.106)+FACE*.065,.018,.018,.031,FRONT)
		var mist := MeshInstance3D.new()
		mist.name = "VaporL" if s>0 else "VaporR"
		var sprite := QuadMesh.new()
		sprite.size = Vector2(.93,.876)
		sprite.center_offset = Vector3.UP*.372
		var fog := ShaderMaterial.new()
		fog.shader = load("res://visuals/MintVapor.gdshader")
		fog.set_shader_parameter("phase",.33 if s>0 else .0)
		sprite.material = fog
		mist.mesh = sprite
		mist.position = nozzle-origin
		mist.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		part.add_child(mist)
	mount("Body")
	part.visible = false

func surface(key: String) -> SurfaceTool:
	if key in ["ivory","safety","hazard"]:
		if not surfaces.has("paint"):
			var st := SurfaceTool.new()
			st.begin(Mesh.PRIMITIVE_TRIANGLES)
			st.set_material(materials["paint"])
			surfaces["paint"] = st
		return surfaces["paint"]
	if key not in ["mint","honey"]: return super.surface(key)
	if not surfaces.has(key):
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		var glass := StandardMaterial3D.new()
		glass.vertex_color_use_as_albedo = true
		glass.vertex_color_is_srgb = true
		glass.roughness = .32
		glass.emission_enabled = true
		glass.emission = vertex_palette[key]
		glass.emission_energy_multiplier = .23
		st.set_material(glass)
		surfaces[key] = st
	return surfaces[key]

func add_sparks() -> void:
	begin_part("Sparks",Vector3.ZERO)
	for i in 6:
		var ray := Basis(Vector3.BACK,i*TAU/6)*Vector3.UP
		beam("amber",ray*.066,ray*(.163 if i%2==0 else .117),.032,.033)
	cylinder("lamp",Vector3.ZERO,.071,.071,.12,FRONT)
	mount("Body/RightArm/Forearm/Tool/BeamOrigin")
	part.position = Vector3.ZERO
	part.visible = false
