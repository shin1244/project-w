// Block graphics ground (visuals/BlockGround.cs, docs/art-direction.md#블록-그래픽): the terrain keeps its
// flat mesh and shows one colour per tile from a small nearest-filtered texture, with a faint seam
// between tiles so each reads as its own block. The seam fades when tiles get too small to show it.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D tiles : source_color, filter_nearest, repeat_disable;
uniform vec2 map_origin;
uniform vec2 map_size;
uniform sampler2D felled_mask : hint_default_black, filter_linear, repeat_disable;
uniform float tile_size = 0.25;
uniform float seam = 0.07;

varying vec2 map_position;

void vertex() {
	map_position = VERTEX.xz;
}

void fragment() {
	vec2 cell = (map_position - map_origin) / tile_size;
	vec3 color = texelFetch(tiles, ivec2(floor(cell)), 0).rgb;
	vec2 f = fract(cell);
	float edge = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
	float footprint = max(fwidth(cell.x), fwidth(cell.y));
	float line = 1.0 - smoothstep(0.0, max(footprint, 0.05), edge);
	color *= 1.0 - seam * line * (1.0 - smoothstep(0.12, 0.35, footprint));
	float cut = texture(felled_mask, (floor(cell) + 0.5) * tile_size / map_size).r;
	ALBEDO = mix(color, vec3(0.28, 0.224, 0.16) * (0.72 + color.g), smoothstep(0.06, 0.6, cut));
	ROUGHNESS = 0.95;
}
