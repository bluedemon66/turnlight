shader_type canvas_item;

uniform sampler2D grain : filter_linear, repeat_enable;
uniform vec2 axis_x = vec2(1.0, 0.0);
uniform vec2 axis_y = vec2(0.0, 1.0);
uniform float perspective = 0.0;
uniform float spread = 0.0;
uniform float drying = 0.0;

void fragment() {
	vec2 q = inverse(mat2(axis_x, axis_y)) * (UV * 2.0 - 1.0);
	vec2 p = q / max(0.001, 1.0 - perspective * q.y);
	float boundary = texture(grain, p * 0.44 + 0.31).r;
	float texture_wash = texture(grain, p * 0.64 + vec2(TIME * 0.004, TIME * 0.002)).r;
	float edge = length(p) + (boundary - 0.5) * 0.17 - sqrt(spread);
	float wet = (1.0 - smoothstep(-0.085, 0.018, edge)) * (1.0 - smoothstep(0.0, 0.77, drying));
	float tide = (1.0 - smoothstep(0.012, 0.045, abs(edge + 0.018))) * (1.0 - drying);
	vec3 wash = vec3(0.77, 0.83, 0.88) + (texture_wash - 0.5) * 0.10;
	COLOR = vec4(mix(wash, vec3(0.53, 0.66, 0.79), tide * 0.55),
		max(wet * (0.46 + 0.15 * texture_wash), tide * 0.28) * smoothstep(0.0, 0.12, spread));
}
