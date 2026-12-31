shader_type spatial;
#include "res://shaders/toon.gdshaderinc"
// 텍스처를 흐리게 읽어 잔무늬 대신 큼직한 색면만 남긴다.
uniform float simplify = 3.5;

// UV.x는 도로 중심선까지의 거리(m).
uniform sampler2D dirt_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_n : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D dirt_r : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D mud_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D mud_n : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D mud_r : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D moss_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D moss_n : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D moss_r : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D leaf_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D leaf_n : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D leaf_r : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D rock_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;

varying vec3 wpos;
varying vec3 wnormal;

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wnormal = NORMAL;
}

void fragment() {
	vec2 p = wpos.xz;
	float d = UV.x;
	float large = noise(p * 0.07);
	float mid = noise(p * 0.55) * 0.6 + noise(p * 1.7) * 0.4;
	float fine = noise(p * 6.0);
	float away = length(VERTEX);

	float edge = d + (mid - 0.5) * 1.5 + (fine - 0.5) * 0.35;
	float forest = smoothstep(2.1, 3.0, edge);
	float strip = (1.0 - smoothstep(0.2, 0.5, d + (mid - 0.5) * 0.5)) * smoothstep(0.35, 0.6, mid + large * 0.2);
	float rut = 1.0 - smoothstep(0.16, 0.42, abs(d - 0.8) + (fine - 0.5) * 0.12);
	float wet = rut * smoothstep(0.42, 0.68, noise(p * 0.18 + 40.0));
	float mossy = smoothstep(0.35, 0.65, large * 0.6 + mid * 0.4);
	float green = max(strip, forest * mossy);
	float leaves = forest * (1.0 - mossy);
	float dirt = max(1.0 - green - leaves, 0.0);
	float mud = dirt * rut * 0.8;
	dirt -= mud;
	float cliff = smoothstep(0.80, 0.66, wnormal.y);

	vec2 u1 = p / 2.6, u2 = p / 2.0, u3 = p / 3.1, u4 = p / 2.7;
	vec3 albedo = texture(dirt_a, u1, simplify).rgb * vec3(0.98, 0.90, 0.82) * dirt
		+ texture(mud_a, u2, simplify).rgb * vec3(1.25, 1.0, 0.80) * mud
		+ texture(moss_a, u3, simplify).rgb * vec3(0.52, 0.72, 0.40) * green
		+ texture(leaf_a, u4, simplify).rgb * vec3(0.72, 0.78, 0.55) * leaves;
	vec3 n = texture(dirt_n, u1, simplify).rgb * dirt + texture(mud_n, u2, simplify).rgb * mud
		+ texture(moss_n, u3, simplify).rgb * green + texture(leaf_n, u4, simplify).rgb * leaves;
	vec3 arm = texture(dirt_r, u1).rgb * dirt + texture(mud_r, u2).rgb * mud
		+ texture(moss_r, u3).rgb * green + texture(leaf_r, u4).rgb * leaves;

	albedo = mix(vec3(dot(albedo, vec3(0.3, 0.6, 0.1))), albedo, 1.15);
	// 붓질처럼 끊어지는 명암 얼룩.
	albedo *= 0.88 + 0.24 * smoothstep(0.45, 0.55, mid) + 0.18 * step(0.72, fine);
	albedo *= 0.72 + 0.56 * noise(p * 0.031 + 9.0) * (0.6 + 0.8 * noise(p * 0.23));

	vec3 b = pow(abs(wnormal), vec3(4.0));
	b /= b.x + b.y + b.z;
	vec3 rock = texture(rock_a, wpos.zy / 7.0, simplify).rgb * b.x + texture(rock_a, wpos.xz / 7.0, simplify).rgb * b.y
		+ texture(rock_a, wpos.xy / 7.0, simplify).rgb * b.z;
	albedo = mix(albedo, rock * 0.85, cliff * forest);

	// 나무가 끝나는 먼 산은 숲으로 덮인 색으로 바꾼다.
	float canopy = smoothstep(120.0, 230.0, away) * (1.0 - cliff * 0.7);
	albedo = mix(albedo, vec3(0.030, 0.045, 0.018) * (0.6 + 0.9 * noise(p * 0.21)), canopy);

	ALBEDO = albedo * mix(1.0, 0.55, wet);
	ROUGHNESS = mix(clamp(arm.g, 0.5, 1.0), 0.16, wet * 0.9);
	SPECULAR = mix(0.3, 0.5, wet);
	AO = mix(1.0, arm.r, 0.3);
	vec3 flat_n = vec3(0.5, 0.5, 1.0);
	n = mix(n, flat_n, max(wet * 0.8, cliff));
	n.xy = n.xy * 2.0 - 1.0;
	n.xy *= 0.9 * (1.0 - smoothstep(30.0, 90.0, away));
	n.z = sqrt(max(1.0 - dot(n.xy, n.xy), 0.05));
	// 텍스처의 x, -y는 월드의 x, z 방향이다.
	vec3 wn = normalize(wnormal * n.z + vec3(n.x, 0.0, -n.y));
	NORMAL = normalize((VIEW_MATRIX * vec4(wn, 0.0)).xyz);
}

void light() {
	float lit = toon_ramp(clamp(dot(NORMAL, LIGHT), 0.0, 1.0) * ATTENUATION);
	DIFFUSE_LIGHT += lit * LIGHT_COLOR / PI;
}
