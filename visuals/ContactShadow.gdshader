// The soft ground shadow around a building's base (visuals/ContactShadow.cs). Darkest along the
// walls and fading out over spread, with rounded corners so the band does not read as a mat.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;

uniform bool round_base = false;
uniform vec2 half_size = vec2(1.0);
uniform float corner = 0.2;
uniform float spread = 0.75;
uniform float strength : hint_range(0.0, 1.0) = 0.72;
uniform vec4 shadow_color : source_color = vec4(0.04, 0.035, 0.04, 1.0);

varying vec2 local;

void vertex() {
	local = VERTEX.xz;
}

void fragment() {
	vec2 q = abs(local) - half_size + vec2(corner);
	float outside = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - corner;
	float shade = 1.0 - smoothstep(-0.1, spread, outside);
	ALBEDO = shadow_color.rgb;
	// Units use a normalized radius and fade before reaching the next unit's feet.
	ALPHA = strength * (round_base ? 1.0 - smoothstep(0.12, 1.0, length(local)) : shade * shade);
}
