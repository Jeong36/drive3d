shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
#include "res://shaders/city_common.gdshaderinc"

// 허공을 헤엄치는 비단잉어 홀로그램. 길이 1인 모형을 키워 쓴다.
varying vec3 local;

void vertex() {
	local = VERTEX;
	float tail = 0.5 - VERTEX.z * -1.0;
	VERTEX.x += sin(TIME * 1.6 - tail * 5.0) * 0.10 * tail * tail;
	VERTEX.y += sin(TIME * 0.5) * 0.04;
}

void fragment() {
	float rim = pow(1.0 - abs(dot(NORMAL, VIEW)), 1.5);
	vec3 c = mix(vec3(0.05, 0.62, 0.85), vec3(0.85, 1.0, 1.0), smoothstep(0.50, 0.56, noise(local.xz * 7.0 + 3.0)));
	float scan = 0.55 + 0.45 * step(0.4, fract(local.y * 46.0 - TIME * 0.8));
	float glitch = 1.0 - 0.6 * step(0.94, hash(vec2(floor(TIME * 9.0), floor(local.y * 12.0))));
	ALBEDO = c * (0.45 + 0.9 * rim);
	ALPHA = 0.85 * scan * glitch;
}
