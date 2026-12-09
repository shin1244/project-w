shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

// Roads laid by workers during a match (maps/BuiltRoads.cs). Visual only: the server owns which
// cells are road. A finished cell is square stone setts in cinder joints, held by a timber kerb
// wherever it meets ground that is not road. While building, setts fill in over a cinder bed as
// progress rises; a planned cell shows only the surveyor's stakes and string line.
// Toned like Ground.gdshader's paved surfaces so units still read on top of it.
uniform sampler2D cells : filter_nearest, repeat_disable; // R: state / 3, G: build progress
uniform vec2 map_origin;
uniform float cell_size = 1.0;
uniform ivec2 grid_size;
uniform vec4 sett_dark : source_color = vec4(0.40, 0.38, 0.35, 1.0);
uniform vec4 sett_light : source_color = vec4(0.56, 0.53, 0.48, 1.0);
uniform vec4 joint_color : source_color = vec4(0.27, 0.26, 0.24, 1.0);
uniform vec4 cinder_color : source_color = vec4(0.42, 0.40, 0.37, 1.0);
uniform vec4 kerb_color : source_color = vec4(0.33, 0.25, 0.18, 1.0);
uniform vec4 string_color : source_color = vec4(0.86, 0.78, 0.58, 1.0);
uniform vec4 stake_color : source_color = vec4(0.35, 0.26, 0.2, 1.0);
uniform vec4 coal_color : source_color = vec4(0.25, 0.24, 0.23, 1.0);
uniform float setts_per_cell = 3.0;
uniform float kerb_width : hint_range(0.0, 0.3) = 0.12;
uniform float bump_strength : hint_range(0.0, 1.0) = 0.18;
uniform float surface_saturation : hint_range(0.0, 1.0) = 0.78;
uniform float surface_brightness : hint_range(0.5, 1.0) = 0.9;
uniform vec4 surface_haze_color : source_color = vec4(0.40, 0.37, 0.33, 1.0);
uniform float surface_haze : hint_range(0.0, 1.0) = 0.2;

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

int state_at(ivec2 c) {
	if (c.x < 0 || c.y < 0 || c.x >= grid_size.x || c.y >= grid_size.y) return 0;
	return int(round(texelFetch(cells, c, 0).r * 3.0));
}

// Distance (in cells) from f to the nearest side or corner this cell shares with non-road.
float edge_distance(ivec2 c, vec2 f) {
	float edge = 1.0;
	bool w = state_at(c + ivec2(-1, 0)) > 0;
	bool e = state_at(c + ivec2(1, 0)) > 0;
	bool n = state_at(c + ivec2(0, -1)) > 0;
	bool s = state_at(c + ivec2(0, 1)) > 0;
	if (!w) edge = min(edge, f.x);
	if (!e) edge = min(edge, 1.0 - f.x);
	if (!n) edge = min(edge, f.y);
	if (!s) edge = min(edge, 1.0 - f.y);
	if (w && n && state_at(c + ivec2(-1, -1)) == 0) edge = min(edge, max(f.x, f.y));
	if (e && n && state_at(c + ivec2(1, -1)) == 0) edge = min(edge, max(1.0 - f.x, f.y));
	if (w && s && state_at(c + ivec2(-1, 1)) == 0) edge = min(edge, max(f.x, 1.0 - f.y));
	if (e && s && state_at(c + ivec2(1, 1)) == 0) edge = min(edge, max(1.0 - f.x, 1.0 - f.y));
	return edge;
}

void vertex() {
	map_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	vec2 g = (map_position - map_origin) / cell_size;
	ivec2 c = ivec2(floor(g));
	vec2 f = fract(g);
	int state = state_at(c);
	if (state == 0) discard;
	float progress = texelFetch(cells, c, 0).g;
	float edge = edge_distance(c, f);
	vec2 p = map_position;
	float grain = noise(p * 3.4) * 0.65 + noise(p * 7.8 + 10.2) * 0.35;
	float aa = max(fwidth(edge), 0.002);

	// Surveyor's marks: a string line just inside the kerb and a stake at each outer corner.
	float string_line = 1.0 - smoothstep(0.012, 0.012 + aa, abs(edge - kerb_width * 0.5));
	vec2 corner = min(f, 1.0 - f);
	float stake = (1.0 - step(0.075, max(corner.x, corner.y))) * step(edge, 0.08);

	if (state == 1) {
		if (string_line < 0.5 && stake < 0.5) discard;
		ALBEDO = mix(string_color.rgb, stake_color.rgb, stake);
		ROUGHNESS = 0.95;
	} else {

		// Cinder bed under everything.
		vec3 cinder = cinder_color.rgb * (0.88 + grain * 0.14);
		cinder = mix(cinder, cinder * 0.75, step(0.8, hash(floor(p * 7.0))) * 0.5);
		float height = grain * 0.008;

		// Setts: square stones in running courses, a third of a cell each.
		vec2 sett_uv = g * setts_per_cell;
		float row = floor(sett_uv.y);
		sett_uv.x += mod(row, 2.0) * 0.5;
		vec2 sett_id = vec2(floor(sett_uv.x), row);
		vec2 local = fract(sett_uv) - 0.5;
		float sett_edge = 0.5 - max(abs(local.x), abs(local.y));
		float joint = 1.0 - smoothstep(0.05, 0.05 + max(fwidth(sett_edge), 0.01), sett_edge);
		float tone = hash(sett_id + 3.1);
		vec3 sett = mix(sett_dark.rgb, sett_light.rgb, 0.25 + tone * 0.6) * (0.95 + grain * 0.08);
		sett *= mix(vec3(0.98, 1.0, 1.02), vec3(1.03, 1.0, 0.96), hash(sett_id + 7.7));
		float dome = 1.0 - smoothstep(0.0, 0.5, length(local));
		sett += vec3(0.02) * dome;
		// While building, a sett is laid once progress passes its own threshold.
		float laid = state == 3 ? 1.0 : step(hash(sett_id + 19.3) * 0.95 + 0.02, progress);
		vec3 paving = mix(sett, joint_color.rgb * (0.9 + grain * 0.2), joint);
		float paving_height = dome * 0.012 - joint * 0.02;
		vec3 color = mix(cinder, paving, laid);
		height = mix(height, paving_height, laid);
		// Coal dust from the carts settles in loose drifts.
		float drift = noise(p * 0.7 + 23.0) * 0.6 + noise(p * 2.3) * 0.4;
		color = mix(color, coal_color.rgb, smoothstep(0.68, 0.85, drift) * 0.35);

		// Timber kerb: planks along every edge that meets non-road, spiked with iron.
		float kerb_built = state == 3 ? 1.0 : step(0.75, progress);
		float kerb = (1.0 - smoothstep(kerb_width - aa, kerb_width + aa, edge)) * kerb_built;
		float along = abs(f.x - 0.5) < abs(f.y - 0.5) ? g.x : g.y;
		float plank = fract(along * 2.0);
		float seam = 1.0 - smoothstep(0.02, 0.05, min(plank, 1.0 - plank));
		vec3 timber = kerb_color.rgb * (0.85 + noise(vec2(along * 30.0, edge * 4.0)) * 0.25);
		timber *= 1.0 - seam * 0.45;
		color = mix(color, timber, kerb);
		height = mix(height, 0.02 - seam * 0.015, kerb);

		// Stakes and string stay up until the kerb is laid.
		float marks = (1.0 - kerb_built) * max(string_line, stake);
		color = mix(color, mix(string_color.rgb, stake_color.rgb, stake), marks);

		float luma = dot(color, vec3(0.299, 0.587, 0.114));
		color = mix(vec3(luma), color, surface_saturation) * surface_brightness;
		color = mix(color, surface_haze_color.rgb, surface_haze * (1.0 - marks));

		vec3 n = normalize(NORMAL);
		vec3 dx = dFdx(VERTEX);
		vec3 dy = dFdy(VERTEX);
		vec3 r1 = cross(dy, n);
		vec3 r2 = cross(n, dx);
		float det = dot(dx, r1);
		vec3 gradient = (r1 * dFdx(height) + r2 * dFdy(height)) * sign(det) / max(abs(det), 0.000001);
		NORMAL = normalize(n - gradient * bump_strength);
		ALBEDO = color;
		ROUGHNESS = mix(0.92, 0.85, laid);
		SPECULAR = 0.15;
	}
}
