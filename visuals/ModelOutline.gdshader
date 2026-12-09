// 모델을 화면 기준 일정한 두께로 한 번 더 그려 뒤쪽 면만 남기는 테두리입니다(ModelOutline.cs).
// 두께는 픽셀 단위라 카메라를 당기거나 밀어도 같게 보입니다.
// 블록 그래픽(visuals/BlockVoxelizer.cs)의 메시는 CUSTOM0에 꼭짓점마다 부드럽게 한 법선을 담습니다. 블록 면의
// 법선을 그대로 쓰면 계단마다 테두리가 갈라져 줄무늬가 되므로 그 법선으로 밀어냅니다. 다른 메시는 CUSTOM0이 0입니다.
shader_type spatial;
render_mode unshaded, cull_front, depth_draw_opaque, shadows_disabled;

uniform vec4 outline_color : source_color = vec4(0.11, 0.10, 0.10, 1.0);
uniform float width_pixels = 2.0;
// Set per model for a moment when it takes damage (HitReaction.cs): the outline turns hot white and thickens.
instance uniform float hit_flash = 0.0;
const vec3 FLASH_COLOR = vec3(1.0, 0.93, 0.78);

void vertex() {
	vec4 clip = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	vec3 outward = dot(CUSTOM0.xyz, CUSTOM0.xyz) > 0.25 ? CUSTOM0.xyz : NORMAL;
	vec3 view_normal = mat3(MODELVIEW_MATRIX) * outward;
	vec2 direction = (PROJECTION_MATRIX * vec4(view_normal, 0.0)).xy;
	if (length(direction) > 0.0001) direction = normalize(direction);
	clip.xy += direction / VIEWPORT_SIZE * width_pixels * (1.0 + hit_flash * 1.5) * 2.0 * clip.w;
	POSITION = clip;
}

void fragment() {
	ALBEDO = mix(outline_color.rgb, FLASH_COLOR, hit_flash);
}
