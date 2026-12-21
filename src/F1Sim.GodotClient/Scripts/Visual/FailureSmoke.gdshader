shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

// Keep each puff facing the viewer while retaining the scale of its MultiMesh slot.
void vertex() {
    float size = length(MODEL_MATRIX[0].xyz);
    MODELVIEW_MATRIX = mat4(vec4(size, 0.0, 0.0, 0.0), vec4(0.0, size, 0.0, 0.0),
        vec4(0.0, 0.0, size, 0.0), VIEW_MATRIX * MODEL_MATRIX[3]);
}

void fragment() {
    vec2 p = UV * 2.0 - 1.0;
    float eddy = sin(p.x * 9.0 + TIME * 2.2) * cos(p.y * 7.0 - TIME * 1.9);
    float density = 1.0 - smoothstep(0.02, 0.93, length(p) + 0.10 * eddy);
    ALBEDO = COLOR.rgb * (0.95 + 0.05 * eddy);
    ALPHA = COLOR.a * density;
}
