shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
#include "res://shaders/city_common.gdshaderinc"

// 맨홀에서 오르는 김. 카메라를 향해 도는 판 위에 그린다.
varying flat vec3 tone;
varying flat float seed;

void vertex() {
	vec3 at = MODEL_MATRIX[3].xyz;
	vec3 toward = CAMERA_POSITION_WORLD - at;
	vec3 right = normalize(vec3(toward.z, 0.0, -toward.x));
	vec3 world = at + right * VERTEX.x + vec3(0.0, VERTEX.y, 0.0);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
	seed = at.x + at.z;
	tone = mix(PINK, CYAN, step(0.5, fract(seed * 0.37)));
}

void fragment() {
	float up = 1.0 - UV.y;
	float sway = (UV.x - 0.5) * 2.0 + (noise(vec2(up * 2.0 - TIME * 0.35, seed)) - 0.5) * up;
	float puff = noise(vec2(sway * 2.2 + seed, up * 3.0 - TIME * 0.7)) * 0.6 + noise(vec2(sway * 5.0, up * 6.0 - TIME * 1.1)) * 0.4;
	float shape = smoothstep(1.0, 0.1, abs(sway) / (0.25 + up * 0.7)) * smoothstep(1.0, 0.25, up) * smoothstep(0.0, 0.08, up);
	ALBEDO = mix(vec3(0.35, 0.36, 0.45), tone, 0.35) * 0.55;
	ALPHA = shape * smoothstep(0.30, 0.65, puff) * 0.55;
}
