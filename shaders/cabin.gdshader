shader_type spatial;
#include "res://shaders/toon.gdshaderinc"

// UV는 미터 단위, UV2는 구워 둔 AO의 좌표.
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D arm_tex : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform sampler2D ao_tex : filter_linear_mipmap, hint_default_white;
uniform vec3 tint : source_color = vec3(1.0);
uniform float texture_size = 0.5;
uniform float bump = 1.0;
uniform float roughness = 1.0;
uniform float metallic = 0.0;
uniform float clearcoat = 0.0;
uniform float glow = 0.0;
// 창으로만 들어오는 하늘빛의 비율. 직사광에는 영향이 없다.
const float INDOOR_LIGHT = 0.55;
uniform bool outdoors = false;

void fragment() {
	vec2 uv = UV / texture_size;
	ALBEDO = texture(albedo_tex, uv, 3.0).rgb * tint;
	NORMAL_MAP = texture(normal_tex, uv).rgb;
	NORMAL_MAP_DEPTH = bump * 0.35;
	ROUGHNESS = roughness * texture(arm_tex, uv).g;
	METALLIC = metallic * 0.6;
	SPECULAR = 0.25;
	EMISSION = tint * glow;
	// 실내에서 여러 번 튕기는 빛을 감안해 완전히 검어지지 않게 한다.
	AO = mix(0.20, 1.0, texture(ao_tex, UV2).r) * (outdoors ? 1.0 : INDOOR_LIGHT);
	AO_LIGHT_AFFECT = 0.0;
}

void light() {
	float facing = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	// 해는 그림자까지 계단으로 끊고, 스치는 가로등과 네온은 거리에 따라 부드럽게 잦아들게 한다.
	float lit = LIGHT_IS_DIRECTIONAL ? toon_ramp(facing * ATTENUATION) : toon_ramp(facing) * ATTENUATION;
	DIFFUSE_LIGHT += lit * LIGHT_COLOR / PI;
	float shine = pow(clamp(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0, 1.0), mix(90.0, 12.0, ROUGHNESS));
	SPECULAR_LIGHT += smoothstep(0.45, 0.6, shine) * ATTENUATION * LIGHT_COLOR / PI * mix(0.35, 0.03, ROUGHNESS);
}
