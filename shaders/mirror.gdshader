shader_type spatial;
render_mode unshaded, shadows_disabled;

uniform sampler2D view : source_color, filter_linear;

void fragment() {
	vec2 e = pow(abs(UV * 2.0 - 1.0), vec2(9.0, 5.0));
	if (e.x + e.y > 1.0) discard;
	ALBEDO = texture(view, vec2(1.0 - UV.x, UV.y)).rgb * 0.8;
}
