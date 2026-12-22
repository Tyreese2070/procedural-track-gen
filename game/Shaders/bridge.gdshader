shader_type spatial;
render_mode cull_disabled;
// Plain cast concrete, with the seams of its moulds and rain streaks. Placed by position, so it needs no UVs.
#include "surface.gdshaderinc"
uniform sampler2D concrete_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D concrete_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
varying vec3 place;
varying vec3 facing;

void vertex() {
	place = VERTEX;
	facing = NORMAL;
}

void fragment() {
	vec3 n = abs(facing);
	vec2 uv = n.y > 0.7 ? place.xz : vec2(n.x > n.z ? place.z : place.x, place.y);
	float grain = mix(1.0, detail(texture(concrete_colour, uv / 3.1).rgb, 0.235), 0.85);
	float wide = fwidth(uv.x);
	float seam = (1.0 - smoothstep(0.012, 0.012 + wide, abs(fract(uv.x / 3.0) - 0.5) * 3.0)) * (1.0 - smoothstep(0.1, 0.5, wide));
	vec3 colour = vec3(0.43, 0.42, 0.395) * grain * (0.8 + 0.3 * noise(uv * 0.5)) * (1.0 - 0.4 * seam);
	float streak = smoothstep(0.55, 0.85, noise(vec2(uv.x * 2.2, uv.y * 0.12))) * float(n.y < 0.7);
	ALBEDO = mix(colour, vec3(0.07, 0.068, 0.06), 0.45 * streak);
	ROUGHNESS = 0.9;
}
