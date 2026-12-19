shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, shadows_disabled;

// All four contacts share a single ground plane. Lifted limbs lose their shadow.
instance uniform vec3 left_foot;
instance uniform vec3 right_foot;
uniform bool four_feet = false;
instance uniform vec3 claw;
instance uniform vec3 hammer;
varying vec2 point;

void vertex() {
	point = VERTEX.xz;
}

float contact(vec3 anchor, vec2 radius) {
	vec2 p = (point - anchor.xz) / radius;
	return (1.0 - smoothstep(0.0, 0.29, anchor.y)) * exp(-dot(p, p));
}

void fragment() {
	vec2 body = (point - vec2(0.0, 0.31)) / vec2(1.25, 0.84);
	float shade = 0.37 * exp(-dot(body, body));
	vec2 foot = vec2(0.245, 0.35);
	shade += contact(left_foot, foot) + contact(right_foot, foot);
	shade += contact(claw, four_feet ? foot : vec2(0.37)) + contact(hammer, four_feet ? foot : vec2(0.46, 0.86));
	ALBEDO = vec3(0.004, 0.005, 0.006);
	ALPHA = min(0.86, shade);
}
