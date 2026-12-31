shader_type sky;
#include "res://shaders/city_common.gdshaderinc"

void sky() {
	float h = EYEDIR.y;
	vec3 c = mix(vec3(0.30, 0.075, 0.20), vec3(0.050, 0.030, 0.13), smoothstep(-0.05, 0.35, h));
	c = mix(c, vec3(0.010, 0.012, 0.040), smoothstep(0.25, 0.9, h));
	// 도시 불빛을 받아 아래쪽이 물든 스모그 구름
	vec2 p = EYEDIR.xz / max(h + 0.18, 0.05) * 1.1 + TIME * 0.006;
	float cloud = noise(p) * 0.55 + noise(p * 2.2 + 4.0) * 0.28 + noise(p * 4.7) * 0.17;
	vec3 lit = mix(vec3(0.34, 0.07, 0.24), vec3(0.06, 0.16, 0.30), noise(p * 0.4 + 11.0));
	c = mix(c, lit, smoothstep(0.50, 0.56, cloud) * smoothstep(0.0, 0.12, h) * 0.6);
	c += lit * 0.5 * smoothstep(0.64, 0.68, cloud) * smoothstep(0.0, 0.12, h);
	COLOR = c;
}
