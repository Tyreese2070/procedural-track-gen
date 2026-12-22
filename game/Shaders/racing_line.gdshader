shader_type spatial;
render_mode unshaded, shadows_disabled;
// UV2: acceleration (m/s2) and speed (m/s).

void fragment() {
	vec3 brake = vec3(0.90, 0.05, 0.03), corner = vec3(1.0, 0.55, 0.02), go = vec3(0.05, 0.70, 0.12);
	ALBEDO = UV2.x < 0.0 ? mix(corner, brake, smoothstep(2.0, 9.0, -UV2.x)) : mix(corner, go, smoothstep(0.3, 1.5, UV2.x));
}
