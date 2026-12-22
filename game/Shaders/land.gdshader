shader_type spatial;
#include "surface.gdshaderinc"
uniform sampler2D grass_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grass_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
varying vec3 world;
varying vec3 world_normal;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = NORMAL;
}

void fragment() {
	float away = length(VERTEX);
	float close = 1.0 - smoothstep(12.0, 110.0, away);
	vec2 at = world.xz / 2.6, wide = TURN * world.xz / 11.0;
	vec3 fine = texture(grass_colour, at).rgb, broad = texture(grass_colour, wide).rgb;
	float grain = mix(1.0, detail(fine, 0.11), 0.65) * mix(1.0, detail(broad, 0.11), 0.4);

	// Lush, dry and clover patches at several sizes, so no repeat shows from the air.
	float patches = 0.5 * noise(TURN * world.xz / 140.0) + 0.3 * noise(world.xz / 23.0) + 0.2 * noise(world.xz / 4.0);
	vec3 lush = vec3(0.034, 0.066, 0.013), dry = vec3(0.098, 0.100, 0.036);
	vec3 colour = mix(lush, dry, smoothstep(0.3, 0.85, patches)) * grain;
	float steep = smoothstep(0.04, 0.2, 1.0 - normalize(world_normal).y + 0.05 * (noise(world.xz * 0.6) - 0.5));
	colour = mix(colour, vec3(0.12, 0.088, 0.05) * grain, steep * 0.7);
	ALBEDO = colour;
	ROUGHNESS = 0.95;
	SPECULAR = 0.15;
	NORMAL = bumped(world_normal, texture(grass_normal, at).rgb, 1.1 * close, VIEW_MATRIX);
}
