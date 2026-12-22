shader_type spatial;
render_mode cull_disabled;
#include "surface.gdshaderinc"
uniform sampler2D depth : hint_depth_texture, filter_linear_mipmap;
varying vec3 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float swell(vec2 p) {
	float t = TIME;
	return 0.55 * noise(p * 0.11 + vec2(t * 0.25, t * 0.1)) + 0.3 * noise(TURN * p * 0.31 - vec2(t * 0.35, 0.0)) + 0.15 * noise(p * 1.1 + vec2(0.0, t * 0.8));
}

void fragment() {
	// How much water lies behind this spot, along the view.
	vec4 behind = INV_PROJECTION_MATRIX * vec4(vec3(SCREEN_UV * 2.0 - 1.0, texture(depth, SCREEN_UV).r), 1.0);
	float deep = max(0.0, VERTEX.z - behind.z / behind.w);
	float away = length(VERTEX), calm = 1.0 - smoothstep(80.0, 900.0, away);
	float here = swell(world.xz), step_size = 0.6;
	vec2 slope = vec2(swell(world.xz + vec2(step_size, 0.0)) - here, swell(world.xz + vec2(0.0, step_size)) - here) / step_size;
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(vec3(-slope.x * 0.9 * (0.15 + calm), 1.0, -slope.y * 0.9 * (0.15 + calm))), 0.0)).xyz);
	float foam = (1.0 - smoothstep(0.3, 2.6, deep + 1.4 * noise(world.xz * 0.5 + TIME * 0.3))) * smoothstep(0.35, 0.6, noise(world.xz * 1.3 - TIME * 0.4));
	ALBEDO = mix(mix(vec3(0.05, 0.16, 0.15), vec3(0.008, 0.045, 0.075), smoothstep(1.0, 22.0, deep)), vec3(0.7), foam);
	ALPHA = clamp(smoothstep(0.0, 5.0, deep) * 0.95 + foam * 0.8, 0.0, 1.0);
	ROUGHNESS = mix(0.12, 0.8, foam);
	SPECULAR = 0.5;
}
