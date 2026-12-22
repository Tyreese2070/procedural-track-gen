shader_type spatial;
// The driver's helmet: a dark visor in front, and stripes in the car's colours.
varying vec3 at;

void vertex() {
	at = normalize(VERTEX);
}

void fragment() {
	float blur = max(fwidth(at.y), 0.002) * 1.5, wide = abs(atan(at.x, -at.z));
	float visor = (1.0 - smoothstep(0.24 - blur, 0.24 + blur, abs(at.y - 0.04) + 0.05 * wide)) * (1.0 - smoothstep(1.25, 1.25 + blur * 2.0, wide));
	float stripe = 1.0 - smoothstep(0.13 - blur, 0.13 + blur, abs(at.x));
	float band = 1.0 - smoothstep(0.05 - blur, 0.05 + blur, abs(at.y + 0.42));
	vec3 colour = mix(vec3(0.012, 0.03, 0.16), vec3(0.85, 0.16, 0.01), max(stripe * step(0.0, at.y), band));
	ALBEDO = mix(colour, vec3(0.012), visor);
	ROUGHNESS = mix(0.28, 0.06, visor);
	SPECULAR = mix(0.5, 0.8, visor);
}
