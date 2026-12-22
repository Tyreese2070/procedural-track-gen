shader_type spatial;
#include "surface.gdshaderinc"
uniform sampler2D grass_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grass_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D forest_floor_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D forest_floor_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D sand_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D sand_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D asphalt_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform int terrain = 0; // 0 forest, 1 desert, 2 beach, 3 city
uniform float sea = -1000.0; // its height
uniform sampler2D forest : filter_linear, repeat_disable;
uniform vec4 forest_area = vec4(0.0, 0.0, 0.001, 0.001); // left, top, 1 / width, 1 / depth
varying vec3 world;
varying vec3 world_normal;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = NORMAL;
}

void fragment() {
	float away = length(VERTEX);
	float close = 1.0 - smoothstep(12.0, 110.0, away);
	vec2 at = world.xz / 2.6, wide = TURN * world.xz / 11.0;
	vec3 fine = texture(grass_colour, at).rgb, broad = texture(grass_colour, wide).rgb;
	float grain = mix(1.0, detail(fine, 0.245), 0.65) * mix(1.0, detail(broad, 0.245), 0.4);

	// Lush, dry and clover patches at several sizes, so no repeat shows from the air.
	float patches = 0.5 * noise(TURN * world.xz / 140.0) + 0.3 * noise(world.xz / 23.0) + 0.2 * noise(world.xz / 4.0);
	vec3 lush = vec3(0.040, 0.077, 0.015), dry = vec3(0.114, 0.116, 0.042);
	vec3 colour = mix(lush, dry, smoothstep(0.3, 0.85, patches)) * grain;
	float steep = smoothstep(0.04, 0.2, 1.0 - normalize(world_normal).y + 0.05 * (noise(world.xz * 0.6) - 0.5));
	colour = mix(colour, vec3(0.12, 0.088, 0.05) * grain, steep * 0.7);

	// Under the trees: old leaves and moss. Far off, where trees are no longer drawn, the treetops themselves.
	float cover = texture(forest, (world.xz - forest_area.xy) * forest_area.zw).r;
	float ragged = smoothstep(0.35, 0.65, cover + 0.45 * (noise(world.xz * 0.16) - 0.5) + 0.2 * (noise(world.xz * 0.9) - 0.5));
	vec3 litter = texture(forest_floor_colour, world.xz / 3.0).rgb, wider = texture(forest_floor_colour, TURN * world.xz / 13.0).rgb;
	float shade = mix(1.0, detail(litter, 0.198), 0.75) * mix(1.0, detail(wider, 0.198), 0.5);
	vec3 leaves = mix(vec3(0.060, 0.046, 0.026), vec3(0.036, 0.050, 0.016), smoothstep(0.3, 0.7, 0.6 * noise(world.xz / 9.0) + 0.4 * noise(world.xz / 2.3)));
	leaves = mix(leaves, litter * 0.3, 0.25) * shade;
	float treetops = smoothstep(500.0, 1500.0, away);
	leaves = mix(leaves, vec3(0.020, 0.034, 0.011) * (0.6 + 0.8 * noise(world.xz / 11.0)), treetops);
	if (terrain == 3) {
		// Streets between paved blocks. The same grid as Trackside.City.cs.
		const float BLOCK = 84.0;
		vec2 cell = abs(fract(world.xz / BLOCK) - 0.5) * BLOCK; // 42 in the middle of a street
		float street = smoothstep(33.8, 34.2, max(cell.x, cell.y)), blur = max(fwidth(world.x) + fwidth(world.z), 0.02);
		float line = 1.0 - smoothstep(0.08, 0.08 + blur, 42.0 - max(cell.x, cell.y));
		float dashes = step(0.5, fract((cell.x > cell.y ? world.z : world.x) / 6.0));
		float tar = mix(1.0, detail(texture(asphalt_colour, world.xz / 2.0).rgb, 0.050), 0.6);
		vec3 paving = vec3(0.26, 0.25, 0.235) * (0.8 + 0.3 * noise(world.xz / 5.0)) * mix(1.0, tar, 0.3);
		leaves = mix(paving, mix(vec3(0.085, 0.085, 0.088) * tar, vec3(0.5), line * dashes * (1.0 - smoothstep(0.1, 0.6, blur))), street);
	}
	colour = mix(colour, leaves, ragged);
	float sandy = 0.0;
	if (terrain == 1 || terrain == 2) {
		vec3 sand_fine = texture(sand_colour, world.xz / 4.0).rgb, sand_wide = texture(sand_colour, TURN * world.xz / 19.0).rgb;
		vec3 sand = (terrain == 1 ? vec3(0.46, 0.33, 0.20) : vec3(0.50, 0.42, 0.30)) * mix(1.0, detail(sand_fine, 0.245), 0.8) * mix(1.0, detail(sand_wide, 0.245), 0.6);
		sand *= 0.86 + 0.28 * noise(world.xz / 60.0);
		if (terrain == 1) {
			// Stony ground between the drifts.
			float stony = smoothstep(0.5, 0.75, 0.6 * noise(world.xz / 75.0) + 0.4 * noise(world.xz / 13.0));
			sand = mix(sand, vec3(0.30, 0.215, 0.14) * grain, 0.55 * stony);
			sandy = 1.0;
		} else {
			// Tough grass on the dunes, bare sand towards the sea, and wet sand at the water.
			float low = 1.0 - smoothstep(2.0, 9.0, world.y - sea);
			sandy = smoothstep(0.42, 0.58, 0.55 * noise(world.xz / 34.0 + 9.0) + 0.3 * noise(world.xz / 9.0) + 0.15 * noise(world.xz / 2.0) + 0.75 * low);
			sand *= mix(0.5, 1.0, smoothstep(0.3, 1.4, world.y - sea));
			colour *= vec3(1.75, 1.25, 1.9);
			sandy *= 1.0 - ragged;
		}
		colour = mix(colour, sand, sandy);
	}
	ALBEDO = colour;
	ROUGHNESS = 0.95;
	SPECULAR = 0.15;
	vec3 bump = mix(texture(grass_normal, at).rgb, texture(forest_floor_normal, world.xz / 3.0).rgb, terrain == 3 ? 0.0 : ragged);
	bump = mix(bump, texture(sand_normal, world.xz / 4.0).rgb, sandy);
	bump = mix(bump, vec3(0.5, 0.5, 1.0), terrain == 3 ? ragged : 0.0);
	NORMAL = bumped(world_normal, bump, 1.1 * close, VIEW_MATRIX);
}
