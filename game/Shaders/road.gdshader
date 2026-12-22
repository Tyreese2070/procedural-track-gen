shader_type spatial;
// UV: metres from the left and right road edges. UV2: speed (m/s) and gradient.
// CUSTOM0: racing line (metres from the left edge), how hard tyres work (0-1), braking (0-1), metres along the lap.
#include "surface.gdshaderinc"

uniform int mode = 0; // 0 tarmac, 1 speed, 2 elevation, 3 gradient
uniform float top_speed = 90.0;
uniform float height_range = 50.0;
uniform sampler2D asphalt_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D asphalt_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D asphalt_rough : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
varying vec3 world;
varying vec3 world_normal;
varying vec4 wear;

vec3 ramp(float t) {
	t = clamp(t, 0.0, 1.0);
	vec3 low = vec3(0.10, 0.22, 0.60), mid = vec3(0.10, 0.62, 0.50), high = vec3(0.98, 0.72, 0.12), top = vec3(0.85, 0.12, 0.08);
	return t < 0.33 ? mix(low, mid, t * 3.0) : t < 0.66 ? mix(mid, high, (t - 0.33) * 3.0) : mix(high, top, (t - 0.66) * 3.0);
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = NORMAL;
	wear = CUSTOM0;
}

void fragment() {
	float away = length(VERTEX), along = wear.w, across = UV.x, width = UV.x + UV.y;
	float close = 1.0 - smoothstep(15.0, 90.0, away);
	vec2 at = world.xz / 2.2, wide = TURN * world.xz / 7.3;
	float grain = mix(1.0, detail(texture(asphalt_colour, at).rgb, 0.055), 0.75);
	grain *= mix(1.0, detail(texture(asphalt_colour, wide).rgb, 0.055), 0.35);

	// Laid in stretches of slightly different age, in two passes that meet in a seam.
	float stretch = along / 170.0;
	float age = mix(hash(ivec2(int(floor(stretch)), 3)), hash(ivec2(int(floor(stretch)), across > width * 0.5 ? 5 : 6)), 0.3);
	float tone = 0.092 * (0.86 + 0.28 * age) * (0.88 + 0.24 * noise(world.xz * 0.11));
	float seam_blur = max(fwidth(across), 0.012);
	float wobble = 0.03 * noise(vec2(along * 0.4, 1.0));
	float seam = (1.0 - smoothstep(0.012, 0.012 + seam_blur, abs(across - width * 0.5 + wobble))) * min(1.0, 0.03 / seam_blur);
	float joint = (1.0 - smoothstep(0.02, 0.02 + fwidth(along), abs(fract(stretch + 0.5) - 0.5) * 170.0)) * min(1.0, 0.05 / max(fwidth(along), 0.001));
	vec3 colour = vec3(1.0, 0.985, 0.96) * tone * grain * (1.0 - 0.45 * max(seam * 0.6, joint));

	// Rubber: a dark band on the racing line, darkest where tyres work hardest, with a groove for each side of the car.
	float off = across - wear.x;
	float drift = 0.5 * (noise(vec2(along * 0.02, 7.0)) - 0.5);
	float band = exp(-pow((off + drift) / 2.3, 2.0));
	float grooves = exp(-pow((abs(off + drift) - 0.8) / 0.42, 2.0));
	float streaks = 0.75 + 0.5 * noise(vec2(off * 5.0, along * 0.05));
	float rubber = clamp((0.44 * band + 0.38 * grooves) * (0.42 + 0.9 * wear.y) * streaks, 0.0, 0.85);

	// Skid marks: thin pairs of streaks that start and stop in braking zones.
	float lane = floor(off / 0.34);
	float mark = smoothstep(0.62, 0.8, noise(vec2(lane * 7.7, along * 0.022))) * smoothstep(0.17, 0.1, abs(fract(off / 0.34) - 0.5) * 0.34);
	rubber = max(rubber, mark * 0.7 * smoothstep(0.15, 0.6, wear.z) * exp(-pow(off / 2.6, 2.0)) * streaks);
	colour = mix(colour, vec3(0.018, 0.018, 0.019) * mix(1.0, grain, 0.5), rubber);

	// Dust and marbles gather off line, and the edge breaks up.
	float edge = min(UV.x, UV.y), blur = max(fwidth(edge), 0.01);
	float dust = (1.0 - band) * smoothstep(0.35, 0.75, noise(world.xz * vec2(0.3)) * 0.6 + noise(world.xz * 2.1) * 0.4);
	colour = mix(colour, vec3(0.19, 0.175, 0.15), 0.16 * dust + 0.35 * (1.0 - smoothstep(0.0, 0.14, edge + 0.08 * noise(world.xz * 6.0))));

	// White lines, worn thin where cars cross them.
	float line = smoothstep(0.1 - blur, 0.1 + blur, edge) * (1.0 - smoothstep(0.25 - blur, 0.25 + blur, edge));
	float worn = 0.93 - 0.35 * smoothstep(0.5, 0.8, noise(world.xz * 9.0) * 0.6 + noise(world.xz * 0.7) * 0.4) - 0.5 * rubber;
	colour = mix(colour, vec3(0.62, 0.62, 0.6) * mix(1.0, grain, 0.25), line * worn);

	if (mode != 0) {
		vec3 level = vec3(0.45);
		vec3 shown = mode == 1 ? ramp((UV2.x / top_speed - 0.15) / 0.85)
			: mode == 2 ? ramp(world.y / max(height_range, 5.0))
			: UV2.y > 0.0 ? mix(level, vec3(0.85, 0.12, 0.05), min(1.0, UV2.y / 0.12)) : mix(level, vec3(0.05, 0.25, 0.85), min(1.0, -UV2.y / 0.12));
		colour = mix(shown, vec3(0.85), line);
	}
	ALBEDO = colour;
	ROUGHNESS = clamp(mix(0.72 + 0.35 * (texture(asphalt_rough, at).r - 0.5), 0.52, rubber), 0.3, 1.0);
	SPECULAR = 0.4;
	NORMAL = bumped(world_normal, texture(asphalt_normal, at).rgb, 0.9 * close * (1.0 - 0.5 * rubber) * (1.0 - 0.5 * line), VIEW_MATRIX);
}
