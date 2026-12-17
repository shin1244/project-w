shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
void vertex(){
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
}
float random_at(vec2 p){
	return fract(sin(dot(p,vec2(19.15,71.21))) * 17531.672);
}
float smoke(vec2 p){
	vec2 i=floor(p), f=fract(p);
	f=f*f*(3.0-2.0*f);
	return mix(mix(random_at(i),random_at(i+vec2(1,0)),f.x),
		mix(random_at(i+vec2(0,1)),random_at(i+vec2(1,1)),f.x),f.y);
}
void fragment(){
	float h=1.0-UV.y;
	vec2 p=vec2(UV.x*5.0,h*4.0-TIME*0.85);
	float swirl=smoke(p)*0.62+smoke(p*2.4+3.1)*0.27+smoke(p*5.7)*0.11;
	float x=UV.x-0.5-0.13*h*h+0.06*sin(h*11.0-TIME)*h;
	float plume=abs(x+(swirl-0.5)*h*0.47)/(0.09+h*0.40);
	float opacity=(1.0-smoothstep(0.02,1.0,plume))*smoothstep(0.12,0.65,swirl+0.23-h*0.25);
	ALBEDO=mix(vec3(0.015,0.65,0.49),vec3(0.67,1.0,0.94),opacity*opacity);
	ALPHA=opacity*(1.0-smoothstep(0.23,0.97,h))*smoothstep(0.0,0.055,h);
}
