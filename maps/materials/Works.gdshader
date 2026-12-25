shader_type spatial;
// 제철소 부품(maps/WorksKit.gd). 성벽 위와 길가, 바깥 구역이 함께 쓴다.
// 부품마다 INSTANCE_CUSTOM.x에 바깥 연무에 잠기는 정도, y에 밝기 차이를 담는다.
#include "res://maps/materials/Works.gdshaderinc"

varying vec3 world;
varying flat vec2 instance_look;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	instance_look = INSTANCE_CUSTOM.xy;
}

void fragment() {
	WorksSurface s = works_surface(COLOR);
	// 비 자국과 그을음. 큰 얼룩만 남겨 경기 줌에서 자글거리지 않게 한다.
	float grime = works_noise(world.xz * 0.45 + world.y * 0.3) * 0.6 + works_noise(world.zy * 0.8 + world.x * 0.7) * 0.4;
	s.albedo *= (0.84 + 0.26 * grime) * (1.0 + instance_look.y * 0.12);
	float haze = instance_look.x;
	ALBEDO = s.albedo * (1.0 - haze);
	EMISSION = mix(s.emission, WORKS_SMOG, haze);
	METALLIC = s.metallic * (1.0 - haze);
	ROUGHNESS = s.roughness;
	SPECULAR = 0.4 * (1.0 - haze);
}
