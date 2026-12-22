shader_type spatial;
render_mode cull_disabled, alpha_to_coverage;
// The 3D version of a plant, close to the camera. Further away it dissolves into its card, which plant.gdshader draws.
// INSTANCE_CUSTOM: middle as a share of the height, tint (0-1). COLOR: how much daylight reaches this spot.
#include "near.gdshaderinc"

uniform sampler2D leaves : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D bark : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool leafy = true;
uniform vec3 tone = vec3(1.0);
uniform float height = 1.0; // of the model itself

varying flat float gone;
varying flat float tint;

void vertex() {
	float tall = height * length(MODEL_MATRIX[1].xyz);
	gone = part_far(length(INV_VIEW_MATRIX[3].xyz - MODEL_MATRIX[3].xyz - vec3(0.0, INSTANCE_CUSTOM.x * tall, 0.0)), tall);
	tint = INSTANCE_CUSTOM.y;
}

void fragment() {
	if (gone > dither(FRAGCOORD.xy)) {
		discard;
	}
	vec3 colour;
	if (leafy) {
		vec4 leaf = texture(leaves, UV);
		// Smaller copies of the picture are blurrier, which would thin the leaves out.
		vec2 size = vec2(textureSize(leaves, 0));
		float shrink = max(0.0, 0.5 * log2(max(dot(dFdx(UV) * size, dFdx(UV) * size), dot(dFdy(UV) * size, dFdy(UV) * size))));
		ALPHA = smoothstep(0.25, 0.7, leaf.a * (1.0 + 0.2 * min(shrink, 5.0)));
		ALPHA_SCISSOR_THRESHOLD = 0.35;
		colour = leaf.rgb * COLOR.r * mix(vec3(0.78, 0.84, 0.86), vec3(1.14, 1.06, 0.88), tint) * tone;
		BACKLIGHT = colour * vec3(0.5, 0.55, 0.25);
		// Both sides of a leaf face the way its part of the crown does.
		NORMAL = FRONT_FACING ? NORMAL : -NORMAL;
	} else {
		colour = texture(bark, UV).rgb * COLOR.r * tone;
	}
	ALBEDO = colour * 1.3;
	ROUGHNESS = 0.85;
	SPECULAR = 0.12;
}
