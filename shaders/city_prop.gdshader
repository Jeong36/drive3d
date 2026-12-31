shader_type spatial;

// 자동차, 사람, 가로등처럼 색 하나로 칠하는 물건.
uniform vec3 tint : source_color = vec3(0.1);
uniform float glow = 0.0;
uniform float roughness = 0.5;
uniform bool instance_tint = false;
instance uniform vec3 paint : source_color = vec3(1.0);

void fragment() {
	vec3 c = instance_tint ? paint : tint;
	// 스스로 빛나는 부분은 다른 빛에 색이 바래지 않게 한다.
	ALBEDO = glow > 0.0 ? c * 0.1 : c;
	ROUGHNESS = roughness;
	EMISSION = c * glow;
}

void light() {
	float facing = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	DIFFUSE_LIGHT += (0.4 * smoothstep(0.06, 0.16, facing) + 0.6 * smoothstep(0.42, 0.56, facing)) * ATTENUATION * LIGHT_COLOR / PI;
	float shine = pow(clamp(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0, 1.0), mix(80.0, 8.0, ROUGHNESS));
	SPECULAR_LIGHT += shine * (1.0 - ROUGHNESS) * ATTENUATION * LIGHT_COLOR;
}
