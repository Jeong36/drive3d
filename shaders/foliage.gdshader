shader_type spatial;
render_mode cull_disabled;
#include "res://shaders/toon.gdshaderinc"

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 tint = vec3(1.0);
// 원본 재질이 텍스처 위에 섞던 색. glb로 옮길 때 빠지므로 여기서 섞는다.
uniform vec3 recolor = vec3(0.0);
uniform float recolor_amount = 0.0;
uniform vec3 translucency = vec3(0.0);
uniform float soft_normal = 0.0;
uniform float wind = 0.0;
// 이 거리까지 가면서 땅속으로 줄어든다. 0이면 끈다.
uniform float shrink_end = 0.0;
varying float shade;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float phase = dot(origin.xz, vec2(0.35, 0.21));
	float bend = VERTEX.y * VERTEX.y / (VERTEX.y + 1.0) * wind;
	VERTEX.x += bend * (sin(TIME * 1.7 + phase) + 0.4 * sin(TIME * 4.3 + phase * 3.0 + VERTEX.z * 2.0));
	if (shrink_end > 0.0) {
		float dist = distance(origin, MAIN_CAM_INV_VIEW_MATRIX[3].xyz);
		VERTEX *= 1.0 - smoothstep(shrink_end * 0.65, shrink_end, dist);
	}
	NORMAL = normalize(NORMAL + (vec3(0.0, 1.0, 0.0) + 0.5 * normalize(VERTEX + vec3(0.001, 0.0, 0.0))) * soft_normal);
	shade = 0.75 + 0.5 * fract(sin(dot(origin.xz, vec2(12.9, 78.2))) * 437.5);
}

void fragment() {
	vec4 c = texture(albedo_tex, UV);
	vec3 flat_color = texture(albedo_tex, UV, 5.0).rgb;
	c.rgb = mix(c.rgb, flat_color, 0.3);
	c.rgb = mix(c.rgb, recolor, recolor_amount);
	c.rgb = mix(vec3(dot(c.rgb, vec3(0.3, 0.6, 0.1))), c.rgb, 1.35);
	ALBEDO = c.rgb * tint * shade;
	ALPHA = c.a;
	ALPHA_SCISSOR_THRESHOLD = 0.4;
	ROUGHNESS = 0.75;
	SPECULAR = 0.25;
	BACKLIGHT = translucency * c.rgb;
}

void light() {
	float lit = toon_ramp(clamp(dot(NORMAL, LIGHT), 0.0, 1.0) * ATTENUATION);
	DIFFUSE_LIGHT += lit * LIGHT_COLOR / PI;
	DIFFUSE_LIGHT += smoothstep(0.1, 0.3, -dot(NORMAL, LIGHT)) * ATTENUATION * LIGHT_COLOR / PI * BACKLIGHT / max(ALBEDO, vec3(0.02));
}
