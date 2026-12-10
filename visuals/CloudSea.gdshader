shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, cull_disabled;

// The sky under the floating city (docs/art-direction.md "하늘"): banks of cumulus far below the
// arena, gilded by a late afternoon sun, with soft blue haze showing through the gaps. Unshaded: the light
// is painted in (puffs facing the sun are brighter, their far sides fall into soft lilac shade), so
// the clouds stay bright whatever the scene's light does. visuals/SkyBackdrop.cs keeps the plane under
// the camera and passes `drift`, which slides the pattern with the camera so the clouds pan slower
// than the ground and read as far below it.

uniform vec4 gap_color : source_color = vec4(0.6, 0.72, 0.88, 1.0);
uniform vec4 deep_color : source_color = vec4(0.5, 0.62, 0.8, 1.0);
uniform vec4 shade_color : source_color = vec4(0.66, 0.6, 0.62, 1.0);
uniform vec4 lit_color : source_color = vec4(1.0, 0.93, 0.78, 1.0);
uniform float lit_energy = 1.2;
// Whole-sky dimmer: the sky stays a step darker than ivory roofs and the units' lit tops, so the eye lands on the
// field. The tone mapper squeezes bright values, so 0.5 here reads as about 10-13% darker on screen.
uniform float brightness : hint_range(0.0, 2.0) = 0.5;
uniform float scale = 0.012;
uniform float coverage : hint_range(0.0, 1.0) = 0.34;
uniform vec2 wind = vec2(1.0, 0.25);
uniform float wind_speed = 0.003;
// Towards the sun in the map's xz plane (the arena's sun comes from the west, a little north).
uniform vec2 sun_direction = vec2(-0.8, -0.45);
uniform vec2 drift;

varying vec2 world_xz;

vec2 hash2(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	q += dot(q, q.yzx + 33.33);
	return fract((q.xx + q.yz) * q.zy);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash2(i).x, hash2(i + vec2(1.0, 0.0)).x, u.x),
		mix(hash2(i + vec2(0.0, 1.0)).x, hash2(i + vec2(1.0)).x, u.x), u.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 4; i++) {
		v += a * noise(p);
		p = p * 2.03 + vec2(1.7, 9.2);
		a *= 0.5;
	}
	return v;
}

// Round puffs: how close the point is to the nearest of a scatter of cell centres.
float puffs(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	float nearest = 1.0;
	for (int y = -1; y <= 1; y++)
		for (int x = -1; x <= 1; x++) {
			vec2 cell = vec2(float(x), float(y));
			vec2 centre = cell + 0.15 + hash2(i + cell) * 0.7;
			float d = length(centre - f);
			// Smooth minimum, so neighbouring puffs merge instead of meeting in a crease.
			float h = clamp(0.5 + 0.5 * (nearest - d) / 0.25, 0.0, 1.0);
			nearest = mix(nearest, d, h) - 0.25 * h * (1.0 - h);
		}
	return 1.0 - smoothstep(0.0, 0.95, nearest);
}

// Cloud height at p: large banks from soft noise, built up from puffs at three sizes.
float clouds(vec2 p) {
	float bank = fbm(p * 0.6);
	float lumps = puffs(p * 1.6) * 0.5 + puffs(p * 3.5 + 7.1) * 0.32 + puffs(p * 7.4 + 2.9) * 0.18;
	return bank + (lumps - 0.45) * 0.3;
}

void vertex() {
	world_xz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	vec2 p = (world_xz - drift) * scale + wind * TIME * wind_speed;
	float height = clouds(p);
	float towards_sun = clouds(p + normalize(sun_direction) * 0.035);
	float cloud = smoothstep(coverage - 0.04, coverage + 0.06, height);
	// A face rising towards the sun is lit; one falling away from it is in shade. Thick cloud
	// stands taller, so it catches a little more light overall.
	float lit = clamp((height - towards_sun) * 7.0 + 0.5 + (height - coverage) * 0.9, 0.0, 1.0);
	vec3 colour = mix(shade_color.rgb, lit_color.rgb * lit_energy, lit);
	// Through the gaps: pale blue haze over a lower, deeper layer.
	float lower = smoothstep(0.42, 0.62, fbm(p * 1.3 + vec2(11.0, 3.0) - wind * TIME * wind_speed * 0.5));
	vec3 gap = mix(deep_color.rgb, gap_color.rgb, lower);
	// Cloud edges thin out into the haze instead of ending in a hard line.
	float rim = smoothstep(coverage - 0.04, coverage + 0.16, height);
	colour = mix(gap, colour, 0.55 + rim * 0.45);
	ALBEDO = mix(gap, colour, cloud) * brightness;
}
