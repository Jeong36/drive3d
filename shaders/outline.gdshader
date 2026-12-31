shader_type spatial;
render_mode unshaded, cull_disabled, depth_test_disabled, depth_draw_never, fog_disabled;

// 저해상도 화면에서 한 픽셀 굵기의 윤곽선. 바깥 윤곽은 어둡게, 튀어나온 모서리는 밝게.
uniform sampler2D screen_tex : hint_screen_texture, filter_nearest;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform sampler2D normal_tex : hint_normal_roughness_texture, filter_nearest;
uniform float dark = 0.45;
uniform float light = 0.22;
uniform bool cut_empty = false;

void vertex() {
	POSITION = vec4(VERTEX.xy * 2.0, 1.0, 1.0);
}

float dist_at(vec2 uv, mat4 inv) {
	vec4 v = inv * vec4(uv * 2.0 - 1.0, texture(depth_tex, uv).r, 1.0);
	return -v.z / v.w;
}

void fragment() {
	// 아무것도 그려지지 않은 곳은 비워 두어 뒤 화면이 비치게 한다.
	if (cut_empty && texture(depth_tex, SCREEN_UV).r <= 0.0) discard;
	vec2 px = 1.0 / VIEWPORT_SIZE;
	float d = dist_at(SCREEN_UV, INV_PROJECTION_MATRIX);
	vec3 n = texture(normal_tex, SCREEN_UV).xyz * 2.0 - 1.0;
	float outer = 0.0, crease = 0.0;
	vec2 dirs[4] = vec2[](vec2(1, 0), vec2(-1, 0), vec2(0, 1), vec2(0, -1));
	for (int i = 0; i < 4; i++) {
		vec2 uv = SCREEN_UV + dirs[i] * px;
		float e = dist_at(uv, INV_PROJECTION_MATRIX);
		outer = max(outer, step(0.10 * d + 0.03, e - d));
		vec3 m = texture(normal_tex, uv).xyz * 2.0 - 1.0;
		crease = max(crease, step(0.35, 1.0 - dot(n, m)) * step(abs(e - d), 0.04 * d) * step(m.y, n.y));
	}
	float near = 1.0 - smoothstep(8.0, 26.0, d);
	float cabin = 1.0 - smoothstep(2.2, 2.8, d);
	vec3 c = texture(screen_tex, SCREEN_UV).rgb;
	c = mix(c, c * vec3(1.0 - dark, 1.0 - dark * 1.05, 1.0 - dark * 0.85), outer * near);
	c = mix(c, c * (1.0 + light) + light * 0.08, crease * cabin * (1.0 - outer));
	ALBEDO = c;
}
