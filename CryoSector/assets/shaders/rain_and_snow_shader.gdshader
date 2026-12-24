// Rain and Snow shader by Brian Smith (steampunkdemon.itch.io)
// MIT licence. Adapted for CryoSector: transparent snow, two depths, simulation time.
shader_type canvas_item;
render_mode unshaded;

uniform float time = 0.0;
uniform float density : hint_range(0.0, 1.0) = 1.0;
uniform float intensity : hint_range(0.0, 1.0) = 1.0;
uniform vec4 snow_color : source_color = vec4(0.88, 0.97, 1.0, 1.0);
uniform float slant : hint_range(-1.0, 1.0) = 0.42;

float flakes(vec2 uv, float columns, float scale) {
    float x = (uv.x - uv.y * slant) * columns;
    float column = floor(x);
    float rn = fract(sin(column * 17.31 + scale) * 4375.17);
    // Fade fixed columns in and out without moving existing flakes.
    float threshold = fract(rn * 137.91 + column * 0.37);
    float visibility = smoothstep(0.0, 0.08, density * 1.08 - threshold);
    float speed = scale * (0.075 + 0.105 * rn);
    float y = fract(uv.y + rn - time * speed);
    float width = columns * scale * (0.0008 + 0.0008 * rn);
    float length_y = scale * (0.002 + 0.003 * rn);
    return step(abs(fract(x) - 0.5), width * 0.5) * step(y, length_y)
        * visibility * (0.45 + 0.5 * rn);
}

void fragment() {
    float far_layer = flakes(UV, 360.0, 0.8);
    float near_layer = flakes(UV, 195.0, 1.35);
    COLOR = vec4(snow_color.rgb, snow_color.a * intensity * max(far_layer, near_layer));
}
