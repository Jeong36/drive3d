shader_type spatial;
#include "res://shaders/city_common.gdshaderinc"

// 단위 상자를 늘려 만든 건물. INSTANCE_CUSTOM = (씨앗, 양식, 강조색, 불 켜진 비율). 비율이 음수면 1층 상점.
varying flat vec4 data;
varying flat vec2 size;
varying vec2 at;
varying vec3 world;
varying float top;

void vertex() {
	data = INSTANCE_CUSTOM;
	vec3 s = scale_of(MODEL_MATRIX);
	bool x_face = abs(NORMAL.x) > 0.5;
	size = vec2(x_face ? s.z : s.x, s.y);
	at = vec2(UV.x * size.x, VERTEX.y * s.y);
	top = step(0.5, abs(NORMAL.y));
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

vec3 lamp_color(float h) {
	return h < 0.50 ? vec3(1.0, 0.60, 0.26) : h < 0.80 ? vec3(0.45, 0.78, 1.0) : h < 0.92 ? vec3(1.0, 0.28, 0.62) : vec3(0.35, 1.0, 0.72);
}

vec3 shop(vec2 p, float seed, out vec3 wall) {
	float bays = max(floor(size.x / 4.6 + 0.5), 1.0);
	float w = size.x / bays;
	float id = floor(p.x / w);
	vec2 f = vec2(fract(p.x / w), p.y / size.y);
	float kind = hash(vec2(id, seed));
	vec3 tint = mix(lamp_color(hash(vec2(id + 7.0, seed))), vec3(1.0, 0.85, 0.7), 0.35);
	float inside = step(0.06, f.x) * step(f.x, 0.94) * step(0.08, f.y) * step(f.y, 0.76);
	wall = vec3(0.03, 0.03, 0.045);
	vec3 e = vec3(0.0);
	if (kind < 0.22) {
		// 셔터가 내려진 가게
		wall = mix(wall, vec3(0.07, 0.08, 0.10) * (0.6 + 0.4 * step(0.5, fract(p.y * 3.0))), inside);
	} else if (kind < 0.48) {
		// 진열대의 물건이 밝은 안쪽을 배경으로 줄지어 선다.
		vec2 shelf = vec2(p.x * 2.4, p.y * 2.2);
		vec2 q = fract(shelf);
		float tall = 0.35 + 0.5 * hash(floor(shelf) + seed);
		float goods = step(q.y, tall) * step(0.12, q.x) * step(q.x, 0.88);
		vec3 item = mix(tint, accent(hash(floor(shelf) + seed + 3.0)), 0.6) * (0.10 + 0.45 * hash(floor(shelf) + 9.0));
		e = inside * mix(tint * 0.55, item, goods);
	} else if (kind < 0.76) {
		// 등이 매달린 식당. 아래쪽은 어두운 탁자와 손님의 그림자다.
		float lamp = step(length(vec2((fract(p.x / 1.15) - 0.5) * 1.15, p.y - size.y * 0.62)), 0.17);
		float guests = size.y * 0.24 + 0.55 * step(0.5, hash(vec2(floor(p.x * 1.4), seed))) * step(abs(fract(p.x * 1.4) - 0.5), 0.30);
		e = inside * (tint * mix(0.10, 0.50, smoothstep(0.15, 0.75, f.y)) * step(guests, p.y) + tint * lamp * 2.0);
	} else {
		// 안이 어두운 가게의 네온 테두리
		vec2 edge = vec2(min(f.x - 0.06, 0.94 - f.x) * w, min(f.y - 0.08, 0.76 - f.y) * size.y);
		vec3 neon = accent(hash(vec2(id, seed + 4.0)));
		e = inside * (neon * 0.10 + neon * 1.9 * step(min(edge.x, edge.y), 0.16) + neon * 0.9 * step(abs(f.y - 0.45), 0.02));
	}
	// 차양 아래의 조명 띠
	e += step(0.80, f.y) * step(f.y, 0.85) * tint * 1.05;
	return e;
}

void fragment() {
	float seed = floor(data.r * 911.0);
	vec3 wall = vec3(0.045, 0.047, 0.065) * (0.7 + 0.8 * hash(vec2(seed, 5.0)));
	vec3 glow = vec3(0.0);
	float rough = 0.7;
	float base = world.y - at.y;
	if (top > 0.5) {
		wall *= 0.6;
	} else if (data.a < 0.0) {
		glow = shop(at, seed, wall);
		rough = 0.35;
	} else {
		float style = floor(data.g * 4.0);
		vec2 cell = style < 1.0 ? vec2(1.7, 3.6) : style < 2.0 ? vec2(3.1, 3.0) : style < 3.0 ? vec2(1.25, 4.0) : vec2(4.2, 3.4);
		vec2 open = style < 1.0 ? vec2(0.80, 0.55) : style < 2.0 ? vec2(0.46, 0.50) : style < 3.0 ? vec2(0.90, 0.84) : vec2(0.72, 0.30);
		cell.x = size.x / max(floor(size.x / cell.x), 1.0);
		vec2 g = at / cell;
		vec2 id = floor(g), f = fract(g);
		vec2 d = abs(f - 0.5) * 2.0;
		float window = step(d.x, open.x) * step(d.y, open.y);
		float busy = hash(vec2(id.y, seed + 1.0));
		float ratio = data.a * (busy < 0.12 ? 2.6 : busy < 0.35 ? 0.25 : 1.0);
		float on = step(hash(id + seed * 1.7), ratio);
		vec3 lamp = lamp_color(hash(id * 1.3 + seed) * 0.55 + 0.45 * hash(vec2(seed, 2.0)));
		float curtain = 0.45 + 0.55 * hash(id + 17.0);
		vec3 lit = lamp * curtain * (0.7 + 0.5 * f.y);
		// 창보다 도트가 큰 먼 곳에서는 평균 밝기로 바꿔 깜빡임을 막는다.
		vec2 fw = fwidth(g);
		float blur = smoothstep(0.35, 0.9, max(fw.x, fw.y));
		vec3 average = lamp_color(hash(vec2(seed, 2.0))) * data.a * open.x * open.y * 0.55;
		glow = mix(window * on * lit, average, blur) * 1.25;
		wall = mix(wall, vec3(0.015, 0.02, 0.035), window * (1.0 - blur));
		rough = mix(rough, 0.18, window);
		wall *= 0.8 + 0.4 * step(0.08, f.y);
		wall *= 0.7 + 0.5 * noise(vec2(at.x * 0.9, at.y * 0.12) + seed);

		// 모서리와 층 사이를 따라 흐르는 네온 띠
		vec3 neon = accent(data.b);
		float kind = hash(vec2(seed, 8.0));
		float width = max(0.16, fwidth(at.x) * 0.7);
		if (kind > 0.55) glow += neon * 2.4 * step(size.x * 0.5 - abs(at.x - size.x * 0.5), width);
		if (kind < 0.30 || kind > 0.85) {
			float every = cell.y * 6.0, h = mod(at.y, every);
			glow += neon * 2.0 * step(h, max(0.22, fwidth(at.y) * 0.8)) * step(1.0, at.y);
		}
		glow += neon * 1.6 * step(size.y - at.y, max(0.3, fwidth(at.y) * 0.8)) * step(0.5, kind);
	}
	ALBEDO = wall;
	ROUGHNESS = rough;
	SPECULAR = 0.4;
	EMISSION = glow + wall * street_glow(world, at.y) * 3.2;
}

void light() {
	float facing = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	DIFFUSE_LIGHT += (0.4 * smoothstep(0.06, 0.16, facing) + 0.6 * smoothstep(0.42, 0.56, facing)) * ATTENUATION * LIGHT_COLOR / PI;
}
