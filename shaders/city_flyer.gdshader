shader_type spatial;
render_mode unshaded, shadows_disabled;
#include "res://shaders/city_common.gdshaderinc"

// 정해진 직선을 되풀이해 나는 차와 고가 열차. INSTANCE_CUSTOM = (위상, 속도, 색, 오가는 거리).
varying flat vec4 data;
varying vec3 local;
varying vec3 facing;
varying flat vec3 size;

void vertex() {
	data = INSTANCE_CUSTOM;
	size = scale_of(MODEL_MATRIX);
	local = VERTEX;
	facing = NORMAL;
	float along = (fract(TIME * data.g / data.a + data.r) - 0.5) * data.a;
	VERTEX.z -= along / size.z;
}

void fragment() {
	vec3 c = vec3(0.012, 0.013, 0.022);
	if (facing.z < -0.5) c = vec3(1.0, 0.93, 0.8) * 1.6;
	else if (facing.z > 0.5) c = vec3(1.0, 0.05, 0.08) * 1.5;
	else if (facing.y < -0.5) c = accent(data.b) * 0.8;
	else if (abs(facing.x) > 0.5) {
		float cars = size.z > 20.0 ? size.z / 1.6 : 1.0;
		float window = step(0.45, local.y) * step(local.y, 0.8) * step(0.2, fract(local.z * cars)) * step(0.1, 0.5 - abs(local.z));
		c += window * (size.z > 20.0 ? vec3(0.9, 0.95, 0.8) : accent(data.b) * 0.5) + step(local.y, 0.14) * accent(data.b) * 1.4;
	}
	ALBEDO = c;
}
