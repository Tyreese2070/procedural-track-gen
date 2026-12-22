shader_type spatial;
render_mode cull_disabled;
// UV: metres along the lap, and up. UV2.x: 0 steel, 1 tyres, 2 concrete. UV2.y: 1 on top.
#include "surface.gdshaderinc"
uniform sampler2D concrete_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D concrete_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;

void fragment() {
	vec3 up = (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz, side = normalize(cross(NORMAL, up));
	vec2 blur = fwidth(UV);
	float grime = noise(vec2(UV.x * 0.6, UV.y * 2.0)), close = 1.0 - smoothstep(0.02, 0.12, blur.y);
	bool top = UV2.y > 0.5;
	vec3 colour;
	if (UV2.x < 0.5) {
		// Stacked steel beams, each pressed into a double wave, with bolts and overlapping ends.
		float beam = fract(UV.y / 0.32), wave = sin(beam * TAU * 2.0);
		float gap = (1.0 - smoothstep(0.03, 0.08, min(beam, 1.0 - beam))) * close;
		float joint = (1.0 - smoothstep(0.01, 0.01 + blur.x, abs(fract(UV.x / 4.0) - 0.5) * 4.0)) * (1.0 - smoothstep(0.1, 0.5, blur.x));
		float bolt = (1.0 - smoothstep(0.012, 0.02, length(vec2((fract(UV.x / 2.0) - 0.5) * 2.0, (beam - 0.5) * 0.32)))) * close;
		colour = vec3(0.40, 0.41, 0.42) * (0.82 + 0.3 * grime);
		colour = mix(colour, vec3(0.02), 0.85 * gap);
		colour *= 1.0 - 0.5 * joint - 0.4 * bolt;
		colour = mix(colour, vec3(0.16, 0.13, 0.09), 0.5 * smoothstep(0.35, 0.0, UV.y) * grime);
		if (!top) {
			NORMAL = normalize(NORMAL + up * wave * 0.75 * close);
		}
		METALLIC = 0.55;
		ROUGHNESS = 0.42 + 0.25 * grime;
	} else if (UV2.x < 1.5) {
		// Tyres behind a painted belt.
		vec3 band = fract(UV.x / 12.0) < 0.5 ? vec3(0.36, 0.018, 0.016) : vec3(0.56, 0.555, 0.54);
		float bulge = (fract(UV.x / 0.62) - 0.5) * 2.0, near = 1.0 - smoothstep(0.05, 0.3, blur.x);
		float strap = (1.0 - smoothstep(0.012, 0.012 + blur.y, abs(fract(UV.y / 0.36) - 0.5) * 0.36)) * near;
		colour = band * (0.72 + 0.4 * grime) * (1.0 - 0.45 * pow(abs(bulge), 6.0) * near) * (1.0 - 0.5 * strap);
		colour = mix(colour, vec3(0.03), 0.45 * smoothstep(0.62, 0.8, noise(vec2(UV.x * 0.35, UV.y * 9.0))));
		if (top) {
			float ring = length(vec2(bulge, 0.0));
			colour = mix(vec3(0.022), vec3(0.008), smoothstep(0.5, 0.4, ring) * near);
		} else {
			NORMAL = normalize(NORMAL + side * bulge * 0.4 * near);
		}
		ROUGHNESS = 0.75;
	} else {
		float grain = mix(1.0, detail(texture(concrete_colour, UV / 2.7).rgb, 0.235), 0.85);
		float joint = (1.0 - smoothstep(0.01, 0.01 + blur.x, abs(fract(UV.x / 4.0) - 0.5) * 4.0)) * (1.0 - smoothstep(0.1, 0.5, blur.x));
		colour = vec3(0.40, 0.39, 0.365) * grain * (0.8 + 0.3 * grime) * (1.0 - 0.6 * joint);
		colour = mix(colour, vec3(0.05), 0.4 * smoothstep(0.65, 0.85, noise(vec2(UV.x * 0.2, UV.y * 14.0))) * float(!top));
		vec2 bump = (texture(concrete_normal, UV / 2.7).xy * 2.0 - 1.0) * 0.8 * close;
		NORMAL = normalize(NORMAL + side * bump.x + up * bump.y);
		ROUGHNESS = 0.88;
	}
	ALBEDO = colour;
}
