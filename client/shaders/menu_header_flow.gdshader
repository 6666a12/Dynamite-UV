shader_type canvas_item;
render_mode unshaded;

uniform vec2 extent = vec2(1920.0, 110.0);
uniform bool flowing = true;
uniform vec4 quiet0; // center.xy, radii.zw in design pixels
uniform vec4 quiet1;
uniform vec4 quiet2;
uniform vec3 quiet_strength = vec3(0.0);
uniform float phase_time = 0.0;

float quiet(vec2 p, vec4 area, float strength) {
	return 1.0 - strength * (1.0 - smoothstep(0.52, 1.0, length((p - area.xy) / max(area.zw, vec2(1.0)))));
}

void fragment() {
	vec2 p = UV * extent;
	float v = clamp((UV.y - 0.5) / 1.2 + 0.5, 0.0, 1.0);
	// Fixed ribs. Only a short packet of light and flex travels along them.
	float slant = mix(35.0, 0.0, v) - 3.4 * sin(3.14159 * v);
	float rib = floor((p.x - slant - 16.0 + 19.5) / 39.0) * 39.0 + 16.0;
	float wave = 0.0;
	float bow = 0.0;
	if (flowing) {
		// Four-second loop; the phase stays aligned across menu pages.
		float crest = extent.x + 420.0 - fract(phase_time / 4.0) * (extent.x + 840.0);
		float d = (rib - crest) / 190.0;
		float envelope = 0.5 + 0.5 * cos(3.14159 * clamp(d / 1.9, -1.0, 1.0));
		float echo = 0.09 * (1.0 + cos(3.14159 * clamp((rib - crest - 150.0) / 115.0, -1.0, 1.0)));
		wave = min(1.0, envelope * envelope + echo);
		bow = 5.0 * wave * sin(d * 3.14159) * sin(v * 6.28318) * (1.0 - v);
	}
	float width = (7.0 + 1.5 * wave) * mix(0.8, 1.0, v);
	float edge = abs(p.x - rib - slant - bow - width * 0.5) - width * 0.5;
	float aa = max(fwidth(p.x), 0.8) * 0.65;
	float stripe = 1.0 - smoothstep(-aa, aa, edge);
	float depth = smoothstep(0.27, 0.83, v) * (1.0 - 0.55 * smoothstep(0.83, 1.0, v));
	float sides = smoothstep(0.0, 0.038, UV.x) * (1.0 - smoothstep(0.9, 1.0, UV.x));
	float weight = mix(0.48, 1.0, smoothstep(0.34, 0.64, UV.x));
	float clearance = quiet(p, quiet0, quiet_strength.x) * quiet(p, quiet1, quiet_strength.y) * quiet(p, quiet2, quiet_strength.z);
	float light = wave * 1.2;
	vec3 tint = (vec3(75.0, 121.0, 156.0) + light * vec3(13.0, 27.0, 26.0)) / 255.0;
	COLOR *= vec4(tint, stripe * depth * sides * weight * clearance * (0.17 + 0.22 * light));
}
