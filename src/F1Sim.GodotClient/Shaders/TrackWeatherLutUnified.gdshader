shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Unified Single-Pass Track Surface Shader (100% compatible with Vulkan 1.1 & OpenGL ES 3.2 — 0 Extra Draw Calls!)
// Reads a 256x1 LUT texture along UV.y (normalized spline arc-length 0..1):
//   LUT.r = Evolved Rubber Grip (0..1)
//   LUT.g = Swept Dry Racing-Line Trail (0..1)
//   LUT.b = Global Standing Water Wetness (0..1)
uniform sampler2D weather_rubber_lut : source_color, filter_linear, repeat_disable;
uniform vec4 base_asphalt_color : source_color = vec4(0.18, 0.19, 0.21, 1.0);
uniform float racing_line_center_uv : hint_range(0.2, 0.8) = 0.50;

void fragment() {
	float longitudinal_u = clamp(UV.y, 0.002, 0.998);
	vec3 lut = texture(weather_rubber_lut, vec2(longitudinal_u, 0.5)).rgb;

	float rubber_level = lut.r;
	float dry_trail = lut.g;
	float base_wetness = lut.b;

	// Transverse mask: UV.x in [0.33..0.67] spans the main asphalt ribbon
	float dist_from_line = abs(UV.x - racing_line_center_uv);
	float ideal_line_mask = 1.0 - smoothstep(0.03, 0.11, dist_from_line);
	float marbles_edge_mask = smoothstep(0.12, 0.17, dist_from_line);

	// Darken rubbered ideal line; slightly dusty/textured off-line marbles zone
	vec3 col = base_asphalt_color.rgb;
	col = mix(col, col * 0.72, rubber_level * ideal_line_mask);
	col = mix(col, col * 1.08, marbles_edge_mask * 0.35);

	// Local water film depth: dry trail sweeps water off the ideal line while off-line stays mirror-wet
	float local_wetness = base_wetness * (1.0 - 0.78 * dry_trail * ideal_line_mask);

	ALBEDO = mix(col, col * 0.58, local_wetness);
	ROUGHNESS = mix(0.84 - 0.10 * rubber_level * ideal_line_mask, 0.14, local_wetness);
	METALLIC = mix(0.02, 0.18, local_wetness);
	SPECULAR = mix(0.35, 0.85, local_wetness);
}
