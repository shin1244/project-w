shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
// 굴뚝 연기(maps/WorksDistrict.gd). 판 하나를 연기가 흐르는 축에 맞춰 카메라 쪽으로 돌리고, 그 안에서 뭉게뭉게한
// 덩이 아홉이 굴뚝에서 나와 바람을 따라 부풀며 옅어진다. 유닛 배기(visuals/WalkerExhaust.gdshader)와 같은 방식이다.
#include "res://maps/materials/Works.gdshaderinc"

uniform vec4 thick : source_color = vec4(0.13, 0.125, 0.12, 1.0);
uniform vec4 thin : source_color = vec4(0.29, 0.27, 0.245, 1.0);
uniform vec4 lit : source_color = vec4(0.38, 0.345, 0.30, 1.0);

const float LEAD = 0.08; // 굴뚝 앞에 남기는 여백
const int PUFFS = 9;

varying flat vec2 look; // 위상, 진하기
varying flat vec2 size; // 길이, 폭
varying flat vec2 up;   // 판 위에서 본 화면 위쪽

void vertex() {
	vec3 axis = MODEL_MATRIX[0].xyz;
	size = vec2(length(axis), length(MODEL_MATRIX[1].xyz));
	vec3 view = normalize(INV_VIEW_MATRIX[2].xyz);
	vec3 across = normalize(cross(view, axis));
	vec3 at = MODEL_MATRIX[3].xyz + axis * (UV.x - LEAD) + across * (0.5 - UV.y) * size.y;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(at, 1.0);
	look = INSTANCE_CUSTOM.xy;
	vec3 screen_up = INV_VIEW_MATRIX[1].xyz;
	up = normalize(vec2(dot(screen_up, axis) / size.x, -dot(screen_up, across)));
}

void fragment() {
	vec2 p = vec2((UV.x - LEAD) * size.x, (UV.y - 0.5) * size.y);
	float cover = 0.0;
	vec3 color = vec3(0.0);
	float clock = TIME * 0.33 + look.x;
	for (int i = PUFFS - 1; i >= 0; i--) {
		// 먼저 나온 덩이부터 그려 새 연기가 위에 겹친다.
		float t = (float(i) + fract(clock)) / float(PUFFS);
		float seed = (floor(clock) - float(i)) * 7.0;
		float radius = mix(0.05, 0.17, pow(t, 0.8)) * size.x;
		vec2 middle = vec2(t * (0.92 - LEAD) * size.x, (works_hash(vec2(seed, look.x)) - 0.5) * 0.24 * t * size.y);
		vec2 local = (p - middle) / radius;
		float billow = works_noise(local * 1.7 + seed) * 0.62 + works_noise(local * 3.9 - seed) * 0.38;
		float puff = 1.0 - smoothstep(0.62, 1.0, length(local) + (0.5 - billow) * 0.75);
		float alpha = puff * smoothstep(0.0, 0.06, t) * (1.0 - smoothstep(0.45, 1.0, t)) * 0.85;
		float light = smoothstep(-0.5, 0.9, dot(local, up) + (billow - 0.5) * 1.1);
		vec3 tone = mix(mix(thick.rgb, thin.rgb, t), lit.rgb, light * 0.6);
		color = mix(color, tone, alpha / max(1.0 - (1.0 - cover) * (1.0 - alpha), 0.001));
		cover = 1.0 - (1.0 - cover) * (1.0 - alpha);
	}
	ALBEDO = color;
	ALPHA = cover * look.y;
}
