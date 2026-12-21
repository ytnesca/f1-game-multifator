shader_type spatial;
render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Linear data, never sRGB. R = rubber, G/B = water coverage on/off the racing line.
// Repeat across the finish line so sector 255 blends continuously into sector 0.
uniform sampler2D weather_rubber_lut : filter_linear, repeat_enable;
uniform vec4 surface_color : source_color = vec4(0.18, 0.19, 0.21, 1.0);
uniform bool is_kerb = false;
uniform float kerb_cycles = 1000.0;

varying vec2 road_xz;

void vertex() {
	road_xz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

void fragment() {
	vec3 lut = texture(weather_rubber_lut, vec2(UV.y, 0.5)).rgb;
	// UV2.x is measured across the actual racing line, matching the 1.85 m
	// half-width of TrackBakedLookup.QueryGroundZeroAlloc even on banked turns.
	float line = is_kerb ? 0.0 : 1.0 - smoothstep(1.55, 2.15, abs(UV2.x));
	float water = mix(lut.b, lut.g, line);
	float rubber = lut.r * line;
	vec3 paint = vec3(0.88, 0.87, 0.82);
	vec3 color = surface_color.rgb;
	float dry_roughness = 0.84 - 0.13 * rubber;

	if (is_kerb) {
		float cycle = UV.y * kerb_cycles;
		float pixel = max(fwidth(cycle), 0.001);
		float stripe = smoothstep(0.25 - 0.5 * pixel, 0.25 + 0.5 * pixel, abs(fract(cycle) - 0.5));
		color = mix(color, paint, mix(stripe, 0.5, smoothstep(0.3, 0.8, pixel)));
		dry_roughness = 0.64;
	} else {
		// Fine aggregate fades with distance to avoid shimmer at speed.
		vec2 cell = floor(road_xz * 60.0);
		vec3 p = fract(cell.xyx * vec3(0.1031, 0.1030, 0.0973));
		p += dot(p, p.yzx + 33.33);
		float grit = fract((p.x + p.y) * p.z) - 0.5;
		float detail = 1.0 - smoothstep(0.01, 0.045, length(fwidth(road_xz)));
		color *= 1.0 - 0.35 * rubber + 0.20 * grit * detail;
		float edge_aa = max(0.005, 0.5 * fwidth(UV2.y));
		float edge = 1.0 - smoothstep(0.075 - edge_aa, 0.075 + edge_aa, abs(UV2.y - 0.12));
		color = mix(color, paint, edge * (1.0 - smoothstep(0.1, 0.6, edge_aa)));
	}

	// Rain ripples perturb the normal seen by Godot's sky and sun specular lobes.
	// The waves stay fixed to the track when the camera moves, independent of LOD.
	float near_detail = 1.0 - smoothstep(0.04, 0.20, length(fwidth(road_xz)));
	if (water > 0.0 && near_detail > 0.0) {
		vec2 phase = mat2(vec2(13.0, -6.2), vec2(5.3, 19.0)) * road_xz;
		vec2 ripple = sin(phase + TIME * vec2(2.6, -3.5)) * (0.009 * water * near_detail);
		NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX) * vec3(ripple.x, 0.0, ripple.y));
	}

	// Water is a dielectric. Darken the substrate, sharpen its environment
	// reflection and add the thin specular layer in the same opaque pass.
	ALBEDO = color * (1.0 - 0.48 * water);
	METALLIC = 0.0;
	SPECULAR = mix(0.28, 0.36, water);
	ROUGHNESS = mix(dry_roughness, 0.11, water);
	CLEARCOAT = water;
	CLEARCOAT_ROUGHNESS = mix(0.42, 0.055, water);
}
