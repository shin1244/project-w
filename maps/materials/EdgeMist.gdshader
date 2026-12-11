// Drifting mist that hugs the island rim (maps/TerrainBuilder.gd build_underside). UV.y runs from
// the band's inner edge (0) to its outer edge (1) and only fades the band; the wisps themselves come
// from noise over the ground plane, so they stay round puffs wherever the band is wide. They drift
// slowly with the wind. Like the cloud sea, the lit tops are pushed past 1 so the tone mapper keeps
// them as bright as clouds, and thin edges fall to a grey shade so each wisp reads as a puff.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec4 mist_color : source_color = vec4(1.0, 0.95, 0.84, 1.0);
uniform vec4 shade_color : source_color = vec4(0.72, 0.68, 0.68, 1.0);
uniform float energy = 1.05;
uniform float strength : hint_range(0.0, 1.0) = 0.5;
uniform float seed = 0.0;
uniform float puff_size = 7.0; // World units per noise cell.
uniform vec2 wind = vec2(0.35, 0.12); // World units per second.

varying vec2 world_xz;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash(i), b = hash(i + vec2(1.0, 0.0)), c = hash(i + vec2(0.0, 1.0)), d = hash(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

void vertex() {
	world_xz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	vec2 p = (world_xz - wind * TIME) / puff_size + vec2(seed * 17.0, seed * 31.0);
	float n = noise(p) * 0.65 + noise(p * 2.3 + 4.1) * 0.25 + noise(p * 5.1 - 2.7) * 0.1;
	float wisps = smoothstep(0.36, 0.8, n);
	float band = smoothstep(0.0, 0.25, UV.y) * (1.0 - smoothstep(0.45, 1.0, UV.y));
	ALBEDO = mix(shade_color.rgb, mist_color.rgb, smoothstep(0.0, 0.6, wisps)) * energy;
	ALPHA = wisps * band * strength;
}
