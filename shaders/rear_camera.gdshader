shader_type spatial;
render_mode unshaded, shadows_disabled;

// 후진할 때 켜지는 화면. 뒤쪽 영상 위에 차가 지나갈 자리를 땅에 붙은 선으로 그린다.
uniform sampler2D view : source_color, filter_linear;
uniform bool on = false;
// 오른쪽으로 도는 곡률(1/m).
uniform float curvature = 0.0;
uniform float camera_height;
uniform float camera_tilt;
// 화면 가장자리의 시야각 탄젠트.
uniform vec2 view_extent;

const float HALF_WIDTH = 1.0;

void fragment() {
	vec3 color = vec3(0.012, 0.014, 0.018);
	if (on) {
		// 거울처럼 좌우를 뒤집어 차의 오른쪽이 화면 오른쪽에 오게 한다.
		color = texture(view, vec2(1.0 - UV.x, UV.y)).rgb;

		vec2 p = vec2(UV.x * 2.0 - 1.0, 1.0 - UV.y * 2.0) * view_extent;
		float down = sin(camera_tilt) - p.y * cos(camera_tilt);
		float reach = camera_height / max(down, 0.01);
		float back = reach * (cos(camera_tilt) + p.y * sin(camera_tilt));
		float side = p.x * reach - curvature * back * back * 0.5;

		float edge = abs(abs(side) - HALF_WIDTH) / fwidth(side);
		float bar = 1e3;
		for (int i = 0; i < 3; i++) bar = min(bar, abs(back - vec3(0.9, 2.0, 4.0)[i]) / fwidth(back));
		bool line = edge < 0.9 || (bar < 0.7 && abs(side) < HALF_WIDTH);
		if (down > 0.0 && back < 4.2 && line)
			color = back < 1.1 ? vec3(1.0, 0.08, 0.04) : back < 2.2 ? vec3(1.0, 0.7, 0.05) : vec3(0.15, 0.9, 0.25);
	}
	ALBEDO = color;
}
