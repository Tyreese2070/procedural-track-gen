shader_type spatial;
#include "noise.gdshaderinc"
varying vec3 world;
varying vec3 world_normal;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = NORMAL;
}

void fragment() {
	// Soft patches at a few sizes give a sense of speed and scale without any textures.
	float near = 1.0 - smoothstep(60.0, 400.0, length(VERTEX));
	float tone = 0.5 * noise(mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * world.xz / 130.0) + 0.3 * noise(world.xz / 17.0) + 0.2 * mix(0.5, noise(world.xz / 1.3), near);
	vec3 grass = mix(vec3(0.055, 0.105, 0.025), vec3(0.13, 0.18, 0.05), tone);
	float steep = smoothstep(0.03, 0.16, 1.0 - normalize(world_normal).y);
	ALBEDO = mix(grass, vec3(0.23, 0.19, 0.11), steep * 0.6);
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
}
