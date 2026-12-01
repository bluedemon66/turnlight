shader_type canvas_item;
// 蓝晒试验：盖在画面上的纸纹，和四周没刷到药水的纸边。
uniform sampler2D grain : filter_linear, repeat_enable;
uniform vec2 size = vec2(1280.0, 720.0);
uniform vec3 paper : source_color = vec3(0.93, 0.905, 0.84);

uniform bool washed_stage = false;

void fragment() {
	vec2 px = UV * size;
	float n1 = texture(grain, UV * vec2(0.3, 2.6)).r;
	float n2 = texture(grain, UV * vec2(2.6, 0.3) + 0.37).r;
	float dx = min(px.x, size.x - px.x), dy = min(px.y, size.y - px.y);
	float extra = washed_stage ? 4.0 : 0.0;
	float inner = min(clamp((dx - 3.0 - n1 * (14.0 + extra) - extra) / 3.0, 0.0, 1.0), clamp((dy - 2.0 - n2 * (12.0 + extra) - extra) / 3.0, 0.0, 1.0));
	float g = texture(grain, UV * vec2(9.0, 5.0)).r;
	float streak = texture(grain, UV * vec2(0.4, 3.0) + 0.6).r;
	vec4 inside = vec4(vec3(step(0.5, g)), abs(g - 0.5) * 0.22);
	inside = mix(inside, vec4(0.03, 0.09, 0.2, 1.0), (streak - 0.5) * 0.0);
	vec4 border = vec4(paper * (0.95 + g * 0.08), 1.0);
	COLOR = mix(border, inside, inner);
}
