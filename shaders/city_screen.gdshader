shader_type spatial;
#include "res://shaders/city_common.gdshaderinc"

// 움직이는 대형 전광판. INSTANCE_CUSTOM = (씨앗, 종류, 강조색, 글자 칸).
uniform sampler2D signs : filter_linear_mipmap_anisotropic, hint_default_black;
varying flat vec4 data;
varying flat vec2 size;

void vertex() {
	data = INSTANCE_CUSTOM;
	vec3 s = scale_of(MODEL_MATRIX);
	size = abs(NORMAL.y) > 0.5 ? vec2(0.0) : vec2(abs(NORMAL.x) > 0.5 ? s.z : s.x, s.y);
}

float word(vec2 uv, float index) {
	if (uv.y < 0.0 || uv.y > 1.0) return 0.0;
	uv.x = fract(uv.x);
	return smoothstep(0.35, 0.6, textureLod(signs, (vec2(mod(index, 4.0), floor(index / 4.0)) + uv) / vec2(4.0, 16.0), 0.5).r);
}

void fragment() {
	vec2 uv = UV;
	float t = TIME + data.r * 60.0;
	vec3 main = accent(data.b), other = accent(fract(data.b + 0.4));
	vec2 p = (uv - 0.5) * vec2(size.x / max(size.y, 0.1), 1.0);
	vec3 c;
	float kind = floor(data.g * 4.0);
	if (kind < 1.0) {
		// 줄무늬 해가 뜨는 바다
		float sun = step(length(p - vec2(0.0, -0.06)), 0.27) * step(0.25, fract((uv.y + t * 0.03) * 13.0) + step(uv.y, 0.42));
		c = mix(VIOLET * 0.35, main * 0.75, uv.y) + sun * vec3(1.0, 0.62, 0.18);
		float wave = step(0.72, uv.y) * step(0.6, fract(uv.y * 16.0 - t * 0.5 + 0.25 * sin(p.x * 9.0 + t)));
		c = mix(c, CYAN, wave);
	} else if (kind < 2.0) {
		// 좌우를 훑어보는 눈
		vec2 q = p - vec2(0.0, -0.05);
		float lid = 0.23 * (1.0 - smoothstep(0.96, 1.0, sin(t * 0.9)));
		float eye = step(abs(q.y), lid * (1.0 - pow(abs(q.x) / 0.42, 2.0)));
		vec2 look = q - vec2(0.12 * sign(sin(t * 0.5)) * smoothstep(0.1, 0.3, abs(sin(t * 0.5))), 0.0);
		float iris = step(length(look), 0.15), pupil = step(length(look), 0.06);
		c = main * 0.22 + eye * mix(vec3(0.9, 0.95, 1.0), mix(other, vec3(0.0), pupil), iris);
	} else if (kind < 3.0) {
		// 음악 막대
		float column = floor(uv.x * 12.0);
		float level = 0.15 + 0.6 * abs(sin(t * (1.0 + hash(vec2(column, 1.0))) + column * 1.7));
		float bar = step(1.0 - uv.y, level) * step(0.15, fract(uv.x * 12.0)) * step(0.25, fract(uv.y * 18.0));
		c = main * 0.10 + bar * mix(main, other, 1.0 - uv.y) * 1.3;
	} else {
		// 퍼져 나가는 고리
		float r = length(p);
		c = mix(main * 0.12, main, step(0.6, fract(r * 5.0 - t * 0.5))) + other * step(r, 0.09);
	}
	float strip = word(vec2(uv.x * 0.9 + t * 0.06, (uv.y - 0.80) / 0.17), floor(data.a));
	if (uv.y > 0.78) c = mix(vec3(0.02, 0.02, 0.05), vec3(1.0, 0.95, 0.9), strip);
	c *= 0.86 + 0.14 * step(0.5, fract(uv.y * size.y * 3.0));
	vec2 edge = min(uv, 1.0 - uv) * size;
	ALBEDO = vec3(0.02);
	ROUGHNESS = 0.4;
	EMISSION = min(size.x, size.y) < 0.8 ? main * 0.15 : c * 1.35 * step(0.15, min(edge.x, edge.y));
}
