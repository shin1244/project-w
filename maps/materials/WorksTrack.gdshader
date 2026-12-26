shader_type spatial;
// 바깥 야적장 철로(maps/WorksDistrict.gd). UV.x는 철로를 따라간 길이, UV.y는 중심에서 잰 거리다.
#include "res://maps/materials/Works.gdshaderinc"

const float GAUGE = 1.0;
const float SLEEPER_STEP = 0.8;

void fragment() {
	float side = abs(UV.y);
	float grain = works_noise(UV * 3.1);
	vec3 color = vec3(0.075, 0.068, 0.06) * (0.8 + grain * 0.5);
	float phase = abs(fract(UV.x / SLEEPER_STEP) - 0.5) * SLEEPER_STEP;
	float blur = fwidth(UV.x) + 0.01;
	float sleeper = (1.0 - smoothstep(0.13 - blur, 0.13 + blur, phase)) * (1.0 - smoothstep(0.92, 0.96, side));
	color = mix(color, vec3(0.032, 0.024, 0.019) * (0.8 + works_hash(vec2(floor(UV.x / SLEEPER_STEP), 3.0)) * 0.6), sleeper);
	float edge = fwidth(UV.y);
	float rail = 1.0 - smoothstep(0.05, 0.05 + edge, abs(side - GAUGE * 0.5));
	color = mix(color, vec3(0.3, 0.27, 0.24), rail);
	ALBEDO = color;
	METALLIC = rail * 0.4;
	ROUGHNESS = mix(0.95, 0.55, rail);
	SPECULAR = 0.2;
	ALPHA = 1.0 - smoothstep(1.2, 1.5, side + (grain - 0.5) * 0.3);
}
