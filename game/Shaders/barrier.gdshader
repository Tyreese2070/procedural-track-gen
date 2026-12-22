shader_type spatial;
render_mode cull_disabled;
// UV: metres along the lap, and up. UV2.x: 0 steel, 1 tyres, 2 concrete. UV2.y: 1 on top.

void fragment() {
	float far = smoothstep(0.1, 0.5, fwidth(UV.x) + fwidth(UV.y));
	float rail = smoothstep(0.55, 0.95, abs(fract(UV.y / 0.33) - 0.5) * 2.0);
	float post = 1.0 - step(0.06, abs(fract(UV.x / 2.0) - 0.5) * 2.0);
	vec3 steel = vec3(0.42, 0.44, 0.46) * (1.0 - mix(0.55 * max(rail, post * 0.6), 0.2, far));
	float stack = length(fract(vec2(UV.x / 0.6, UV.y / 0.25)) - 0.5);
	vec3 band = fract(UV.x / 12.0) < 0.5 ? vec3(0.50, 0.03, 0.03) : vec3(0.65);
	vec3 tyres = band * (1.0 - mix(0.6 * smoothstep(0.35, 0.5, stack), 0.25, far));
	vec3 concrete = vec3(0.50, 0.50, 0.48) * (UV.y > 0.75 && UV2.y < 0.5 ? 0.75 : 1.0);
	ALBEDO = UV2.x > 1.5 ? concrete : UV2.x > 0.5 ? tyres : steel;
	METALLIC = UV2.x < 0.5 ? 0.3 : 0.0;
	ROUGHNESS = 0.65;
}
