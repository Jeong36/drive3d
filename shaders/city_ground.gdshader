shader_type spatial;
#include "res://shaders/city_common.gdshaderinc"

// 비 갠 도로. UV = (차도 가운데에서 오른쪽으로 잰 거리, 길을 따라 잰 거리), COLOR.r = 교차로, COLOR.g = 횡단보도.
uniform float half_road = 7.0;
varying vec3 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float line(float x, float at, float width) {
	float w = max(width, fwidth(x) * 0.6);
	return step(abs(x - at), w);
}

void fragment() {
	float x = UV.x, s = UV.y, side = abs(x);
	vec2 p = world.xz;
	float crossing = step(0.5, COLOR.r), zebra = step(0.5, COLOR.g);
	float grain = noise(p * 7.0), patch_noise = noise(p * 0.35) * 0.65 + noise(p * 1.1) * 0.35;
	bool walk = side > half_road;

	vec3 c = vec3(0.030, 0.031, 0.040) * (0.75 + 0.5 * grain);
	float wear = step(0.42, noise(p * 2.3));
	float paint = 0.0;
	paint += line(side, 0.17, 0.07) * (1.0 - crossing);
	vec3 paint_color = vec3(0.62, 0.40, 0.08);
	float white = line(side, 3.5, 0.08) * step(fract(s / 8.0), 0.45) + line(side, 6.7, 0.08);
	white *= 1.0 - max(crossing, zebra);
	white += zebra * step(0.5, fract(x / 1.1)) * step(side, 6.6);
	c = mix(c, paint_color, clamp(paint * (1.0 - zebra), 0.0, 1.0) * (0.5 + 0.5 * wear));
	c = mix(c, vec3(0.55, 0.56, 0.60), clamp(white, 0.0, 1.0) * (0.55 + 0.45 * wear));

	float puddle = smoothstep(0.46, 0.60, patch_noise);
	// 바퀴가 지나는 자리에는 물이 고인다.
	puddle = max(puddle, 0.7 * (1.0 - smoothstep(0.2, 0.5, abs(abs(side - 3.5) - 1.75 + 0.8) )) * step(side, 7.0));
	if (walk && crossing < 0.5) {
		vec2 tile = vec2(side, s) / 0.9;
		c = vec3(0.055, 0.056, 0.07) * (0.7 + 0.5 * hash(floor(tile))) * (0.6 + 0.4 * step(0.06, fract(tile.x)) * step(0.06, fract(tile.y)));
		c = mix(c, vec3(0.13, 0.13, 0.15), step(side, half_road + 0.28));
		// 점자 블록
		c = mix(c, vec3(0.45, 0.30, 0.05), step(abs(side - half_road - 1.6), 0.18) * 0.8);
		puddle *= 0.55;
	}
	c *= mix(1.0, 0.55, puddle);
	ALBEDO = c;
	ROUGHNESS = mix(0.42, 0.06, puddle);
	SPECULAR = 0.85;
	// 잔물결이 비친 빛을 세로로 흔든다.
	vec3 ripple = vec3(noise(p * 3.1 + TIME * 0.3) - 0.5, 0.0, noise(p * 3.1 + 40.0 - TIME * 0.3) - 0.5) * mix(0.05, 0.012, puddle);
	NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(ripple, 0.0)).xyz);
	// 화면 밖에 있어 반사에 잡히지 않는 간판 빛을 은은하게 보탠다.
	vec3 spill = mix(PINK, CYAN, smoothstep(0.35, 0.65, noise(p * 0.045)));
	EMISSION = spill * (0.012 + 0.022 * puddle) * (0.4 + smoothstep(1.0, 9.0, side));
}
