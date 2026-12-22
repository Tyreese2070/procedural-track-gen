shader_type spatial;
// UV: metres in from each edge. UV2.x: 0 gravel, 1 tarmac, 2 pit lane.
#include "noise.gdshaderinc"
varying vec3 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float near = 1.0 - smoothstep(20.0, 120.0, length(VERTEX));
	vec3 gravel = vec3(0.40, 0.33, 0.23) * (0.8 + 0.25 * noise(world.xz * 0.25) + 0.35 * mix(0.5, noise(world.xz * 9.0), near));
	vec3 tarmac = vec3(0.12, 0.125, 0.135) * (0.85 + 0.2 * noise(world.xz * 0.3) + 0.12 * noise(world.xz * 3.0));
	vec3 lane = vec3(0.10, 0.10, 0.105) * (0.9 + 0.2 * noise(world.xz * 0.5));
	vec3 colour = UV2.x > 1.5 ? lane : UV2.x > 0.5 ? tarmac : gravel;
	if (UV2.x > 1.5) {
		float edge = min(UV.x, UV.y), blur = max(fwidth(edge), 0.01);
		colour = mix(colour, vec3(0.8), smoothstep(0.1 - blur, 0.1 + blur, edge) * (1.0 - smoothstep(0.25 - blur, 0.25 + blur, edge)));
	}
	ALBEDO = colour;
	ROUGHNESS = 0.95;
	SPECULAR = 0.2;
}
