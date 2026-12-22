// Where plants change from cards to 3D models. Both sides use the same pattern, so together they always fill it.
global uniform float near_plants; // metres, 0 for never

// 0 while the 3D model is shown, 1 once only the card is.
float part_far(float away, float height) {
	float edge = near_plants * (height > 4.0 ? 1.0 : 0.6);
	return edge < 1.0 ? 1.0 : smoothstep(edge * 0.8, edge, away);
}

float dither(vec2 at) {
	return fract(52.9829189 * fract(dot(floor(at), vec2(0.06711056, 0.00583715)))) * 0.998 + 0.001;
}
