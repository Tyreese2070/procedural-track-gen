shader_type spatial;
// UV: metres along the lap, and across from the road edge.
#include "surface.gdshaderinc"
uniform sampler2D concrete_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D concrete_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
varying vec3 world;
varying vec3 world_normal;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = NORMAL;
}

void fragment() {
	float blur = fwidth(UV.x), stripe = abs(fract(UV.x / 3.0) - 0.5) * 3.0;
	float red = mix(smoothstep(0.75 - blur, 0.75 + blur, stripe), 0.5, smoothstep(1.0, 3.0, blur));
	// Darker grooves across the kerb, which are the ridges you feel.
	float groove = smoothstep(0.75, 0.95, abs(fract(UV.x / 0.45) - 0.5) * 2.0) * (1.0 - smoothstep(0.05, 0.2, blur));
	float grain = mix(1.0, detail(texture(concrete_colour, world.xz / 1.9).rgb, 0.235), 0.8);
	vec3 paint = mix(vec3(0.66, 0.655, 0.63), vec3(0.46, 0.022, 0.018), red);
	float chipped = smoothstep(0.55, 0.8, noise(world.xz * 31.0) * 0.4 + noise(world.xz * 11.0) * 0.3 + noise(world.xz * 0.9) * 0.3);
	vec3 colour = mix(paint, vec3(0.27, 0.26, 0.24), 0.8 * chipped) * grain;
	// Tyres leave rubber on the part nearest the road.
	float rubber = 0.55 * exp(-UV.y * 1.7) * (0.4 + 0.8 * noise(vec2(UV.x * 0.12, UV.y * 5.0)));
	colour = mix(colour, vec3(0.03), clamp(rubber, 0.0, 0.7));
	ALBEDO = colour * (1.0 - 0.45 * groove);
	ROUGHNESS = 0.68;
	SPECULAR = 0.4;
	NORMAL = bumped(world_normal, texture(concrete_normal, world.xz / 1.9).rgb, 0.8 * (1.0 - smoothstep(10.0, 60.0, length(VERTEX))), VIEW_MATRIX);
}
