shader_type canvas_item;

// 가장 가까운 팔레트 색으로 찍는다. palette_size가 0이면 원본 색 그대로.
uniform int palette_size = 0;
uniform sampler2D palette : filter_nearest;
uniform float dither = 0.05;

const float BAYER[16] = float[](
	0.0, 8.0, 2.0, 10.0,
	12.0, 4.0, 14.0, 6.0,
	3.0, 11.0, 1.0, 9.0,
	15.0, 7.0, 13.0, 5.0);

vec3 oklab(vec3 c) {
	c = mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c));
	vec3 lms = pow(vec3(dot(c, vec3(0.4122, 0.5363, 0.0514)), dot(c, vec3(0.2119, 0.6807, 0.1074)),
		dot(c, vec3(0.0883, 0.2817, 0.6300))), vec3(1.0 / 3.0));
	return vec3(dot(lms, vec3(0.2105, 0.7936, -0.0041)), dot(lms, vec3(1.9780, -2.4286, 0.4506)),
		dot(lms, vec3(0.0259, 0.7828, -0.8087)));
}

void fragment() {
	vec4 c = texture(TEXTURE, UV);
	ivec2 p = ivec2(UV / TEXTURE_PIXEL_SIZE) % 4;
	float threshold = (BAYER[p.y * 4 + p.x] + 0.5) / 16.0;
	if (palette_size > 0) {
		vec3 lab = oklab(c.rgb);
		lab.x += (threshold - 0.5) * dither;
		float best = 1e9;
		vec3 pick = c.rgb;
		for (int i = 0; i < palette_size; i++) {
			vec3 q = texelFetch(palette, ivec2(i, 0), 0).rgb;
			vec3 e = (oklab(q) - lab) * vec3(1.0, 1.6, 1.6);
			float d = dot(e, e);
			if (d < best) { best = d; pick = q; }
		}
		c.rgb = pick;
		c.a = step(0.5, c.a);
	}
	COLOR = c;
}
