shader_type spatial;
// UV: metres from the left and right road edges. UV2: speed (m/s) and gradient.
#include "noise.gdshaderinc"

uniform int mode = 0; // 0 tarmac, 1 speed, 2 elevation, 3 gradient
uniform float top_speed = 90.0;
uniform float height_range = 50.0;
varying vec3 world;

vec3 ramp(float t) {
	t = clamp(t, 0.0, 1.0);
	vec3 low = vec3(0.10, 0.22, 0.60), mid = vec3(0.10, 0.62, 0.50), high = vec3(0.98, 0.72, 0.12), top = vec3(0.85, 0.12, 0.08);
	return t < 0.33 ? mix(low, mid, t * 3.0) : t < 0.66 ? mix(mid, high, (t - 0.33) * 3.0) : mix(high, top, (t - 0.66) * 3.0);
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 colour = vec3(0.075, 0.077, 0.082) * (0.85 + 0.2 * noise(world.xz * 0.35) + 0.12 * noise(world.xz * 3.0));
	if (mode == 1) {
		colour = ramp((UV2.x / top_speed - 0.15) / 0.85);
	} else if (mode == 2) {
		colour = ramp(world.y / max(height_range, 5.0));
	} else if (mode == 3) {
		vec3 level = vec3(0.45);
		colour = UV2.y > 0.0 ? mix(level, vec3(0.85, 0.12, 0.05), min(1.0, UV2.y / 0.12)) : mix(level, vec3(0.05, 0.25, 0.85), min(1.0, -UV2.y / 0.12));
	}
	float edge = min(UV.x, UV.y), blur = max(fwidth(edge), 0.01);
	float line = smoothstep(0.1 - blur, 0.1 + blur, edge) * (1.0 - smoothstep(0.3 - blur, 0.3 + blur, edge));
	ALBEDO = mix(colour, vec3(0.85), line);
	ROUGHNESS = 0.9;
	SPECULAR = 0.25;
}
