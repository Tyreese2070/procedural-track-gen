shader_type spatial;
render_mode cull_disabled, alpha_to_coverage;
#include "noise.gdshaderinc"
uniform sampler2D blades : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D cutout : filter_linear_mipmap_anisotropic, repeat_disable;
uniform float reach = 70.0;
uniform bool dunes = false; // on the beach, only the green patches of land.gdshader carry grass
varying vec3 tone;

void vertex() {
	vec3 base = MODEL_MATRIX[3].xyz;
	float away = length(INV_VIEW_MATRIX[3].xyz - base);
	float grow = 1.0 - smoothstep(reach * 0.55, reach, away + 12.0 * INSTANCE_CUSTOM.x);
	// From above, cards would show as crosses, and the ground looks right by itself.
	grow *= 1.0 - smoothstep(0.3, 0.65, (INV_VIEW_MATRIX[3].y - base.y) / max(away, 0.1) - 0.5 / max(away, 1.0));
	if (dunes) {
		float sandy = 0.55 * noise(base.xz / 34.0 + 9.0) + 0.3 * noise(base.xz / 9.0) + 0.15 * noise(base.xz / 2.0);
		grow *= 1.0 - smoothstep(0.42, 0.5, sandy);
	}
	// Tufts sink away instead of flattening: paper-thin slivers would sparkle.
	VERTEX.y -= (1.0 - grow) * 0.17;
	// A little wind.
	VERTEX.x += (1.0 - UV.y) * 0.015 * sin(TIME * 2.2 + base.x * 0.35 + base.z * 0.2);
	// The same patches as the ground underneath, so the two blend.
	float patches = 0.5 * noise(mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * base.xz / 140.0) + 0.3 * noise(base.xz / 23.0) + 0.2 * noise(base.xz / 4.0);
	tone = mix(vec3(0.041, 0.079, 0.016), vec3(0.116, 0.118, 0.043), smoothstep(0.3, 0.85, patches));
	tone *= dunes ? vec3(1.75, 1.25, 1.9) : vec3(1.0);
	if (grow < 0.02) {
		VERTEX = vec3(0.0, -1.0, 0.0);
	}
	NORMAL = normalize((inverse(MODEL_MATRIX) * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
}

void fragment() {
	vec2 at = clamp(UV, 0.0, 1.0); // smoothing can ask for spots just outside the card
	float alpha = texture(cutout, at).r;
	vec3 photo = texture(blades, at).rgb;
	float light = dot(photo, vec3(0.3, 0.55, 0.15)) / 0.07;
	ALBEDO = tone * mix(1.0, light, 0.6) * mix(0.85, 1.2, 1.0 - at.y);
	ALPHA = clamp((alpha - 0.4) / max(fwidth(alpha), 0.0001) + 0.5, 0.0, 1.0);
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	BACKLIGHT = tone * 0.4;
	ROUGHNESS = 0.85;
	SPECULAR = 0.15;
}
