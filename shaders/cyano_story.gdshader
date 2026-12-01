shader_type canvas_item;
render_mode unshaded;

uniform sampler2D grain : filter_linear, repeat_enable;
uniform float progress = 0.0;
uniform bool bleach = false;
uniform vec3 paper : source_color = vec3(0.93, 0.905, 0.84);

void fragment() {
	float grain_sample = texture(grain, UV * vec2(2.1, 1.4)).r;
	if (bleach) {
		float radius = length((UV - 0.5) * vec2(1.78, 1.0));
		float edge = radius + (grain_sample - 0.5) * 0.13 - mix(-0.11, 1.26, progress);
		float white = 1.0 - smoothstep(-0.08, 0.08, edge);
		COLOR = vec4(paper * (0.985 + 0.025 * grain_sample), white);
	} else {
		float streak = texture(grain, UV * vec2(3.6, 0.47) + 0.29).r;
		float edge = UV.y + (streak - 0.5) * 0.25 + (grain_sample - 0.5) * 0.065
			- mix(-0.23, 1.25, progress);
		float water = 1.0 - smoothstep(-0.045, 0.025, edge);
		float tide = 1.0 - smoothstep(0.006, 0.039, abs(edge));
		float settled = smoothstep(0.59, 1.0, progress);
		vec3 wet = mix(vec3(0.62, 0.76, 0.86), vec3(0.42, 0.62, 0.76), tide * 0.65);
		wet += (grain_sample - 0.5) * 0.085;
		COLOR = vec4(wet, water * mix(0.91, 1.0, settled));
	}
}
