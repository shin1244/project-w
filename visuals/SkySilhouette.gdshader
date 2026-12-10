shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled;

// Far-off islands and airships around the arena (visuals/SkyBackdrop.cs): flat, hazy shapes with
// only a hint of sunlit faces, so they read as distance and never as something to click. Each
// instance sets how deep in the haze it sits.

uniform vec4 haze_color : source_color = vec4(0.8, 0.83, 0.88, 1.0);
uniform vec3 sun = vec3(-0.6, 0.7, -0.35);
// Matches CloudSea.brightness so far islands sit in the same dimmed sky.
uniform float brightness : hint_range(0.0, 2.0) = 0.5;
instance uniform vec4 body_color : source_color = vec4(0.55, 0.50, 0.50, 1.0);
instance uniform float haze : hint_range(0.0, 1.0) = 0.5;

varying vec3 world_normal;

void vertex() {
	world_normal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
}

void fragment() {
	float light = clamp(dot(normalize(world_normal), normalize(sun)), 0.0, 1.0);
	vec3 colour = body_color.rgb * (0.7 + light * 0.45);
	ALBEDO = mix(colour, haze_color.rgb, haze) * brightness;
}
