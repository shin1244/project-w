shader_type spatial;
render_mode diffuse_burley;
// 성벽: 그을린 벽돌 밑단 위에 리벳 철판을 두르고, 윗면은 철제 갑판이다. 몇 장은 이가 빠진 상아색 법랑판이다.
#include "res://maps/materials/Works.gdshaderinc"

uniform vec4 plate : source_color = vec4(0.40, 0.40, 0.40, 1.0);
uniform vec4 enamel : source_color = vec4(0.68, 0.645, 0.565, 1.0);
uniform vec4 rust : source_color = vec4(0.385, 0.270, 0.210, 1.0);
uniform vec4 brick_dark : source_color = vec4(0.300, 0.225, 0.190, 1.0);
uniform vec4 brick_light : source_color = vec4(0.410, 0.295, 0.240, 1.0);
uniform vec4 deck : source_color = vec4(0.385, 0.385, 0.385, 1.0);
uniform float age : hint_range(0.0, 1.0) = 0.0; // 1이면 녹이 짙고 법랑이 거의 벗겨졌다.

const float WALL_TOP = 2.4;  // TerrainBuilder.build_walls의 벽 몸체 높이(갓 아래)
const float SILL = 0.86;     // 벽돌과 철판이 만나는 높이(wall_fittings의 가로보)
const vec2 BRICK = vec2(0.8, 0.29);
const float PLATE = 2.0;

varying vec3 at;
varying vec3 facing;

float detail_visibility(vec2 p) {
	return 1.0 - smoothstep(0.32, 1.0, max(length(dFdx(p)), length(dFdy(p))));
}

// 판 가장자리를 따라 박힌 리벳. local은 판 가운데에서 잰 자리, half는 판의 절반 크기다.
float rivets(vec2 local, vec2 half_size, float step_length) {
	vec2 inset = half_size - 0.12;
	vec2 line = abs(local);
	vec2 along = abs(fract(local / step_length + 0.5) - 0.5) * step_length;
	float d = min(length(vec2(along.x, line.y - inset.y)), length(vec2(along.y, line.x - inset.x)));
	return (1.0 - smoothstep(0.035, 0.06, d)) * detail_visibility(local / 0.1);
}

void vertex() {
	at = VERTEX;
	facing = NORMAL;
}

void fragment() {
	vec3 p = at;
	bool top = abs(facing.y) > 0.5;
	float along = abs(facing.x) > 0.5 ? p.z : p.x;
	float grain = works_noise((top ? p.xz : vec2(along, p.y)) * 6.0 + vec2(3.0, 17.0));
	float broad = works_noise(p.xz * 0.33 + 5.0);
	vec3 color;
	float metallic = 0.25;
	float roughness = 0.68;

	if (top || p.y >= WALL_TOP - 0.01) {
		// 갑판: 한 칸짜리 철판을 이어 깔고 가장자리를 리벳으로 물렸다.
		vec2 cell = top ? p.xz : vec2(along, 0.5);
		vec2 id = floor(cell);
		vec2 local = fract(cell) - 0.5;
		float border = max(abs(local.x), abs(local.y));
		float aa = max(fwidth(border), 0.004);
		float seam = smoothstep(0.468 - aa, 0.48 + aa, border);
		color = deck.rgb * (0.82 + works_hash(id) * 0.24 + grain * 0.08);
		float worn = smoothstep(0.6 - age * 0.2, 0.84, works_noise(p.xz * 0.55) * 0.6 + broad * 0.25 + works_hash(id + 7.0) * 0.15);
		color = mix(color, rust.rgb * (0.85 + grain * 0.2), worn * 0.7);
		color *= 1.0 - seam * 0.42;
		color = mix(color, color * 1.5, rivets(local, vec2(0.5), 0.38) * float(top) * 0.7);
	} else if (p.y < SILL) {
		vec2 uv = vec2(along, p.y) / BRICK;
		uv.x += mod(floor(uv.y), 2.0) * 0.5;
		vec2 edge = (0.5 - abs(fract(uv) - 0.5)) * BRICK;
		float joint = (1.0 - smoothstep(0.012, 0.03, min(edge.x, edge.y))) * detail_visibility(uv);
		color = mix(brick_dark.rgb, brick_light.rgb, works_hash(floor(uv)) * 0.7 + broad * 0.3);
		color *= (1.0 - joint * 0.3) * (0.6 + 0.4 * smoothstep(0.0, 0.5, p.y)) * (0.92 + grain * 0.16);
		metallic = 0.0;
		roughness = 0.92;
	} else {
		vec2 middle = vec2((floor(along / PLATE) + 0.5) * PLATE, (SILL + WALL_TOP) * 0.5);
		vec2 half_size = vec2(PLATE, WALL_TOP - SILL) * 0.5;
		vec2 local = vec2(along, p.y) - middle;
		float id = works_hash(vec2(floor(along / PLATE), floor((abs(facing.x) > 0.5 ? p.x : p.z) + 0.5) + facing.x + 2.0 * facing.z));
		// 법랑은 판의 가장자리와 아래쪽부터 이가 빠져 녹이 드러나고, 가운데는 온전하게 남는다.
		vec2 rim = abs(local) / half_size;
		float wear = 0.6 * pow(max(rim.x, rim.y), 3.0) + 0.16 * (0.5 - local.y / half_size.y * 0.5) + 0.22 * age
			+ 0.34 * works_noise(vec2(along, p.y) * 3.1) + 0.2 * works_noise(vec2(along, p.y) * 8.0 + 9.0);
		float glazed = step(0.62 + age * 0.22, id);
		float chipped = smoothstep(0.7, 0.74, wear);
		color = mix(plate.rgb * (0.82 + id * 0.26), rust.rgb, smoothstep(0.45, 0.85, broad * 0.6 + grain * 0.25 + age * 0.28));
		// 벗겨진 가장자리에는 녹 테가 돌고, 그 아래로 녹물이 흐른다.
		float bleed = smoothstep(0.62, 0.86, works_noise(vec2(along * 5.0, p.y * 0.5) + 23.0)) * (1.0 - smoothstep(SILL, WALL_TOP, p.y));
		vec3 coat = mix(enamel.rgb, rust.rgb, max(smoothstep(0.6, 0.7, wear) * 0.75, bleed * 0.45));
		glazed *= 1.0 - chipped;
		color = mix(color, coat, glazed);
		float streak = smoothstep(0.55, 0.85, works_noise(vec2(along * 3.1, p.y * 0.35))) * smoothstep(SILL, WALL_TOP, p.y);
		color = mix(color, vec3(0.03, 0.027, 0.025), streak * (0.3 + age * 0.2));
		// 이음매는 한 픽셀보다 가늘어지면 넓게 펴고 옅게 한다.
		float aa = fwidth(along);
		color *= 1.0 - 0.45 * min(1.0, 0.055 / max(aa, 0.055)) * (1.0 - smoothstep(0.015, 0.04 + aa, half_size.x - abs(local.x)));
		color = mix(color, color * 1.45, rivets(local, half_size, 0.4) * 0.6);
		color *= 0.94 + grain * 0.1;
		metallic = mix(0.3, 0.05, glazed);
		roughness = mix(0.66, 0.58, glazed);
	}
	ALBEDO = color;
	METALLIC = metallic;
	ROUGHNESS = roughness;
	SPECULAR = 0.3;
}
