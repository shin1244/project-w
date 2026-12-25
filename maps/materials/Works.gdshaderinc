// 제철소 배경 셰이더들이 함께 쓰는 재료와 연무.
// WorksKit.glb(tools/models/build_works_kit.py)의 꼭짓점 색은 rgb가 sRGB 색, a가 마감 종류다.
// 유닛 모델과 같은 규칙을 쓴다: 빛나는 곳은 불과 등뿐이고, 금속도 블록 그래픽에서 번쩍이지 않게
// 거칠기 0.55 이상, 금속성 0.5 이하로 둔다(visuals/BlockLook.cs의 Matte와 같은 한계).
const float WORKS_LIT = 0.2;      // a가 이보다 작으면 불빛
const float WORKS_POLISHED = 0.5; // 황동·구리·연마한 강철
const float WORKS_CAST = 0.7;     // 주철
const float WORKS_PAINT = 0.9;    // 칠한 철판·법랑·녹
// 석탄 연무 색(선형). Main.tscn 환경의 fog_light_color와 맞춘다.
const vec3 WORKS_SMOG = vec3(0.122, 0.111, 0.097);

struct WorksSurface {
	vec3 albedo;
	vec3 emission;
	float metallic;
	float roughness;
};

float works_hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float works_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(works_hash(i), works_hash(i + vec2(1.0, 0.0)), u.x),
		mix(works_hash(i + vec2(0.0, 1.0)), works_hash(i + vec2(1.0)), u.x), u.y);
}

WorksSurface works_surface(vec4 vertex_color) {
	WorksSurface s;
	s.albedo = pow(vertex_color.rgb, vec3(2.2));
	s.emission = vec3(0.0);
	float kind = vertex_color.a;
	if (kind < WORKS_LIT) {
		s.emission = s.albedo * 1.3;
		s.metallic = 0.0;
		s.roughness = 1.0;
		return s;
	}
	s.metallic = kind < WORKS_POLISHED ? 0.5 : kind < WORKS_CAST ? 0.4 : kind < WORKS_PAINT ? 0.15 : 0.0;
	s.roughness = kind < WORKS_POLISHED ? 0.55 : kind < WORKS_CAST ? 0.62 : kind < WORKS_PAINT ? 0.68 : 0.92;
	return s;
}
