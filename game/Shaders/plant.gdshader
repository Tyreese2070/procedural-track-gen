shader_type spatial;
render_mode cull_disabled, alpha_to_coverage;
// A card that turns to the camera and shows the plant's photo taken from that direction, lit by the scene's own light.
// INSTANCE_CUSTOM: which plant, which way it faces (radians), tint (0-1), 1 when it may be left out far away.
#include "noise.gdshaderinc"
#include "near.gdshaderinc"

uniform sampler2DArray colours : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2DArray alphas : filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2DArray normals : filter_linear_mipmap, repeat_disable;
uniform vec3 sun = vec3(0.0, 1.0, 0.0); // towards the sun
uniform float extra_until = 700.0;
// Per plant, as shares of its height: card size and middle.
uniform vec2 sizes[9];

varying flat vec3 frames; // the two nearest photos across, and how far between them
varying flat vec4 look; // plant, row, turn, tint
varying flat float reach;
varying flat float shown; // less than 1 where the 3D model takes over

const vec2 SHEET = vec2(8.0, 4.0);

void vertex() {
	int kind = int(INSTANCE_CUSTOM.x + 0.5);
	float height = length(MODEL_MATRIX[1].xyz);
	vec3 base = MODEL_MATRIX[3].xyz;
	vec3 middle = base + vec3(0.0, sizes[kind].y * height - 0.25, 0.0);
	bool flat_view = PROJECTION_MATRIX[3][3] > 0.5; // the sun's own view, when it draws shadows
	vec3 gap = flat_view ? INV_VIEW_MATRIX[2].xyz : INV_VIEW_MATRIX[3].xyz - middle;
	float away = flat_view ? 0.0 : length(gap);
	shown = flat_view ? 1.0 : part_far(length(gap + vec3(0.0, -0.25, 0.0)), height);
	vec3 to = normalize(gap);

	float up = clamp(degrees(asin(clamp(to.y, -1.0, 1.0))), 0.0, 76.0);
	float row = clamp(round((up - 5.0) / 23.7), 0.0, 3.0);
	float around = atan(-to.z, to.x) - INSTANCE_CUSTOM.y;
	float across = fract(around / TAU) * SHEET.x;
	frames = vec3(floor(across), mod(floor(across) + 1.0, SHEET.x), flat_view ? step(0.5, fract(across)) : fract(across));
	look = vec4(float(kind), row, INSTANCE_CUSTOM.y, INSTANCE_CUSTOM.z);

	vec3 level = normalize(vec3(to.x, 0.0, to.z) + vec3(0.0001, 0.0, 0.0));
	vec3 facing = level * cos(radians(up)) + vec3(0.0, sin(radians(up)), 0.0);
	vec3 right = normalize(cross(vec3(0.0, 1.0, 0.0), level));
	vec3 top = cross(facing, right);
	reach = sizes[kind].x * height;

	// Far away, a third of the woods stands in for all of it: the rest shrink away and those left grow broader.
	float fade = smoothstep(extra_until * 0.75, extra_until, away);
	float broad = INSTANCE_CUSTOM.w > 0.5 ? 1.0 - fade : 1.0 + 0.25 * fade;
	vec3 at = middle + (right * (UV.x - 0.5) * broad + top * (0.5 - UV.y) * (INSTANCE_CUSTOM.w > 0.5 ? broad : 1.0)) * reach;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(at, 1.0)).xyz;
	NORMAL = normalize((inverse(MODEL_MATRIX) * vec4(facing, 0.0)).xyz);
}

void fragment() {
	if (shown <= dither(FRAGCOORD.xy)) {
		discard;
	}
	vec2 cell = vec2(1.0) / SHEET, inside = clamp(UV, 0.004, 0.996);
	vec3 a = vec3((vec2(frames.x, look.y) + inside) * cell, look.x), b = vec3((vec2(frames.y, look.y) + inside) * cell, look.x);
	vec2 dx = dFdx(UV) * cell, dy = dFdy(UV) * cell;
	float part = smoothstep(0.3, 0.7, frames.z);
	float alpha_a = part < 0.999 ? textureGrad(alphas, a, dx, dy).r * (1.0 - part) : 0.0;
	float alpha_b = part > 0.001 ? textureGrad(alphas, b, dx, dy).r * part : 0.0;
	float alpha = alpha_a + alpha_b;

	// Small, distant plants would thin out as their photo shrinks, so make up for that.
	vec2 texels = vec2(textureSize(alphas, 0).xy);
	float shrink = max(0.0, 0.5 * log2(max(dot(dx * texels, dx * texels), dot(dy * texels, dy * texels))));
	alpha *= 1.0 + 0.13 * min(shrink, 5.0);
	alpha = smoothstep(0.22, 0.72, alpha);
	if (alpha < 0.05) {
		discard;
	}

	float share = alpha_b / max(alpha_a + alpha_b, 0.0001);
	vec3 colour = mix(textureGrad(colours, a, dx, dy).rgb, textureGrad(colours, b, dx, dy).rgb, share);
	vec3 n = mix(textureGrad(normals, a, dx, dy).rgb, textureGrad(normals, b, dx, dy).rgb, share) * 2.0 - 1.0;
	float c = cos(look.z), s = sin(look.z);
	n = vec3(n.x * c - n.y * s, n.x * s + n.y * c, n.z);
	NORMAL = normalize((VIEW_MATRIX * vec4(n.x, n.z, -n.y, 0.0)).xyz);

	colour *= mix(vec3(0.78, 0.84, 0.86), vec3(1.14, 1.06, 0.88), look.w);
	colour *= look.x > 3.5 ? vec3(0.42, 0.56, 0.52) : vec3(1.0); // broadleaf photos are yellower than European woods
	ALBEDO = colour * 1.3;
	BACKLIGHT = colour * vec3(0.5, 0.55, 0.25);
	ROUGHNESS = 0.8;
	SPECULAR = 0.12;
	ALPHA = alpha;
	ALPHA_SCISSOR_THRESHOLD = 0.35;
	// Take shadows from in front of the card, or it would shade itself.
	LIGHT_VERTEX = VERTEX + (VIEW_MATRIX * vec4(sun, 0.0)).xyz * reach * 0.35;
}
