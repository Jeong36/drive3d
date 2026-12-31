shader_type sky;

uniform vec3 zenith : source_color = vec3(0.16, 0.40, 0.72);
uniform vec3 middle : source_color = vec3(0.42, 0.70, 0.86);
uniform vec3 horizon : source_color = vec3(0.98, 0.86, 0.68);
uniform vec3 cloud_lit : source_color = vec3(1.0, 0.95, 0.86);
uniform vec3 cloud_shade : source_color = vec3(0.66, 0.70, 0.82);

float hash(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	vec2 o = vec2(0.0, 1.0);
	vec4 low = vec4(hash(i), hash(i + o.yxx), hash(i + o.xyx), hash(i + o.yyx));
	vec4 high = vec4(hash(i + o.xxy), hash(i + o.yxy), hash(i + o.xyy), hash(i + o.yyy));
	vec4 m = mix(low, high, f.z);
	return mix(mix(m.x, m.y, f.x), mix(m.z, m.w, f.x), f.y);
}

float cloud(vec3 p) {
	return noise(p) * 0.52 + noise(p * 2.1 + 5.0) * 0.27 + noise(p * 4.3 + 9.0) * 0.14 + noise(p * 8.9) * 0.07;
}

void sky() {
	float h = max(EYEDIR.y, 0.0);
	vec3 c = mix(horizon, middle, smoothstep(0.0, 0.22, h));
	c = mix(c, zenith, smoothstep(0.18, 0.75, h));

	// 지평선 가까이 옆으로 늘어서고 위로 부풀어 오르는 뭉게구름.
	vec2 around = normalize(EYEDIR.xz) * 2.6;
	vec3 p = vec3(around.x, h * 6.5, around.y) + vec3(TIME * 0.004, 0.0, 0.0);
	float cover = cloud(p + vec3(20.0, 3.0, 20.0)) - 0.10 * abs(h - 0.24) * 6.0;
	float above = cloud(p + vec3(20.0, 3.22, 20.0) + LIGHT0_DIRECTION * 0.12);
	float body = smoothstep(0.52, 0.545, cover) * smoothstep(0.02, 0.09, h);
	float lit = smoothstep(0.0, 0.07, cover - above + 0.02);
	c = mix(c, mix(cloud_shade, cloud_lit, lit), body * 0.92);

	if (LIGHT0_ENABLED) {
		float s = dot(EYEDIR, LIGHT0_DIRECTION);
		c += vec3(1.0, 0.72, 0.40) * (0.20 * smoothstep(0.80, 1.0, s) + 0.9 * smoothstep(0.9975, 0.9985, s));
	}
	COLOR = c;
}
