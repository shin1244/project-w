shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;
// 성벽 밖 야적장 바닥(maps/WorksDistrict.gd). 석탄재와 다진 흙 위에 짐수레 길, 콘크리트 마당, 기름 웅덩이가 있고
// 멀어질수록 석탄 연무에 잠긴다. 경기장 바닥과 헷갈리지 않게 더 어둡고 무늬도 흐리게 둔다.
#include "res://maps/materials/Works.gdshaderinc"

uniform sampler2D outline : filter_linear, repeat_enable; // 각도별 [윤곽선 반지름, 바깥 방향과의 기울기]
uniform float road = 14.4;
uniform vec2 haze_range = vec2(24.0, 62.0);
uniform vec4 cinder : source_color = vec4(0.261, 0.254, 0.248, 1.0);
uniform vec4 earth : source_color = vec4(0.296, 0.274, 0.251, 1.0);
uniform vec4 slab : source_color = vec4(0.326, 0.322, 0.318, 1.0);
uniform vec4 coal : source_color = vec4(0.150, 0.146, 0.146, 1.0);

varying vec2 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	vec2 p = world;
	float turn = atan(p.y, p.x) / TAU;
	vec2 rim = textureLod(outline, vec2(turn + 0.5 / 256.0, 0.5), 0.0).rg;
	float d = (length(p) - rim.x) * rim.y;
	float broad = works_noise(p * 0.07);
	float patches = works_noise(p * 0.23 + 11.0);
	float grain = works_noise(p * 1.4) * 0.6 + works_noise(p * 4.3 + 5.0) * 0.4;

	vec3 color = mix(cinder.rgb, earth.rgb, smoothstep(0.35, 0.75, broad * 0.6 + patches * 0.4));
	color *= 0.84 + grain * 0.3;
	// 짐수레 길: 양쪽 바퀴 자국 사이로 다져진 흙.
	float lane = abs(d - road - (works_noise(p * 0.12) - 0.5) * 0.8);
	float track = 1.0 - smoothstep(1.5, 2.1, lane);
	color = mix(color, earth.rgb * (0.95 + grain * 0.16), track * 0.8);
	color *= 1.0 - 0.3 * track * (1.0 - smoothstep(0.1, 0.32, abs(lane - 0.75)));
	// 공장 앞 콘크리트 마당. 큰 판의 이음매만 보인다.
	float apron = smoothstep(road + 1.8, road + 2.6, d) * smoothstep(0.42, 0.5, works_noise(p * 0.055 + 31.0));
	vec2 plate = p / 4.0;
	vec2 seam = abs(fract(plate) - 0.5);
	float gap = smoothstep(0.478, 0.49, max(seam.x, seam.y));
	vec3 concrete = slab.rgb * (0.82 + works_hash(floor(plate)) * 0.18 + grain * 0.1) * (1.0 - gap * 0.4);
	color = mix(color, concrete, apron * 0.8);
	// 석탄 가루와 기름. 옹벽 밑과 철로 사이에 짙게 쌓인다.
	float dust = smoothstep(0.52, 0.78, patches * 0.7 + grain * 0.3 + 0.24 * (1.0 - smoothstep(1.0, 12.5, d)));
	color = mix(color, coal.rgb, dust * 0.62);
	float puddle = smoothstep(0.71, 0.75, works_noise(p * 0.31 + 57.0)) * (1.0 - apron * 0.6);
	color = mix(color, coal.rgb * 0.8, puddle * 0.75);

	float haze = smoothstep(haze_range.x, haze_range.y, d + (works_noise(p * 0.05 - TIME * 0.02) - 0.5) * 16.0);
	ALBEDO = color * (1.0 - haze);
	EMISSION = WORKS_SMOG * haze;
	ROUGHNESS = mix(0.95, 0.55, puddle * (1.0 - haze));
	SPECULAR = mix(0.1, 0.4, puddle) * (1.0 - haze);
}
