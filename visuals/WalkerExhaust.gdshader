shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

// One camera-facing wisp per stack. Keep the base pinned to the chimney.
void vertex() {
	vec3 center = (MODELVIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float scale = length(MODEL_MATRIX[0].xyz);
	POSITION = PROJECTION_MATRIX * vec4(center + vec3(VERTEX.xy * scale, 0.0), 1.0);
}

void fragment() {
	float density = 0.0;
	for (int i = 0; i < 4; i++) {
		float t = fract(TIME * 0.68 + float(i) * 0.25);
		vec2 p = vec2(0.5 + 0.15 * t + 0.062 * sin(10.0 * t) * t, 0.935 - 0.73 * t);
		float r = length((UV - p) / (0.066 + 0.185 * t));
		density += (1.0 - smoothstep(0.1, 1.0, r)) * (1.0 - t) * smoothstep(0.0, 0.15, t);
	}
	ALBEDO = vec3(0.8, 0.79, 0.71);
	ALPHA = density * 0.38;
}
