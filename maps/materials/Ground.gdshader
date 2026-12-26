shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

// Visual detail only: the authoritative R-cell mask still defines roads/building space.
// Soot-dark setts, slab concrete and steel under a warm sun. The palette is tuned against the graded match view:
// brighter and quieter than the iron machines standing on it (docs/art-direction.md#재료와-색).
uniform sampler2D felled_mask : hint_default_black, filter_linear, repeat_disable;
uniform sampler2D road_mask : filter_linear, repeat_disable;
// TerrainBuilder.road_surface: R lane setts, G works-yard earth, B turntable deck and slabs, A coal dust.
uniform sampler2D surface_mask : filter_linear, repeat_disable;
uniform vec2 lane_points[33]; // TerrainBuilder.lane_curve(); the bottom lane mirrors it
uniform vec2 junctions[3];
uniform vec3 slag_pits[3]; // northern x, z and radius
uniform vec3 oil_seeps[4]; // x, z and radius
uniform vec2 map_origin;
uniform vec2 map_size;
uniform vec4 grass_dark : source_color = vec4(0.205, 0.222, 0.165, 1.0);
uniform vec4 grass_light : source_color = vec4(0.300, 0.320, 0.240, 1.0);
uniform vec4 grass_dry : source_color = vec4(0.360, 0.320, 0.225, 1.0);
uniform vec4 plaza_color : source_color = vec4(0.392, 0.418, 0.492, 1.0);
uniform vec4 brick_dark : source_color = vec4(0.306, 0.338, 0.430, 1.0);
uniform vec4 brick_light : source_color = vec4(0.360, 0.408, 0.515, 1.0);
uniform vec4 brick_red : source_color = vec4(0.318, 0.325, 0.385, 1.0);
uniform vec4 mortar_color : source_color = vec4(0.262, 0.285, 0.345, 1.0);
uniform vec4 cinder_color : source_color = vec4(0.285, 0.312, 0.365, 1.0);
uniform vec4 earth_color : source_color = vec4(0.350, 0.358, 0.380, 1.0);
uniform vec4 coal_color : source_color = vec4(0.190, 0.205, 0.235, 1.0);
uniform vec4 ash_color : source_color = vec4(0.370, 0.398, 0.450, 1.0);
uniform vec4 sleeper_color : source_color = vec4(0.205, 0.190, 0.180, 1.0);
uniform vec4 rail_color : source_color = vec4(0.60, 0.61, 0.62, 1.0);
uniform float red_brick_ratio : hint_range(0.0, 0.5) = 0.04;
uniform float coal_ratio : hint_range(0.0, 1.0) = 0.3;
uniform float bump_strength : hint_range(0.0, 1.0) = 0.14;
// Shared low-contrast veil on paved surfaces only.
uniform float surface_saturation : hint_range(0.0, 1.0) = 0.96;
uniform float surface_brightness : hint_range(0.5, 1.0) = 0.98;
uniform vec4 surface_haze_color : source_color = vec4(0.340, 0.372, 0.435, 1.0);
uniform float surface_haze : hint_range(0.0, 1.0) = 0.08;

const float GAUGE = 1.0;        // rail centre to rail centre
const float TRACK_HALF = 1.35;  // cinder ballast either side of the centre line
const float SLEEPER_STEP = 0.8;
const vec2 LANE_BRICK = vec2(0.78, 0.34);  // along the lane, across it
const float SLAB = 2.3;         // concrete slabs of the side yards
const float TURNTABLE = 8.75;   // outer edge of the central locomotive turntable

varying vec2 map_position;

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}
float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
		mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0)), u.x), u.y);
}
float detail_visibility(vec2 p) {
	return 1.0 - smoothstep(0.32, 1.0, max(length(dFdx(p)), length(dFdy(p))));
}

// Distance from the nearer lane's centre line and the distance run along it.
vec2 lane_frame(vec2 p) {
	vec2 q = vec2(p.x, -abs(p.y));
	float best = 1e9;
	float along = 0.0;
	float run = 0.0;
	for (int i = 0; i < 32; i++) {
		vec2 a = lane_points[i];
		vec2 ab = lane_points[i + 1] - a;
		float len = length(ab);
		float t = clamp(dot(q - a, ab) / (len * len), 0.0, 1.0);
		float d = length(q - a - ab * t);
		if (d < best) {
			best = d;
			along = run + t * len;
		}
		run += len;
	}
	return vec2(best, along);
}

// A laid brick: colour and height for its id, the distance to its nearest joint and its position
// within it. Joints fade out where a single brick is too small to read.
vec3 brick(vec2 id, float edge, vec2 local, vec2 size, float visibility, float grain, vec3 tint, inout float height) {
	float tone = hash(id + 3.1);
	// Joint and tone contrast stay low: the paving's pattern must never compete with the units on it.
	vec3 color = mix(brick_dark.rgb, brick_light.rgb, 0.40 + tone * 0.25);
	color = mix(color, brick_red.rgb, step(hash(id + 11.7), red_brick_ratio) * 0.85);
	color += tint;
	color *= mix(vec3(0.99, 1.0, 1.01), vec3(1.015, 1.0, 0.985), hash(id + 5.9));
	color *= 0.97 + grain * 0.05;
	float aa = max(fwidth(edge), 0.003);
	float joint = (1.0 - smoothstep(0.012, 0.026 + aa, edge)) * visibility;
	float bevel = (1.0 - smoothstep(0.02, 0.06, edge)) * (1.0 - joint) * visibility;
	float face = 1.0 - smoothstep(0.1, 0.5, length(local / size));
	color *= 1.0 - bevel * 0.08;
	color += vec3(0.012) * face;
	color = mix(color, mortar_color.rgb, joint * 0.36);
	height += face * 0.006 - bevel * 0.012 - joint * 0.022;
	return color;
}

// A distant dirigible crosses the plaza every 128 seconds. Project onto
// the floor alone so units, fog and selection indicators stay legible.
varying vec2 flight_position;

float airship_shadow(vec2 q) {
	if (abs(q.x) > 16.0 || abs(q.y) > 6.0) {
		return 0.0;
	}
	vec2 hull = q / vec2(13.0, 3.65);
	float envelope = 1.0 - smoothstep(0.63, 1.35, dot(hull, hull));
	// Swept tail fins and the narrower pair of engine pods.
	vec2 tail = vec2(q.x + 10.4 + abs(q.y) * 0.52, q.y);
	float fins = 1.0 - smoothstep(-0.65, 0.9, max(abs(tail.x) - 1.65, abs(tail.y) - 4.65));
	vec2 pod = vec2(q.x + 3.0, abs(q.y) - 3.65) / vec2(2.2, 0.9);
	float engines = 1.0 - smoothstep(0.15, 2.1, dot(pod, pod));
	return max(envelope, max(fins, engines) * 0.85);
}

void vertex() {
	map_position = VERTEX.xz;
	vec2 heading = vec2(0.96, 0.28);
	flight_position = vec2(dot(map_position, heading), dot(map_position, vec2(-heading.y, heading.x)));
	flight_position.x -= (mod(TIME, 128.0) - 64.0) * 2.3;
}

void fragment() {
	vec2 p = map_position;
	vec2 uv = (p - map_origin) / map_size;
	float macro = noise(p * 0.13);
	float patches = noise(p * 0.57 + vec2(17.4, 5.2));
	float grain = noise(p * 3.4) * 0.65 + noise(p * 7.8 + 10.2) * 0.35;
	float fine = mix(0.5, noise(p * 19.0), detail_visibility(p * 19.0));
	float mask = texture(road_mask, uv).r;
	vec4 surface = texture(surface_mask, uv);
	// Ragged edges for loose surfaces; laid brick keeps a straight kerb.
	float ragged = (noise(p * 1.7 + 4.0) - 0.5) * 0.22 * (1.0 - surface.r);
	float road = smoothstep(0.46, 0.54, mask + ragged);
	float height = 0.0;

	// Broad meadow color patches, quiet close-range blades and scattered clover.
	vec3 grass = mix(grass_dark.rgb, grass_light.rgb, macro * 0.38 + patches * 0.42 + grain * 0.20);
	float dry = smoothstep(0.55, 0.86, noise(p * 0.25 + vec2(3.1, 7.7)));
	grass = mix(grass, grass_dry.rgb, dry * 0.30);
	vec2 blade_uv = p * 8.0;
	vec2 blade_local = fract(blade_uv) - 0.5;
	float angle = hash(floor(blade_uv) + 21.0) * 6.283185;
	vec2 direction = vec2(cos(angle), sin(angle));
	float blade_dist = length(vec2(dot(blade_local, vec2(-direction.y, direction.x)) * 3.5, dot(blade_local, direction)));
	float blade_aa = max(fwidth(blade_dist), 0.02);
	float blade = (1.0 - smoothstep(0.28 - blade_aa, 0.28 + blade_aa, blade_dist)) * detail_visibility(blade_uv);
	grass *= 0.91 + grain * 0.13 + fine * 0.035 + blade * 0.085;
	float clover = smoothstep(0.74, 0.87, noise(p * 5.0 + 7.0)) * detail_visibility(p * 5.0);
	grass = mix(grass, grass_light.rgb * 1.08, clover * 0.25);
	// Ash from the works settles on the grass beside the roads.
	float roadside = smoothstep(0.12, 0.46, mask) * (1.0 - road);
	grass = mix(grass, ash_color.rgb * (0.92 + grain * 0.1), roadside * (0.30 + patches * 0.30));
	float grass_height = grain * 0.012 + blade * 0.005;

	// Cinder paths: crushed ash and clinker, the default road surface.
	float clinker = step(0.78, hash(floor(p * 7.0))) * detail_visibility(p * 7.0);
	vec3 cinder = cinder_color.rgb * (0.9 + macro * 0.1 + grain * 0.1 + fine * 0.04);
	cinder = mix(cinder, cinder * mix(0.72, 1.18, hash(floor(p * 7.0) + 2.0)), clinker * 0.6);
	float cinder_height = grain * 0.008 + clinker * 0.006;

	// Works yards: packed earth, the HQ's ground darkened by coal dust in loose drifts.
	vec3 earth = earth_color.rgb * (0.9 + macro * 0.12 + grain * 0.08 + fine * 0.03);
	float pebble = step(0.86, hash(floor(p * 9.0) + 5.0)) * detail_visibility(p * 9.0);
	earth = mix(earth, earth * 0.78, pebble * 0.5);
	float drift = noise(p * 0.55 + 41.0) * 0.6 + noise(p * 1.9 + 3.0) * 0.4;
	float coal = smoothstep(0.62 - coal_ratio * 0.3, 0.8 - coal_ratio * 0.3, drift) * surface.a;
	earth = mix(earth, coal_color.rgb * (0.9 + grain * 0.2), coal * 0.68);
	float earth_height = grain * 0.01 + pebble * 0.004 - coal * 0.003;

	// Lanes: stretcher courses follow the road; a track of sleepers and rails runs down the middle.
	vec2 lane = lane_frame(p);
	vec2 lane_uv = vec2(lane.y, lane.x) / LANE_BRICK;
	float lane_row = floor(lane_uv.y);
	lane_uv.x += mod(lane_row, 2.0) * 0.5;
	vec2 lane_id = vec2(floor(lane_uv.x), lane_row);
	vec2 lane_local = (fract(lane_uv) - 0.5) * LANE_BRICK;
	vec2 lane_edge = LANE_BRICK * 0.5 - abs(lane_local);
	float lane_height = 0.0;
	vec3 paving = brick(lane_id, min(lane_edge.x, lane_edge.y), lane_local, LANE_BRICK,
		detail_visibility(lane_uv), grain, vec3(0.0), lane_height);
	// Wheel-worn dust either side of the track, never whole bricks.
	float wear = (1.0 - smoothstep(TRACK_HALF, TRACK_HALF + 1.8, lane.x)) * smoothstep(0.45, 0.8, noise(p * 0.6 + 9.0));
	paving = mix(paving, ash_color.rgb * 0.92, wear * 0.35);
	float ballast_edge = TRACK_HALF + (noise(p * 3.0) - 0.5) * 0.16;
	float ballast = 1.0 - smoothstep(ballast_edge - 0.05, ballast_edge + 0.05, lane.x);
	vec3 track = cinder * vec3(0.92, 0.92, 0.95);
	float sleeper_phase = abs(fract(lane.y / SLEEPER_STEP) - 0.5) * SLEEPER_STEP;
	float track_detail = detail_visibility(vec2(lane.y / SLEEPER_STEP, lane.x * 4.0));
	float sleeper = (1.0 - smoothstep(0.12, 0.14, sleeper_phase)) * (1.0 - smoothstep(0.88, 0.92, lane.x));
	track = mix(track, sleeper_color.rgb * (0.88 + hash(vec2(floor(lane.y / SLEEPER_STEP), 3.0)) * 0.2), sleeper * mix(0.55, 1.0, track_detail));
	float rail_aa = max(fwidth(lane.x), 0.002);
	float rail = 1.0 - smoothstep(0.035, 0.045 + rail_aa, abs(lane.x - GAUGE * 0.5));
	float rail_shadow = (1.0 - smoothstep(0.045, 0.12, abs(lane.x - GAUGE * 0.5))) * (1.0 - rail);
	track *= 1.0 - rail_shadow * 0.3 * track_detail;
	track = mix(track, rail_color.rgb, rail * mix(0.4, 1.0, track_detail));
	float lane_track = ballast * smoothstep(0.75, 0.95, surface.r);
	paving = mix(paving, track, lane_track);
	lane_height = mix(lane_height, cinder_height + sleeper * 0.01 + rail * 0.02, lane_track);

	// Side yards: big cast slabs laid askew, a few of them broken out down to the cinder bed.
	vec2 slab_uv = mat2(vec2(0.94, 0.342), vec2(-0.342, 0.94)) * p / SLAB;
	vec2 slab_id = floor(slab_uv);
	vec2 slab_local = (fract(slab_uv) - 0.5) * SLAB;
	float slab_edge = SLAB * 0.5 - max(abs(slab_local.x), abs(slab_local.y));
	float slab_aa = max(fwidth(slab_edge), 0.004);
	float slab_joint = 1.0 - smoothstep(0.03, 0.05 + slab_aa, slab_edge);
	vec3 plaza = plaza_color.rgb * (0.88 + hash(slab_id + 2.7) * 0.16 + grain * 0.06 + (patches - 0.5) * 0.14);
	plaza = mix(plaza, cinder * 0.92, step(hash(slab_id + 19.0), 0.1) * 0.8);
	plaza *= 1.0 - slab_joint * 0.34;
	float plaza_height = -slab_joint * 0.02 + hash(slab_id) * 0.004;
	// The centre is a locomotive turntable: riveted deck plates inside a ring rail, one track across.
	float radius = length(p);
	float deck = 1.0 - smoothstep(TURNTABLE - 0.02, TURNTABLE + 0.02 + fwidth(radius), radius);
	float ring = step(2.3, radius) + step(5.0, radius);
	float sectors = 8.0 * max(1.0, ring);
	float turn = (atan(p.y, p.x + 0.00001) / TAU + 0.5) * sectors;
	vec2 plate_gap = vec2(abs(fract(turn + 0.5) - 0.5) * TAU * radius / sectors, min(min(abs(radius - 2.3), abs(radius - 5.0)), abs(radius - 7.55)));
	float deck_aa = max(fwidth(radius), 0.004);
	float plate_seam = 1.0 - smoothstep(0.02, 0.045 + deck_aa, min(plate_gap.x, plate_gap.y));
	vec2 bolt = vec2(plate_gap.x - 0.17, (fract(radius / 0.45) - 0.5) * 0.45);
	float rivet = (1.0 - smoothstep(0.045, 0.06 + deck_aa, length(bolt))) * detail_visibility(p * 3.0);
	vec3 steel_plate = plaza_color.rgb * vec3(0.84, 0.85, 0.87) * (0.9 + hash(vec2(floor(turn), ring)) * 0.17 + grain * 0.07);
	steel_plate = mix(steel_plate, vec3(0.13, 0.083, 0.06), smoothstep(0.6, 0.86, patches * 0.7 + grain * 0.3) * 0.42);
	steel_plate *= 1.0 - plate_seam * 0.42;
	steel_plate *= 1.0 + rivet * 0.35;
	// The bridge: sleepers and rails run west to east, from the hub to the ring wall.
	float span = abs(p.y);
	float bridge = (1.0 - smoothstep(1.3, 1.34, span)) * step(2.3, radius) * step(radius, 7.7);
	vec3 bridge_color = cinder * 0.8;
	float bridge_sleeper = 1.0 - smoothstep(0.12, 0.14, abs(fract(p.x / SLEEPER_STEP) - 0.5) * SLEEPER_STEP);
	bridge_color = mix(bridge_color, sleeper_color.rgb, bridge_sleeper * (1.0 - smoothstep(0.88, 0.92, span)));
	float bridge_rail = 1.0 - smoothstep(0.035, 0.045 + fwidth(span), abs(span - GAUGE * 0.5));
	bridge_color = mix(bridge_color, rail_color.rgb, bridge_rail);
	bridge_color *= 1.0 - 0.45 * smoothstep(1.16, 1.3, span);
	steel_plate = mix(steel_plate, bridge_color, bridge);
	// The pit wall around the deck: a dark gap, the ring rail and a worn iron kerb.
	float pit = smoothstep(7.68, 7.74, radius);
	vec3 pit_color = mix(vec3(0.032), rail_color.rgb * 0.8, 1.0 - smoothstep(0.05, 0.07 + deck_aa, abs(radius - 7.98)));
	pit_color = mix(pit_color, vec3(0.105, 0.1, 0.095) * (0.8 + grain * 0.4), smoothstep(8.24, 8.28, radius));
	steel_plate = mix(steel_plate, pit_color, pit);
	plaza = mix(plaza, steel_plate, deck);
	plaza_height = mix(plaza_height, -plate_seam * 0.02 + rivet * 0.012 + bridge * (bridge_sleeper * 0.01 + bridge_rail * 0.02), deck);

	vec3 surface_color = cinder;
	float surface_height = cinder_height;
	float yard = smoothstep(0.35, 0.65, surface.g + (noise(p * 0.9) - 0.5) * 0.3);
	surface_color = mix(surface_color, earth, yard);
	surface_height = mix(surface_height, earth_height, yard);
	float laned = smoothstep(0.45, 0.55, surface.r);
	surface_color = mix(surface_color, paving, laned);
	surface_height = mix(surface_height, lane_height, laned);
	// Worn courses flare into the cinder tracks around inset iron storm drains.
	vec2 north = p.y > 0.0 ? -p : p;
	vec2 joint = vec2(10.0);
	for (int j = 0; j < 3; j++) {
		vec2 offset = (dot(p, junctions[j]) < 0.0 ? -p : p) - junctions[j];
		if (junctions[j].y < 0.0 && dot(offset, offset) < dot(joint, joint)) joint = offset;
	}
	float reach = length(joint);
	float fade = 1.0 - smoothstep(3.0, 6.0, reach);
	float worn = 0.32 * (patches - 0.5) + 0.42 * (hash(slab_id) - 0.5);
	float plazaed = mix(smoothstep(0.45, 0.55, surface.b),
		smoothstep(0.02, 1.1, surface.b + worn) * 0.78, fade);
	plazaed = max(plazaed, 0.78 * (1.0 - smoothstep(1.85, 3.65, reach + worn * 2.0)));
	surface_color = mix(surface_color, plaza, plazaed);
	surface_height = mix(surface_height, plaza_height, plazaed);
	// Hairline fractures in the slabs, faint axle tracks and spilled oil.
	float fracture = abs(noise(p * 0.52 + 7.4) + 0.19 * grain - 0.59);
	float crack = (1.0 - smoothstep(0.004, 0.022 + fwidth(fracture), fracture)) * smoothstep(0.49, 0.78, macro);
	float wheel = abs(abs(lane.x - 3.6 - 0.26 * sin(lane.y * 0.31)) - 0.66);
	float rut = (1.0 - smoothstep(0.055, 0.17, wheel)) * smoothstep(0.31, 0.58, patches);
	float oil = smoothstep(0.65, 0.81, drift * 0.8 + patches * 0.2);
	surface_color *= 1.0 - 0.23 * crack * plazaed * (1.0 - deck) - 0.16 * rut * laned - 0.34 * oil;
	// Two courses of voussoirs, an oxidised collar and a recessed slotted cover.
	float joint_aa = max(0.015, fwidth(reach));
	float polar = atan(joint.y, joint.x + 0.00001) / TAU;
	float course = floor(reach / 0.52);
	float sector = polar * (12.0 + course * 4.0) + 0.5 * mod(course, 2.0);
	float radial_seam = abs(fract(sector + 0.5) - 0.5) * 0.43;
	float circular_seam = abs(fract(reach / 0.52 + 0.5) - 0.5) * 0.52;
	float groove = 1.0 - smoothstep(0.012, 0.035 + joint_aa, min(radial_seam, circular_seam));
	vec3 stone = mix(cinder, plaza_color.rgb, 0.49) * (0.84 + 0.22 * hash(vec2(floor(sector), course)) + grain * 0.12);
	stone *= 1.0 - groove * 0.26 * detail_visibility(joint * 2.0);
	vec3 collar = vec3(0.26, 0.20, 0.125) * (0.75 + 0.5 * grain);
	float band = 1.0 - smoothstep(0.045, 0.065 + joint_aa, abs(reach - 1.51));
	stone = mix(stone, collar, band * 0.65);
	float slots = smoothstep(0.0, 0.55, cos(joint.x * 29.0)) * detail_visibility(joint * 4.6);
	vec3 drain = vec3(0.112, 0.117, 0.115) * (0.85 + grain * 0.4 - 0.58 * slots);
	drain = mix(drain, collar, smoothstep(0.55, 0.57 + joint_aa, reach));
	stone = mix(drain, stone, smoothstep(0.72, 0.74 + joint_aa, reach));
	surface_color = mix(surface_color, stone, 1.0 - smoothstep(1.96, 2.18 + joint_aa, reach));
	// Soot gathers at the kerb where the road meets the grass.
	float kerb = road * (1.0 - smoothstep(0.56, 0.72, mask));
	surface_color *= 1.0 - kerb * 0.18;

	float surface_luma = dot(surface_color, vec3(0.299, 0.587, 0.114));
	surface_color = mix(vec3(surface_luma), surface_color, surface_saturation) * surface_brightness;
	surface_color = mix(surface_color, surface_haze_color.rgb, surface_haze);
	// The block-mode albedo bake uses a separate layer. Its live mask is applied
	// to the finished blocks, so a reconnect can also clear previously cut areas.
	bool tile_bake = CAMERA_VISIBLE_LAYERS == (1u << 19u);
	float cut = tile_bake ? 0.0 : texture(felled_mask, uv).r;
	vec3 soil = vec3(0.28, 0.224, 0.16) * (0.68 + grain * 0.5 + 0.22 * fine);
	soil += vec3(0.115, 0.095, 0.05) * smoothstep(0.62, 0.84, fine);
	grass = mix(grass, soil, smoothstep(0.025, 0.58, cut + 0.05 * (grain - 0.5)));
	// Crude oil soaks the ground around each seep: a black core with a ragged, browned edge.
	float soak = 0.0;
	for (int i = 0; i < 4; i++) {
		if (oil_seeps[i].z > 0.0) {
			float reach_out = length(p - oil_seeps[i].xy) / oil_seeps[i].z + (patches - 0.5) * 0.7 + (grain - 0.5) * 0.25;
			soak = max(soak, 1.0 - smoothstep(0.45, 1.35, reach_out));
		}
	}
	grass = mix(grass, mix(vec3(0.075, 0.062, 0.045), vec3(0.022, 0.021, 0.02), smoothstep(0.5, 0.95, soak)), soak * 0.82);
	vec3 color = mix(grass, surface_color, road);
	height = mix(grass_height, surface_height, road);

	// Slag pits: furnace slag tipped out, crusted over and still hot in the cracks. The playable plane stays
	// flat for feet and selection rings.
	vec2 bowl = vec2(4.0);
	for (int i = 0; i < 3; i++) {
		vec3 site = slag_pits[i];
		vec2 delta = (north - site.xy) / max(0.01, site.z);
		if (site.z > 0.0 && dot(delta, delta) < dot(bowl, bowl)) bowl = delta;
	}
	float impact_radius = length(bowl);
	vec2 ray = bowl / max(impact_radius, 0.05);
	float shards = noise(ray * 5.0 + impact_radius * 0.42);
	float r = impact_radius + (patches - 0.5) * 0.19 + (shards - 0.5) * 0.19;
	float rim = 1.0 - smoothstep(0.02, 0.21, abs(r - 0.83));
	float inner = smoothstep(0.27, 0.75, r);
	float light = dot(ray, vec2(0.55, 0.83));
	float dust = max(1.0 - smoothstep(0.93, 1.06, r), 0.4 * (1.0 - smoothstep(0.95, 1.4, r))) * road;
	vec3 ash_bed = mix(vec3(0.04, 0.037, 0.036), vec3(0.082, 0.074, 0.069), inner);
	ash_bed *= 0.77 + 0.23 * grain + 0.24 * patches + light * 0.26 * inner;
	// A lip of broken clinker and rusted scrap, without a luminous hazard ring.
	float chips = smoothstep(0.36, 0.54, patches + shards * 0.36 - grain * 0.22);
	vec3 rock = mix(vec3(0.15, 0.138, 0.126), vec3(0.11, 0.07, 0.05), smoothstep(0.5, 0.72, grain)) * (0.46 + shards * 0.78 + 0.34 * grain - light * 0.25);
	ash_bed = mix(ash_bed, rock, rim * (0.33 + 0.67 * chips));
	ash_bed *= 1.0 - 0.38 * crack - 0.26 * smoothstep(0.6, 0.76, shards) * inner;
	// Only sheltered fissures retain heat. Bake their tint into block mode too.
	float pocket = (1.0 - smoothstep(0.23, 0.78, r)) * smoothstep(0.32, 0.66, patches);
	float ember = pocket * (1.0 - smoothstep(0.005, 0.045, fracture));
	ash_bed += vec3(0.11, 0.03, 0.006) * pocket * (1.0 - smoothstep(0.0, 0.12, fracture));
	ash_bed += vec3(0.52, 0.125, 0.012) * ember;
	color = mix(color, ash_bed, dust);
	height = mix(height, 0.32 * inner + 0.28 * rim * chips + grain * 0.09 - crack * 0.1, dust);
	vec3 n = normalize(NORMAL);
	vec3 dx = dFdx(VERTEX);
	vec3 dy = dFdy(VERTEX);
	vec3 r1 = cross(dy, n);
	vec3 r2 = cross(n, dx);
	float det = dot(dx, r1);
	vec3 gradient = (r1 * dFdx(height) + r2 * dFdy(height)) * sign(det) / max(abs(det), 0.000001);
	NORMAL = normalize(n - gradient * bump_strength);
	if (!tile_bake) color *= vec3(1.0) - vec3(0.13, 0.105, 0.075) * airship_shadow(flight_position);
	ALBEDO = color;
	// Skylight fill on the floor only, including patches shaded by trees, and the slag's own heat.
	EMISSION = color * vec3(0.026, 0.034, 0.044) + vec3(0.34, 0.085, 0.008) * ember * dust;
	float steel = max(rail * lane_track * laned, bridge_rail * bridge * deck * plazaed) * road;
	METALLIC = steel * 0.6;
	ROUGHNESS = mix(mix(0.97, 0.9, road), 0.4, steel);
	SPECULAR = mix(0.13, 0.5, steel);
}
