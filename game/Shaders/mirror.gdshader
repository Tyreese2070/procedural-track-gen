shader_type spatial;
render_mode unshaded;
// One view backwards serves both mirrors: each shows its own half of it, swapped left to right as in a real mirror.
uniform sampler2D view : filter_linear, repeat_disable;
uniform float half_of = 0.0; // 0 for the left mirror, 0.5 for the right one

void fragment() {
	ALBEDO = texture(view, vec2(1.0 - (UV.x * 0.5 + half_of), UV.y)).rgb * 0.92;
}
