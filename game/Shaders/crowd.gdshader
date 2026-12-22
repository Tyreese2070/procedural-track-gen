shader_type spatial;
render_mode cull_disabled;
// People sitting in rows. UV: metres along the row, and metres above the step. UV2.y: which row.
#include "noise.gdshaderinc"
varying flat float section;

const vec3 SHIRTS[8] = {
	vec3(0.50, 0.50, 0.48), vec3(0.42, 0.02, 0.02), vec3(0.60, 0.20, 0.01), vec3(0.02, 0.05, 0.22),
	vec3(0.03, 0.03, 0.03), vec3(0.03, 0.22, 0.18), vec3(0.16, 0.17, 0.18), vec3(0.50, 0.36, 0.05)
};

void vertex() {
	section = INSTANCE_CUSTOM.x;
}

void fragment() {
	const float SEAT = 0.52;
	ivec2 who = ivec2(int(floor(UV.x / SEAT)) + int(section) * 64, int(UV2.y + 0.5));
	float luck = hash(who), other = hash(who + ivec2(917, 331)), third = hash(who + ivec2(77, 1913));
	vec2 at = vec2((fract(UV.x / SEAT) - 0.5) * SEAT + 0.08 * (third - 0.5), UV.y - 0.1 * other - (luck > 0.93 ? 0.16 : 0.0));
	// Shoulders that round off into a neck, then a head.
	float body = max(abs(at.x) - 0.2 * sqrt(clamp((0.80 - at.y) / 0.14, 0.0, 1.0)), at.y - 0.80);
	float neck = max(abs(at.x) - 0.05, abs(at.y - 0.80) - 0.06);
	float head = length((at - vec2(0.03 * (other - 0.5), 0.93)) * vec2(1.25, 1.0)) - 0.115;
	bool arm = abs(abs(at.x) - 0.125) < 0.012 && at.y < 0.68;
	bool aisle = abs(abs(UV.x) - 3.75) < 0.3;
	ALPHA = (luck > 0.14 && !aisle) ? step(min(min(body, neck), head), 0.0) : 0.0;
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	vec3 skin = mix(vec3(0.42, 0.24, 0.16), vec3(0.10, 0.05, 0.03), third * third);
	vec3 shirt = SHIRTS[int(other * 7.99)] * (0.7 + 0.5 * third);
	bool cap = at.y > 0.96 && hash(who + ivec2(5, 71)) > 0.45;
	vec3 hair = mix(vec3(0.02, 0.013, 0.01), vec3(0.20, 0.12, 0.05), third * third);
	bool top = at.y > 0.98 - 0.4 * abs(at.x);
	vec3 legs = vec3(0.03, 0.04, 0.07) * (0.6 + third);
	ALBEDO = head < 0.0 ? (cap ? shirt.brg : top ? hair : skin) : body > 0.0 ? skin : at.y < 0.42 ? legs
		: shirt * (arm ? 0.45 : 0.6 + 0.4 * smoothstep(0.4, 0.75, at.y));
	ROUGHNESS = 0.95;
	SPECULAR = 0.1;
}
