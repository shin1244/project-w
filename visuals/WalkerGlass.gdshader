shader_type spatial;
render_mode blend_mix, depth_draw_never;

// Cool sky and a raking reflection across the flat panes leave the pilot visible.
void fragment() {
	float grazing = pow(1.0 - max(dot(NORMAL, VIEW), 0.0), 2.0);
	float streak = abs(fract((UV.x - UV.y * 0.54) * 1.4 + NORMAL.x * 0.4) - 0.5);
	float light = 1.0 - smoothstep(0.018, 0.105, streak);
	ALBEDO = vec3(0.045, 0.125, 0.16);
	EMISSION = vec3(0.32, 0.53, 0.65) * (0.42 + 0.30 * grazing + 0.45 * light);
	ROUGHNESS = 0.13;
	SPECULAR = 0.62;
	ALPHA = 0.28 + 0.24 * grazing + 0.17 * light;
}
