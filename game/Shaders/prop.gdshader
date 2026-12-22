shader_type spatial;
// Stands, buildings, boards and trucks. UV: metres across and up, or 0 to 1 on signs. UV2.x: the finish, as in PropModels.cs.
#include "surface.gdshaderinc"
uniform sampler2D signs : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D concrete_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
varying flat vec4 custom; // signs: which part of the sheet. Others: the variant.

const vec3 TEAMS[10] = {
	vec3(0.012, 0.03, 0.16), vec3(0.62, 0.17, 0.01), vec3(0.42, 0.012, 0.015), vec3(0.008, 0.16, 0.12), vec3(0.01, 0.10, 0.06),
	vec3(0.02, 0.16, 0.50), vec3(0.55, 0.55, 0.53), vec3(0.03, 0.03, 0.035), vec3(0.55, 0.38, 0.01), vec3(0.20, 0.02, 0.22)
};

void vertex() {
	custom = INSTANCE_CUSTOM;
}

void fragment() {
	int finish = int(UV2.x + 0.5);
	vec3 colour = COLOR.rgb;
	float close = 1.0 - smoothstep(0.05, 0.3, max(fwidth(UV.x), fwidth(UV.y)));
	float grime = 0.88 + 0.2 * noise(UV * 0.7 + 40.0);
	ROUGHNESS = 0.55;
	SPECULAR = 0.4;
	if (finish == 1) {
		METALLIC = 0.4;
		ROUGHNESS = 0.45;
		colour *= grime;
	} else if (finish == 2) {
		// Panes between thin frames, with some blinds down.
		vec2 pane = UV / vec2(1.5, 1.55);
		vec2 rim = min(fract(pane), 1.0 - fract(pane)) * vec2(1.5, 1.55);
		float frame = 1.0 - smoothstep(0.03, 0.05, min(rim.x, rim.y));
		colour = mix(colour, vec3(0.16, 0.155, 0.14), 0.5 * step(0.78, hash(ivec2(floor(pane)) + ivec2(int(custom.x) * 7))));
		colour = mix(colour, vec3(0.25), frame * close);
		ROUGHNESS = mix(0.06, 0.5, frame);
		SPECULAR = 0.7;
	} else if (finish == 3) {
		colour = texture(signs, custom.xy + UV * custom.zw).rgb * 0.85;
		ROUGHNESS = 0.4;
	} else if (finish == 4) {
		EMISSION = colour * 2.5;
		colour *= 0.4;
	} else if (finish == 5) {
		colour *= detail(texture(concrete_colour, UV / 3.0).rgb, 0.235) * grime;
		ROUGHNESS = 0.9;
	} else if (finish == 6) {
		float rib = fract(UV.x / 0.3);
		colour *= grime * mix(1.0, 0.72 + 0.4 * smoothstep(0.1, 0.3, rib) * (1.0 - smoothstep(0.8, 1.0, rib)), close);
	} else if (finish == 7) {
		colour = TEAMS[int(custom.x + 0.5) % 10];
		// One lighter stripe, so big sides are not plain.
		colour = mix(colour, vec3(0.6), step(abs(UV.y - 2.0), 0.12) * 0.8);
		ROUGHNESS = 0.35;
	} else {
		colour *= grime;
	}
	ALBEDO = colour;
}
