shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// The mask carries lettering only. Supplier ink and compound stripe are distinct.
uniform sampler2D lettering : filter_linear_mipmap, repeat_disable;
uniform vec4 brand_color : source_color = vec4(0.0);
uniform vec4 compound_color : source_color = vec4(1.0);
uniform vec4 rubber_color : source_color = vec4(0.105, 0.108, 0.122, 1.0);
uniform vec3 tire_condition = vec3(0.0); // wear / graining / blistering
uniform float grooves = 0.0;
uniform float rain_tread = 0.0;
varying vec3 axle;

void vertex() {
    axle = normalize(MODELVIEW_MATRIX[0].xyz);
}

float line(float distance_to_center, float half_width) {
    float aa = clamp(fwidth(distance_to_center) * 0.5, 0.001, 0.085);
    return 1.0 - smoothstep(half_width - aa, half_width + aa, abs(distance_to_center));
}

float grain(vec2 cell) {
    vec3 p = fract(vec3(cell.xyx) * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}

void fragment() {
    float x = UV.x;
    float shoulder = abs(x);
    float side = smoothstep(0.935, 0.983, shoulder);
    float r = length(UV2 - vec2(0.5)) * 2.0;
    float ring = line(r - 0.914, 0.021) + 0.7 * line(r - 0.675, 0.010);
    float logo = texture(lettering, UV2).a * brand_color.a;

    // Signed distance to each longitudinal channel, in half-width units.
    float channel = 0.0;
    float bevel = 0.0;
    if (grooves > 0.0) {
        float period = 1.68 / grooves;
        float d = (fract(x / period + 0.5 * grooves) - 0.5) * period;
        float gate = 1.0 - smoothstep(0.79, 0.84, shoulder);
        channel = gate * line(d, 0.048);
        bevel = gate * sign(d) * line(abs(d) - 0.048, 0.015);
    }
    if (rain_tread > 0.0) {
        // Two water channels and swept V-shaped evacuation cuts, wider for full wets.
        float d = shoulder - 0.36;
        float phase = fract(UV.y * 34.0 - shoulder * (0.9 + 0.48 * shoulder)) - 0.5;
        float sweep = line(phase, 0.135 * rain_tread);
        float long_cut = line(d, 0.052 * rain_tread);
        channel = max(sweep, max(long_cut, line(x, 0.024 * rain_tread)));
        bevel = sign(x * d) * line(abs(d) - 0.052 * rain_tread, 0.016)
            - sign(x * phase) * line(abs(phase) - 0.135 * rain_tread, 0.038);
    }

    // The rubber roughens and tears locally. Suppress details below one pixel.
    float wear = tire_condition.x;
    vec2 cell = vec2(x * 21.0, UV.y * 92.0);
    float detail = 1.0 - smoothstep(0.6, 2.0, length(fwidth(cell)));
    float seed = grain(floor(cell));
    float grain_mask = tire_condition.y * detail * smoothstep(0.44, 0.94, seed);
    float blister = tire_condition.z * detail * step(0.83, seed)
        * (1.0 - smoothstep(0.16, 0.45, length(fract(cell) - vec2(0.5))));
    float rough = 0.67 + 0.15 * wear + 0.12 * tire_condition.y + 0.06 * tire_condition.z;
    float tread = 1.0 - side;
    float shade = 1.0 + tread * (0.54 * wear + 0.78 * grain_mask - 0.66 * blister);
    vec3 base = rubber_color.rgb * shade * (1.0 - 0.88 * channel * tread);
    base = mix(base, compound_color.rgb, side * ring);
    ALBEDO = mix(base, brand_color.rgb, side * logo);
    ROUGHNESS = mix(rough, 0.78, side);
    SPECULAR = mix(0.38 - 0.15 * wear, 0.05, channel * tread);
    NORMAL = normalize(NORMAL + axle * tread * (0.44 * bevel + 0.14 * (grain_mask - blister)));
}
