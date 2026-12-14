shader_type spatial;
render_mode unshaded, cull_disabled;
varying vec3 point;
void vertex() {
	point = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}
void fragment() {
	vec2 p = point.xz;
	float sheen = exp(-0.022 * dot(p-vec2(4.,3.), p-vec2(4.,3.)));
	vec2 grid = abs(fract((p+0.5)*0.75)-0.5);
	float line = 1.0-smoothstep(0.0, 0.006, min(grid.x,grid.y));
	float radius = length(p * vec2(1.04,0.91));
	float rim = 1.0 - smoothstep(0.013, 0.025, abs(radius - 3.40));
	float inner = 1.0 - smoothstep(0.0, 0.009, abs(radius - 3.32));
	float stripe = 1.0 - smoothstep(0.14,0.16,abs(p.x + 3.9));
	vec3 col = mix(vec3(0.039,0.079,0.104), vec3(0.29,0.39,0.43), sheen);
	col += (rim*0.32+inner*0.17+stripe*0.16)*(vec3(0.57,0.78,0.78));
	col *= 1.0 - line*0.21;
	col += 0.007*fract(sin(dot(floor(p*210.0), vec2(15.57,72.59))) * 12813.0);
	ALBEDO = col;
}
