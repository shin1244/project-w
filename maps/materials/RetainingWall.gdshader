shader_type spatial;
render_mode cull_disabled, diffuse_burley;
// 경기장을 받치는 옹벽(TerrainBuilder.build_terrain의 옆면). 위는 녹슨 널말뚝 철판과 가로 띠장, 아래는 그을린 벽돌이다.
#include "res://maps/materials/Works.gdshaderinc"

const float BRICK_TOP = -8.6;   // 이 높이까지 벽돌
const float BOTTOM = -15.5;     // WorksDistrict.GROUND
const vec2 BRICK = vec2(1.6, 0.7);

uniform vec4 plate : source_color = vec4(0.270, 0.268, 0.268, 1.0);
uniform vec4 rust : source_color = vec4(0.360, 0.255, 0.200, 1.0);
uniform vec4 brick_dark : source_color = vec4(0.250, 0.190, 0.160, 1.0);
uniform vec4 brick_light : source_color = vec4(0.370, 0.265, 0.212, 1.0);
uniform vec4 waler : source_color = vec4(0.17, 0.17, 0.175, 1.0);

varying vec3 at;
varying vec3 facing;

void vertex() {
	at = VERTEX;
	facing = NORMAL;
}

void fragment() {
	float along = abs(facing.x) > 0.5 ? at.z : at.x;
	float y = at.y;
	float grain = works_noise(vec2(along, y) * 2.4 + at.zx * 0.3);
	float stain = works_noise(vec2((at.x + at.z) * 0.9, y * 0.12));
	float broad = works_noise(at.xz * 0.16 + y * 0.08);
	// 널말뚝: 한 칸 너비 판마다 골이 지고, 물 자국을 따라 녹이 흐른다.
	float pile = works_hash(floor(vec2(at.x + 0.01, at.z + 0.01)));
	float groove = smoothstep(0.38, 0.5, abs(fract(along) - 0.5));
	vec3 steel = mix(plate.rgb, rust.rgb, smoothstep(0.38, 0.75, stain * 0.6 + broad * 0.4 + pile * 0.12));
	steel *= (0.86 + pile * 0.2) * (1.0 - groove * 0.45);
	// 벽돌: 큼직한 반장 엇갈림 쌓기.
	vec2 course = vec2(along, y) / BRICK;
	course.x += mod(floor(course.y), 2.0) * 0.5;
	vec2 edge = (0.5 - abs(fract(course) - 0.5)) * BRICK;
	float fade = 1.0 - smoothstep(0.2, 0.7, fwidth(y) / BRICK.y * 2.0);
	float joint = (1.0 - smoothstep(0.03, 0.08, min(edge.x, edge.y))) * fade;
	vec3 brick = mix(brick_dark.rgb, brick_light.rgb, works_hash(floor(course)) * 0.7 + broad * 0.3) * (1.0 - joint * 0.35);
	bool low = y < BRICK_TOP;
	vec3 color = low ? brick : steel;
	// 가로 띠장과 벽돌 위 갓돌.
	float band = 0.0;
	for (int i = 0; i < 3; i++) {
		float middle = -0.7 - float(i) * 3.6;
		band = max(band, 1.0 - step(0.32, abs(y - middle)));
	}
	float bolt = 1.0 - smoothstep(0.1, 0.13, length(vec2(fract(along / 2.0) - 0.5, 0.0) * 2.0 + vec2(0.0, mod(y + 0.7 + 1.8, 3.6) - 1.8)));
	color = mix(color, waler.rgb * (0.9 + grain * 0.25), band);
	color = mix(color, rust.rgb * 0.8, bolt * band);
	float ledge = 1.0 - step(0.28, abs(y - BRICK_TOP));
	color = mix(color, vec3(0.2, 0.19, 0.175), ledge);
	// 띠장 밑 그늘과 땅 가까이 쌓인 석탄 때.
	float under = (1.0 - smoothstep(0.0, 0.9, mod(-(y + 1.02), 3.6))) * step(y, -1.02) * (low ? 0.0 : 1.0);
	color *= 1.0 - under * 0.4;
	color *= mix(0.5, 1.0, smoothstep(BOTTOM, BOTTOM + 5.0, y + (broad - 0.5) * 3.0));
	color *= 0.86 + grain * 0.24;
	ALBEDO = color;
	METALLIC = low ? 0.0 : 0.25;
	ROUGHNESS = 0.78;
	SPECULAR = 0.25;
}
