shader_type spatial;
render_mode unshaded, fog_disabled, cull_disabled, depth_test_disabled, depth_draw_never, shadows_disabled;

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
uniform sampler2D visibility_mask : filter_linear, repeat_disable;
uniform vec2 map_origin;
uniform vec2 map_extent;
uniform float darkness : hint_range(0.0, 1.0) = 0.74;

// Godot 4.3+ reverse-Z: https://docs.godotengine.org/en/stable/tutorials/shaders/advanced_postprocessing.html
void vertex() {
    POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

void fragment() {
    float depth = texture(depth_texture, SCREEN_UV).r;
    #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
    vec3 ndc = vec3(SCREEN_UV, depth) * 2.0 - 1.0;
    #else
    vec3 ndc = vec3(SCREEN_UV * 2.0 - 1.0, depth);
    #endif
    vec4 world = INV_VIEW_MATRIX * INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
    vec3 position = world.xyz / world.w;
    vec2 uv = (position.xz - map_origin) / map_extent;
    float inside = step(0.0, uv.x) * step(0.0, uv.y) * step(uv.x, 1.0) * step(uv.y, 1.0);
    // 안개는 경기장 섬(바닥과 절벽)에만 덮습니다. 그 아래 하늘(visuals/SkyBackdrop.cs)은 밝게 둡니다.
    float island = inside * step(-5.0, position.y);
    float visible = texture(visibility_mask, uv).r;
    // 검은 void가 아니라 그을음·연무가 앉은 어둠으로 덮습니다(아트 디렉션: 밝은 겉면 아래의 대비).
    ALBEDO = vec3(0.030, 0.026, 0.022);
    // 지형과 건물은 어둡게 남깁니다. 적 유닛 자체의 숨김은 서버 HIDE가 담당합니다.
    ALPHA = (1.0 - smoothstep(0.0, 1.0, visible)) * darkness * island;
}
