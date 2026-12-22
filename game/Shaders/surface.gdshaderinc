// Shared by everything that lies on the ground. Textures are laid flat over the world, so pieces always join up.
#include "noise.gdshaderinc"

// Adds a flat-laid normal map to a surface. Works in world space, then goes back to view space.
vec3 bumped(vec3 world_normal, vec3 sample_normal, float strength, mat4 view) {
	vec2 slope = (sample_normal.xy * 2.0 - 1.0) * strength;
	return normalize((view * vec4(normalize(world_normal + vec3(slope.x, 0.0, -slope.y)), 0.0)).xyz);
}

// How bright a texel is next to the texture's average, so colours can be chosen freely.
float detail(vec3 texel, float average) {
	return dot(texel, vec3(0.3, 0.55, 0.15)) / average;
}

const mat2 TURN = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
