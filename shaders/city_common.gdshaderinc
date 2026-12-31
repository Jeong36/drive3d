// 도시 셰이더가 함께 쓰는 함수.
const vec3 PINK = vec3(1.0, 0.10, 0.42);
const vec3 CYAN = vec3(0.06, 0.72, 1.0);
const vec3 AMBER = vec3(1.0, 0.42, 0.08);
const vec3 VIOLET = vec3(0.42, 0.16, 1.0);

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

vec3 accent(float h) {
	return h < 0.34 ? PINK : h < 0.68 ? CYAN : h < 0.86 ? AMBER : VIOLET;
}

// 거리의 네온이 벽 아래쪽을 물들이는 빛. 실제 광원 대신 높이로 흉내 낸다.
vec3 street_glow(vec3 world, float height) {
	vec3 c = mix(PINK, CYAN, smoothstep(0.3, 0.7, noise(world.xz * 0.022)));
	return c * (0.55 * exp(-height / 7.0) + 0.10 * exp(-height / 40.0));
}

vec3 scale_of(mat4 m) {
	return vec3(length(m[0].xyz), length(m[1].xyz), length(m[2].xyz));
}
