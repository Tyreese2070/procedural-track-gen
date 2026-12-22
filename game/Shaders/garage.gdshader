shader_type spatial;
render_mode cull_disabled;
// UV: metres along the lap, and up. UV2.y: 1 on the roof.

void fragment() {
	float bay = abs(fract(UV.x / 6.0) - 0.5) * 6.0;
	bool door = UV2.y < 0.5 && bay < 2.4 && UV.y < 3.2;
	bool stripe = UV2.y < 0.5 && UV.y > 3.9 && UV.y < 4.6;
	ALBEDO = UV2.y > 0.5 ? vec3(0.33, 0.34, 0.36) : door ? vec3(0.03, 0.032, 0.036) : stripe ? vec3(0.45, 0.04, 0.04) : vec3(0.62, 0.63, 0.65);
	ROUGHNESS = 0.7;
}
