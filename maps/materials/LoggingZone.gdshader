shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled, fog_disabled;

// Logging zones (maps/LoggingZones.cs): brass hatching with a solid border, painted on the ground
// under the trees, like a surveyor's chalk on a company plot. While dragging, cells to add glow
// pale gold and cells to remove show red cross-hatching. Visual only.
uniform sampler2D cells : filter_nearest, repeat_disable; // R zone, G preview add, B preview remove
uniform vec2 map_origin;
uniform float cell_size = 1.0;
uniform ivec2 grid_size;
uniform vec4 zone_color : source_color = vec4(0.85, 0.68, 0.27, 1.0);
uniform vec4 add_color : source_color = vec4(1.0, 0.93, 0.62, 1.0);
uniform vec4 remove_color : source_color = vec4(0.89, 0.36, 0.3, 1.0);
uniform float emphasis : hint_range(0.0, 1.0) = 1.0;
uniform float stripe_spacing = 0.9;
uniform float border_width : hint_range(0.0, 0.3) = 0.09;

varying vec2 map_position;

float channel_at(ivec2 c, int channel) {
	if (c.x < 0 || c.y < 0 || c.x >= grid_size.x || c.y >= grid_size.y) return 0.0;
	vec4 v = texelFetch(cells, c, 0);
	return channel == 0 ? v.r : (channel == 1 ? v.g : v.b);
}

// Distance (in cells) to the nearest side or corner shared with a cell outside the set.
float edge_distance(ivec2 c, vec2 f, int channel) {
	float edge = 1.0;
	bool w = channel_at(c + ivec2(-1, 0), channel) > 0.5;
	bool e = channel_at(c + ivec2(1, 0), channel) > 0.5;
	bool n = channel_at(c + ivec2(0, -1), channel) > 0.5;
	bool s = channel_at(c + ivec2(0, 1), channel) > 0.5;
	if (!w) edge = min(edge, f.x);
	if (!e) edge = min(edge, 1.0 - f.x);
	if (!n) edge = min(edge, f.y);
	if (!s) edge = min(edge, 1.0 - f.y);
	if (w && n && channel_at(c + ivec2(-1, -1), channel) < 0.5) edge = min(edge, max(f.x, f.y));
	if (e && n && channel_at(c + ivec2(1, -1), channel) < 0.5) edge = min(edge, max(1.0 - f.x, f.y));
	if (w && s && channel_at(c + ivec2(-1, 1), channel) < 0.5) edge = min(edge, max(f.x, 1.0 - f.y));
	if (e && s && channel_at(c + ivec2(1, 1), channel) < 0.5) edge = min(edge, max(1.0 - f.x, 1.0 - f.y));
	return edge;
}

float stripes(vec2 p, float direction) {
	float s = fract((p.x + p.y * direction) / stripe_spacing);
	float aa = max(fwidth(s), 0.01);
	return smoothstep(0.5 - aa, 0.5 + aa, s) * (1.0 - smoothstep(1.0 - aa, 1.0, s));
}

void vertex() {
	map_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	vec2 g = (map_position - map_origin) / cell_size;
	ivec2 c = ivec2(floor(g));
	vec2 f = fract(g);
	vec4 here = texelFetch(cells, c, 0);
	if (c.x < 0 || c.y < 0 || c.x >= grid_size.x || c.y >= grid_size.y || max(here.r, max(here.g, here.b)) < 0.5) discard;
	float strength = mix(0.45, 1.0, emphasis);
	vec3 color = zone_color.rgb;
	float alpha = 0.0;
	if (here.r > 0.5) {
		float edge = edge_distance(c, f, 0);
		float aa = max(fwidth(edge), 0.002);
		float border = 1.0 - smoothstep(border_width - aa, border_width + aa, edge);
		float hatch = stripes(map_position, 1.0);
		alpha = mix(0.06 + hatch * 0.12, 0.8, border) * strength;
	}
	if (here.g > 0.5) {
		float edge = edge_distance(c, f, 1);
		float aa = max(fwidth(edge), 0.002);
		float border = 1.0 - smoothstep(border_width - aa, border_width + aa, edge);
		color = mix(color, add_color.rgb, 0.8);
		alpha = max(alpha, mix(0.22 + stripes(map_position, 1.0) * 0.18, 0.95, border));
	}
	if (here.b > 0.5) {
		float edge = edge_distance(c, f, 2);
		float aa = max(fwidth(edge), 0.002);
		float border = 1.0 - smoothstep(border_width - aa, border_width + aa, edge);
		float cross_hatch = max(stripes(map_position, 1.0), stripes(map_position, -1.0));
		color = remove_color.rgb;
		alpha = mix(0.15 + cross_hatch * 0.3, 0.95, border);
	}
	ALBEDO = color;
	ALPHA = alpha;
}
