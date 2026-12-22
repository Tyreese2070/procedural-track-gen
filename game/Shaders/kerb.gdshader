shader_type spatial;
// UV: metres along the lap, and across from the road edge.

void fragment() {
	float blur = fwidth(UV.x), stripe = abs(fract(UV.x / 3.0) - 0.5) * 3.0;
	float red = mix(smoothstep(0.75 - blur, 0.75 + blur, stripe), 0.5, smoothstep(1.0, 3.0, blur));
	// Darker grooves across the kerb, which are the ridges you feel.
	float groove = smoothstep(0.75, 0.95, abs(fract(UV.x / 0.45) - 0.5) * 2.0) * (1.0 - smoothstep(0.05, 0.2, blur));
	ALBEDO = mix(vec3(0.72), vec3(0.55, 0.025, 0.02), red) * (1.0 - 0.45 * groove);
	ROUGHNESS = 0.8;
	SPECULAR = 0.3;
}
