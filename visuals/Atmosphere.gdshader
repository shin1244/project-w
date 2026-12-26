shader_type canvas_item;
render_mode unshaded;

// Screen-space smog over the battlefield (art-direction.md "분위기"): coal smog lit by a low sun that
// thickens toward the far (top) edge, slow soot wisps drifting through it, a few ash flakes falling,
// and a soft warm rim. It sits on a canvas layer under the HUD, so panels stay clean. The bottom and the
// middle of the screen, where the fight is read, stay almost untouched.

uniform vec4 haze_color : source_color = vec4(0.60, 0.555, 0.49, 1.0);
uniform float haze_strength : hint_range(0.0, 1.0) = 0.34;
// Fraction of the screen height, from the top, that the haze reaches.
uniform float haze_reach : hint_range(0.05, 1.0) = 0.6;
uniform vec4 smoke_color : source_color = vec4(0.36, 0.335, 0.31, 1.0);
uniform float smoke_strength : hint_range(0.0, 1.0) = 0.18;
uniform vec4 ash_color : source_color = vec4(0.62, 0.60, 0.57, 1.0);
uniform float ash_density : hint_range(0.0, 1.0) = 0.16;
uniform float ash_alpha : hint_range(0.0, 1.0) = 0.75;
uniform vec4 rim_color : source_color = vec4(0.30, 0.23, 0.15, 1.0);
uniform float vignette_strength : hint_range(0.0, 1.0) = 0.16;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
		mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 4; i++) {
		v += a * noise(p);
		p *= 2.03;
		a *= 0.5;
	}
	return v;
}

// One ash flake per grid cell (when the cell rolls under the density), falling and swaying.
float ash(vec2 uv, float aspect, float cell_size, float speed, float seed) {
	vec2 p = vec2(uv.x * aspect, uv.y) / cell_size;
	p.y -= TIME * speed / cell_size;
	p.x += sin(TIME * 0.4 + seed) * 0.3;
	vec2 cell = floor(p);
	if (hash(cell + seed) > ash_density)
		return 0.0;
	vec2 centre = vec2(hash(cell + seed + 3.1), hash(cell + seed + 7.7)) * 0.7 + 0.15;
	centre.x += sin(TIME * 1.3 + hash(cell) * 6.28) * 0.12;
	float radius = mix(0.03, 0.07, hash(cell + 11.0));
	return smoothstep(radius, radius * 0.4, length(fract(p) - centre));
}

void fragment() {
	vec2 uv = SCREEN_UV;
	float aspect = SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;

	// Haze: strongest at the top edge, gone by haze_reach.
	float far = clamp(1.0 - uv.y / haze_reach, 0.0, 1.0);
	float haze = far * far * haze_strength;

	// Smoke wisps drift sideways with the wind and lean on the haze, plus a thin trace everywhere.
	vec2 sp = vec2(uv.x * aspect, uv.y) * 2.2 + vec2(TIME * 0.025, TIME * 0.008);
	float wisps = smoothstep(0.48, 0.82, fbm(sp + fbm(sp * 0.7 - TIME * 0.01)));
	float smoke = wisps * smoke_strength * (0.25 + 0.75 * far);

	vec3 colour = haze_color.rgb;
	float alpha = haze;
	colour = mix(colour, smoke_color.rgb, smoke / max(alpha + smoke, 0.001));
	alpha = 1.0 - (1.0 - alpha) * (1.0 - smoke);

	// Soft warm rim, like an old photograph's edge rather than night.
	vec2 c = (uv - 0.5) * vec2(1.0, 1.15);
	float rim = smoothstep(0.42, 0.80, length(c)) * vignette_strength;
	colour = mix(colour, rim_color.rgb, rim / max(alpha + rim, 0.001));
	alpha = 1.0 - (1.0 - alpha) * (1.0 - rim);

	// Ash: two layers at different sizes and speeds.
	float flakes = max(ash(uv, aspect, 0.06, 0.020, 0.0), ash(uv, aspect, 0.035, 0.012, 17.0) * 0.7);
	colour = mix(colour, ash_color.rgb, flakes * ash_alpha / max(alpha + flakes * ash_alpha, 0.001));
	alpha = 1.0 - (1.0 - alpha) * (1.0 - flakes * ash_alpha);

	COLOR = vec4(colour, alpha);
}
