// 모델을 화면 기준 일정한 두께로 한 번 더 그려 뒤쪽 면만 남기는 테두리입니다(ModelOutline.cs).
// 두께는 픽셀 단위라 카메라를 당기거나 밀어도 같게 보입니다.
shader_type spatial;
render_mode unshaded, cull_front, depth_draw_opaque, shadows_disabled;

uniform vec4 outline_color : source_color = vec4(0.11, 0.10, 0.10, 1.0);
uniform float width_pixels = 2.0;

void vertex() {
	vec4 clip = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	vec3 view_normal = mat3(MODELVIEW_MATRIX) * NORMAL;
	vec2 direction = (PROJECTION_MATRIX * vec4(view_normal, 0.0)).xy;
	if (length(direction) > 0.0001) direction = normalize(direction);
	clip.xy += direction / VIEWPORT_SIZE * width_pixels * 2.0 * clip.w;
	POSITION = clip;
}

void fragment() {
	ALBEDO = outline_color.rgb;
}
