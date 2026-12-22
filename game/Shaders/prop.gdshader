shader_type spatial;
// Stands, buildings, boards and trucks. UV: metres across and up, or 0 to 1 on signs. UV2.x: the finish, as in PropModels.cs.
#include "surface.gdshaderinc"
uniform sampler2D signs : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D concrete_colour : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
varying flat float sideways; // buildings: 1 on their left and right walls
varying flat vec4 custom; // signs: which part of the sheet. Others: the variant, and for buildings their size.

const vec3 TEAMS[10] = {
	vec3(0.012, 0.03, 0.16), vec3(0.62, 0.17, 0.01), vec3(0.42, 0.012, 0.015), vec3(0.008, 0.16, 0.12), vec3(0.01, 0.10, 0.06),
	vec3(0.02, 0.16, 0.50), vec3(0.55, 0.55, 0.53), vec3(0.03, 0.03, 0.035), vec3(0.55, 0.38, 0.01), vec3(0.20, 0.02, 0.22)
};

void vertex() {
	custom = INSTANCE_CUSTOM;
	sideways = step(0.5, abs(NORMAL.x)) + 2.0 * step(0.5, abs(NORMAL.y));
}

// Walls of city buildings. The variant holds the style, the role of this part and the look, as in BuildingParts.cs.
void facade(vec2 uv, bool is_round, inout vec3 colour, inout float rough, inout float shine, inout vec3 glow, vec3 vertex, vec3 view, inout vec3 normal) {
	int code = int(custom.x + 0.5), style = code % 12, role = (code / 12) % 4, look = code / 48;
	vec2 at = uv * vec2(is_round ? 3.14159 * custom.y : sideways > 0.5 ? custom.z : custom.y, custom.w);
	bool office = style >= 9;
	float pick = hash(ivec2(look, 3)), shade = 0.82 + 0.3 * hash(ivec2(look, 7));
	vec3 wall = style < 4 ? mix(vec3(0.46, 0.41, 0.32), vec3(0.40, 0.33, 0.27), pick)
		: style < 7 ? mix(vec3(0.27, 0.105, 0.065), vec3(0.33, 0.20, 0.13), pick)
		: style < 9 ? mix(vec3(0.50, 0.49, 0.47), vec3(0.36, 0.38, 0.39), pick) : mix(vec3(0.09, 0.105, 0.12), vec3(0.30, 0.31, 0.31), step(0.6, pick));
	wall *= shade * (0.86 + 0.24 * noise(at * 0.4));
	rough = 0.85;
	shine = 0.3;
	if (sideways > 1.5) {
		// Roofs: gravel, darker where water stands.
		colour = vec3(0.20, 0.195, 0.185) * (0.7 + 0.5 * noise(uv * custom.yz * 0.35)) * (0.85 + 0.3 * noise(uv * custom.yz * 3.0));
		return;
	}
	float wide = max(fwidth(at.x), fwidth(at.y)), near = 1.0 - smoothstep(0.04, 0.16, wide);
	if (style >= 4 && style < 7 && role != 1 && role != 3) {
		vec2 brick = at / vec2(0.44, 0.15);
		brick.x += 0.5 * mod(floor(brick.y), 2.0);
		float fine = 1.0 - smoothstep(0.02, 0.09, wide);
		vec2 mortar = min(fract(brick), 1.0 - fract(brick)) * vec2(0.44, 0.15);
		wall *= 1.0 + 0.3 * fine * (hash(ivec2(floor(brick))) - 0.5);
		wall = mix(wall, vec3(0.33, 0.31, 0.28), 0.7 * fine * (1.0 - smoothstep(0.008, 0.014, min(mortar.x, mortar.y))));
	}
	// Rain leaves streaks below edges.
	wall *= 1.0 - 0.22 * smoothstep(0.55, 0.9, noise(vec2(at.x * 1.7, at.y * 0.09))) * float(!office);
	if (role == 2) {
		colour = style >= 4 && style < 7 ? mix(wall, vec3(0.38, 0.36, 0.32) * shade, 0.75) : wall * (office ? 1.0 : 1.08);
		return;
	}
	if (role == 3) {
		bool pane = pick > 0.5;
		colour = pane && at.y > 0.18 ? vec3(0.10, 0.14, 0.15) : wall * 1.05;
		rough = pane && at.y > 0.18 ? 0.1 : 0.8;
		return;
	}
	// Which opening this is, and how far the glass sits behind the wall.
	float floors = at.y;
	vec2 size = office ? vec2(1.5 + pick, 3.4) : style < 4 ? vec2(2.7 + 0.9 * pick, 3.4) : vec2(3.0 + pick, 3.4);
	vec2 low = office ? vec2(0.04, 0.06) : style < 4 ? vec2(0.31, 0.2) : style < 7 ? vec2(0.24, 0.26) : vec2(0.12, 0.2);
	vec2 high = vec2(1.0 - low.x, office ? 0.8 + 0.16 * step(0.4, pick) : 0.84);
	float deep = office ? 0.08 : 0.26;
	bool shop = role == 1 && at.y < 4.9;
	if (shop) {
		size = vec2(4.6, 4.9);
		low = vec2(0.05, 0.12);
		high = vec2(0.95, 0.70);
		deep = 0.35;
	} else if (role == 1) {
		floors -= 4.9;
	}
	// Whole windows only: spread them evenly over the wall.
	float span = is_round ? 3.14159 * custom.y : sideways > 0.5 ? custom.z : custom.y;
	size.x = span / max(1.0, round(span / size.x));
	vec2 grid = vec2(at.x, floors), cell = grid / size, part = fract(cell), blur = fwidth(grid) / size + 0.0005;
	ivec2 id = ivec2(floor(cell)) + ivec2(look * 37, int(sideways) * 91 + style);

	// Look into the opening at an angle: past its edge you see the side of the wall.
	vec3 px = dFdx(vertex), py = dFdy(vertex);
	vec2 ux = dFdx(grid), uy = dFdy(grid);
	float turn = ux.x * uy.y - uy.x * ux.y;
	vec3 along = normalize((px * uy.y - py * ux.y) * sign(turn)), up = normalize((py * ux.x - px * uy.x) * sign(turn));
	float facing = max(dot(view, normal), 0.12);
	vec2 behind = part - vec2(dot(view, along), dot(view, up)) / facing * deep / size * near;
	vec2 open = smoothstep(low - blur, low + blur, part) * (1.0 - smoothstep(high - blur, high + blur, part));
	vec2 seen = step(low, behind) * step(behind, high);
	float window = mix(open.x * open.y, (high.x - low.x) * (high.y - low.y), smoothstep(0.35, 0.9, max(blur.x, blur.y)));
	float room = hash(id), other = hash(id + ivec2(11, 5));
	vec3 glass = office ? mix(vec3(0.02, 0.035, 0.05), vec3(0.03, 0.055, 0.055), pick) : vec3(0.022, 0.028, 0.034);
	if (shop) {
		glass = mix(vec3(0.05, 0.045, 0.04), vec3(0.16, 0.13, 0.09), room);
		glow += glass * 0.35 * window;
	} else if (!office) {
		// Curtains at the sides, or a blind part of the way down.
		float inner = (behind.x - low.x) / (high.x - low.x), rise = (behind.y - low.y) / (high.y - low.y);
		float cloth = max(step(min(inner, 1.0 - inner), 0.24 * step(0.45, room)), step(1.0 - other * 0.7, rise) * step(0.6, other));
		glass = mix(glass, vec3(0.27, 0.255, 0.23) * (0.6 + 0.5 * other), cloth * 0.75);
	} else {
		glass = mix(glass, vec3(0.17, 0.17, 0.16), 0.55 * step(0.78, room));
	}
	// Frames, and a bar down the middle of house windows.
	vec2 rim = min(behind - low, high - behind) * size;
	float frame = 1.0 - smoothstep(0.05, 0.07 + wide, min(rim.x, rim.y));
	if (!office && !shop) {
		frame = max(frame, 1.0 - smoothstep(0.03, 0.045 + wide, abs(behind.x - 0.5) * size.x));
	}
	vec3 frames = office || shop ? vec3(0.06) : look % 2 == 0 ? vec3(0.5) : vec3(0.09, 0.075, 0.06);
	glass = mix(glass, frames, frame * near);
	float inset = seen.x * seen.y;
	vec3 inside = mix(wall * 0.5, glass, inset);
	// Sills and the shade the wall throws on the glass.
	inside *= 1.0 - 0.45 * near * inset * (1.0 - smoothstep(0.0, 0.35, (high.y - behind.y) * size.y));
	float sill = step(low.x - 0.03, part.x) * step(part.x, high.x + 0.03) * step(low.y - 0.045, part.y) * step(part.y, low.y) * float(!office && !shop);
	wall = mix(wall, vec3(0.42, 0.40, 0.36) * shade, sill * near);
	if (shop) {
		// The name board above each shop, plain colours without words.
		float board = step(0.75, part.y) * step(part.y, 0.93) * step(0.05, part.x) * step(part.x, 0.95);
		vec3 paint = room < 0.25 ? vec3(0.02, 0.09, 0.06) : room < 0.5 ? vec3(0.30, 0.03, 0.025) : room < 0.75 ? vec3(0.03, 0.05, 0.14) : vec3(0.05);
		wall = mix(wall * 0.8, paint, board);
	} else if (office) {
		wall = mix(wall, wall * 0.6, step(high.y, part.y));
	}
	if (at.y > custom.w - 0.6) {
		window = 0.0; // a plain edge along the roof
	}
	colour = mix(wall, inside, window);
	float clear = window * inset * (1.0 - frame * near);
	rough = mix(0.85, office ? 0.05 : 0.09, clear);
	shine = mix(0.3, office ? 0.95 : 0.7, clear);
	// Panes never line up exactly, which breaks up their reflections.
	normal = normalize(normal + (along * (room - 0.5) + up * (other - 0.5)) * 0.03 * clear);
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
	} else if (finish == 8) {
		facade(UV, UV2.y > 0.5, colour, ROUGHNESS, SPECULAR, EMISSION, VERTEX, VIEW, NORMAL);
	} else if (finish == 9) {
		// Rows of tiles, sized for the real length of the slope.
		vec2 at = UV * vec2(custom.y, length(vec2(custom.z * 0.5, custom.w)));
		vec2 tile = at / vec2(0.3, 0.38);
		tile.x += 0.5 * mod(floor(tile.y), 2.0);
		float fine = 1.0 - smoothstep(0.25, 0.8, max(fwidth(tile.x), fwidth(tile.y)));
		int look = int(custom.x + 0.5) / 48;
		colour = look % 3 == 0 ? vec3(0.10, 0.10, 0.11) : look % 3 == 1 ? vec3(0.24, 0.085, 0.045) : vec3(0.17, 0.10, 0.07);
		colour *= 0.8 + 0.3 * noise(at * 0.5) + 0.35 * (hash(ivec2(floor(tile))) - 0.5) * fine;
		colour *= 1.0 - 0.45 * fine * (1.0 - smoothstep(0.0, 0.18, fract(tile.y)));
		ROUGHNESS = 0.8;
	} else {
		colour *= grime;
	}
	ALBEDO = colour;
}
