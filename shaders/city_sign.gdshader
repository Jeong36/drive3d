shader_type spatial;
render_mode cull_back;
#include "res://shaders/city_common.gdshaderinc"

// 네온 간판. INSTANCE_CUSTOM = (색, 칸 번호). 번호에 0.5가 붙으면 밝은 판에 어두운 글자다.
uniform sampler2D signs : filter_linear_mipmap_anisotropic, hint_default_black;
varying flat vec4 data;
varying flat vec2 size;
varying flat float seed;

void vertex() {
	data = INSTANCE_CUSTOM;
	vec3 s = scale_of(MODEL_MATRIX);
	size = abs(NORMAL.y) > 0.5 ? vec2(0.0) : vec2(abs(NORMAL.x) > 0.5 ? s.z : s.x, s.y);
	seed = fract(MODEL_MATRIX[3].x * 0.137 + MODEL_MATRIX[3].z * 0.071);
}

void fragment() {
	float index = floor(data.a);
	bool panel = fract(data.a) > 0.25;
	vec3 neon = data.rgb;
	vec2 edge = min(UV, 1.0 - UV) * size;
	float border = step(min(edge.x, edge.y), 0.14) * step(0.05, min(edge.x, edge.y));
	vec3 e;
	if (min(size.x, size.y) < 0.6) {
		e = neon * 0.6;
	} else {
		vec2 cell = index < 32.0
			? (vec2(mod(index, 4.0), floor(index / 4.0)) + UV) / vec2(4.0, 16.0)
			: vec2(0.0, 0.5) + (vec2(mod(index, 16.0), floor((index - 32.0) / 16.0)) + UV) / vec2(16.0, 4.0);
		float ink = texture(signs, cell).r;
		float halo = textureLod(signs, cell, 4.5).r;
		vec3 core = mix(neon, vec3(1.0), 0.35);
		e = panel ? mix(neon * 1.15, vec3(0.01), smoothstep(0.35, 0.6, ink))
			: neon * 0.05 + neon * halo * 0.30 + core * 2.3 * smoothstep(0.35, 0.6, ink) + neon * 1.8 * border;
	}
	// 열에 하나쯤은 접촉이 나빠 깜빡인다.
	float bad = step(0.90, seed);
	e *= 1.0 - bad * 0.75 * step(0.72, hash(vec2(floor(TIME * 11.0), seed * 91.0)));
	ALBEDO = vec3(0.02);
	ROUGHNESS = 0.4;
	EMISSION = e;
}
