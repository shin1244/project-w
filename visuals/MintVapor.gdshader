shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform float phase;
void vertex() {
	vec3 pos = MODELVIEW_MATRIX[3].xyz;
	float side = sign((VIEW_MATRIX * vec4(MODEL_MATRIX[0].xyz,0.)).x) * (phase > 0. ? 1. : -1.);
	vec2 p = VERTEX.xy;
	p.x += p.y * side * .48;
	POSITION = PROJECTION_MATRIX * vec4(pos + vec3(p * length(MODEL_MATRIX[0].xyz),0.),1.);
}
void fragment() {
	float density = 0.;
	for(int i=0; i<6; i++){
		float t = fract(TIME*.62+float(i)/6.+phase);
		vec2 center = vec2(.5+.086*t*sin(9.*t+phase),.925-.73*t);
		float d = length(UV-center)/(.068+.27*t);
		density += (1.-smoothstep(.04,1.,d))*(1.-t)*smoothstep(.0,.16,t);
	}
	ALBEDO = vec3(.38,1.,.68);
	ALPHA = min(.55,density*.61);
}
