shader_type spatial;
render_mode unshaded, fog_disabled, cull_disabled, depth_test_disabled, depth_draw_never, shadows_disabled;

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
uniform sampler2D visibility_mask : filter_linear, repeat_disable;
uniform sampler2D explored_mask : filter_linear, repeat_disable;
uniform sampler2D arena_mask : filter_linear, repeat_disable;
uniform vec2 map_origin;
uniform vec2 map_extent;
uniform float darkness : hint_range(0.0, 1.0) = 0.74;
uniform float explored_darkness : hint_range(0.0, 1.0) = 0.42;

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
    // 안개는 전장에만 덮습니다. 옹벽을 타고 내려가며 옅어져, 아래 제철소 마당(maps/WorksDistrict.gd)은 그대로 보입니다.
    // 마스크 밖은 가장자리 칸의 값이 늘어나므로 맵 안에서만 읽습니다.
    float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
    float arena = inside * texture(arena_mask, uv).r * smoothstep(-14.0, -3.0, position.y);
    float visible = texture(visibility_mask, uv).r;
    float explored = texture(explored_mask, uv).r;
    // 검은 void가 아니라 그을음·연무가 앉은 어둠으로 덮습니다(아트 디렉션: 밝은 겉면 아래의 대비).
    ALBEDO = vec3(0.030, 0.026, 0.022);
    // 탐험한 지형은 옅은 안개로 남고, 미탐험 지역만 짙게 덮습니다.
    // 적 유닛 자체의 숨김은 서버 HIDE가 담당하므로 탐험 지형이 유닛을 보여주지 않습니다.
    float fog = mix(darkness, explored_darkness, explored);
    ALPHA = (1.0 - smoothstep(0.0, 1.0, visible)) * fog * arena;
}
