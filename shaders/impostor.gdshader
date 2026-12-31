shader_type spatial;
render_mode cull_disabled, skip_vertex_transform;
#include "res://shaders/toon.gdshaderinc"

// 8방향에서 찍은 나무. 카메라 쪽을 보는 판에 가장 가까운 방향의 그림을 입힌다.
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap;
uniform sampler2D normal_tex : filter_linear_mipmap;
uniform vec3 tint = vec3(1.0);
varying vec3 v_right;
varying vec3 v_up;
varying vec3 v_toward;
varying float shade;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float size = length(MODEL_MATRIX[1].xyz);
	bool ortho = PROJECTION_MATRIX[3][3] == 1.0;
	vec3 toward = ortho ? INV_VIEW_MATRIX[2].xyz : INV_VIEW_MATRIX[3].xyz - origin;
	toward = normalize(vec3(toward.x, 0.0, toward.z));
	vec3 right = cross(vec3(0.0, 1.0, 0.0), toward);

	vec3 local = transpose(mat3(MODEL_MATRIX)) * toward;
	float frame = mod(round(atan(-local.z, local.x) / (TAU / 8.0)), 8.0);
	UV = (UV + vec2(mod(frame, 4.0), floor(frame / 4.0))) / vec2(4.0, 2.0);

	vec3 world = origin + (right * VERTEX.x + vec3(0.0, 1.0, 0.0) * VERTEX.y) * size;
	VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	v_right = mat3(VIEW_MATRIX) * right;
	v_up = mat3(VIEW_MATRIX) * vec3(0.0, 1.0, 0.0);
	v_toward = mat3(VIEW_MATRIX) * toward;
	NORMAL = v_toward;
	shade = 0.75 + 0.5 * fract(sin(dot(origin.xz, vec2(12.9, 78.2))) * 437.5);
}

void fragment() {
	vec4 c = texture(albedo_tex, UV);
	vec3 n = texture(normal_tex, UV).rgb * 2.0 - 1.0;
	float mip = textureQueryLod(albedo_tex, UV).x;
	c.rgb = mix(vec3(dot(c.rgb, vec3(0.3, 0.6, 0.1))), c.rgb, 1.35);
	ALBEDO = c.rgb * tint * shade;
	ALPHA = clamp(c.a * (1.0 + 0.3 * mip), 0.0, 1.0);
	ALPHA_SCISSOR_THRESHOLD = 0.4;
	NORMAL = normalize(v_right * n.x + v_up * (n.y + 0.25) + v_toward * (n.z + 0.2));
	ROUGHNESS = 0.8;
	SPECULAR = 0.2;
	BACKLIGHT = c.rgb * 0.5;
}

void light() {
	float lit = toon_ramp(clamp(dot(NORMAL, LIGHT), 0.0, 1.0) * ATTENUATION);
	DIFFUSE_LIGHT += lit * LIGHT_COLOR / PI;
	DIFFUSE_LIGHT += 0.5 * smoothstep(0.0, 0.5, -dot(NORMAL, LIGHT)) * ATTENUATION * LIGHT_COLOR / PI;
}
