shader_type spatial;
render_mode blend_mix, depth_draw_never;

// Tinted glass with a grazing reflection and a soft strip of sky across the dome.
void fragment() {
	float edge = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.4);
	vec3 reflected = reflect(-VIEW, NORMAL);
	float sky = smoothstep(0.72, 0.94, reflected.y);
	ALBEDO = vec3(0.018, 0.051, 0.068);
	ROUGHNESS = 0.095;
	SPECULAR = 0.7;
	EMISSION = vec3(0.45, 0.68, 0.79) * (0.52 * sky + 0.23 * edge);
	ALPHA = 0.16 + 0.45 * edge + 0.24 * sky;
}
