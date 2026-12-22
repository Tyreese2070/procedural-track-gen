shader_type spatial;
// UV: metres in from each edge. UV2.x: 0 gravel, 1 tarmac, 2 pit lane, 3 service road.
#include "surface.gdshaderinc"
uniform sampler2D gravel_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D gravel_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D asphalt_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D asphalt_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grass_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 edge_colour = vec3(0.055, 0.076, 0.02);
varying vec3 world;
varying vec3 world_normal;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = NORMAL;
}

void fragment() {
	float close = 1.0 - smoothstep(15.0, 100.0, length(VERTEX));
	vec2 at = world.xz / 2.0, wide = TURN * world.xz / 6.7;
	float edge = min(UV.x, UV.y);
	vec3 colour, bump;
	float strength;
	if (UV2.x > 0.5) {
		float grain = mix(1.0, detail(texture(asphalt_colour, at).rgb, 0.050), 0.7) * mix(1.0, detail(texture(asphalt_colour, wide).rgb, 0.050), 0.35);
		colour = vec3(0.150, 0.150, 0.153) * grain * (0.85 + 0.3 * noise(world.xz * 0.09));
		colour *= UV2.x > 1.5 ? 0.85 : 1.0;
		// Old spins and slides.
		float slide = smoothstep(0.72, 0.86, noise((TURN * world.xz) * vec2(2.2, 0.035))) * smoothstep(0.5, 0.75, noise(world.xz * 0.03));
		colour = mix(colour, vec3(0.03), UV2.x > 1.5 ? 0.0 : 0.3 * slide);
		bump = texture(asphalt_normal, at).rgb;
		strength = 0.8;
		if (UV2.x > 1.5 && UV2.x < 2.5) {
			float blur = max(fwidth(edge), 0.01);
			float line = smoothstep(0.1 - blur, 0.1 + blur, edge) * (1.0 - smoothstep(0.25 - blur, 0.25 + blur, edge));
			colour = mix(colour, vec3(0.6), line * 0.9);
		}
	} else {
		float grain = mix(1.0, detail(texture(gravel_colour, at).rgb, 0.406), 0.95) * mix(1.0, detail(texture(gravel_colour, wide).rgb, 0.406), 0.4);
		colour = vec3(0.37, 0.305, 0.22) * grain * (0.82 + 0.36 * noise(world.xz * 0.13));
		// Raked lines.
		colour *= 1.0 - 0.10 * smoothstep(0.55, 0.9, noise(vec2(edge * 2.4, 3.0))) * close;
		bump = texture(gravel_normal, at).rgb;
		strength = 1.5;
		// Grass creeps in at the edges.
		float creep = 1.0 - smoothstep(0.1, 0.5, edge + 0.5 * (noise(world.xz * 1.7) - 0.5) + 0.35 * (noise(world.xz * 7.0) - 0.5));
		colour = mix(colour, edge_colour * detail(texture(grass_colour, at).rgb, 0.245), creep);
	}
	ALBEDO = colour;
	ROUGHNESS = 0.9;
	SPECULAR = 0.25;
	NORMAL = bumped(world_normal, bump, strength * close, VIEW_MATRIX);
}
