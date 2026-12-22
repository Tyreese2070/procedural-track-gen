shader_type spatial;
render_mode cull_disabled, depth_draw_never;
// Wire mesh with posts and cables. UV: metres along the lap, and metres above the foot of the barrier.

// How much of a line covers this pixel, fading to its average when far away.
float line(float at, float pitch, float width, float blur) {
	float away = abs(fract(at / pitch + 0.5) - 0.5) * pitch;
	float sharp = 1.0 - smoothstep(width * 0.5, width * 0.5 + blur, away);
	return mix(sharp, width / pitch, smoothstep(0.25, 0.6, blur / pitch));
}

void fragment() {
	vec2 blur = max(fwidth(UV), vec2(0.0005));
	float post = line(UV.x, 4.0, 0.11, blur.x);
	float cable = line(UV.y - 0.05, 0.6, 0.022, blur.y);
	float wire = max(line(UV.x + UV.y, 0.09, 0.006, blur.x + blur.y), line(UV.x - UV.y, 0.09, 0.006, blur.x + blur.y));
	ALPHA = clamp(max(post, max(cable * 0.9, wire * 0.8)), 0.0, 1.0);
	ALBEDO = mix(vec3(0.30, 0.31, 0.32), vec3(0.20, 0.21, 0.215), post);
	METALLIC = 0.3;
	ROUGHNESS = 0.5;
}
