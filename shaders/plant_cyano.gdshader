shader_type canvas_item;
// 蓝晒试验：植物没受光时是蓝晒印相（蓝白），受光后从根部往上显出原色，边缘带一圈金色显影线。
uniform float exposure = 0.0;   // 0 = 印相，1 = 原色
uniform float ghost = 0.0;      // 蔫 / 残骸：褪成白影
uniform float washed = 0.0;
uniform float keep_glow = 0.0;
uniform bool imprint = false;
uniform float seed = 0.0;
uniform sampler2D grain : filter_linear, repeat_enable;
uniform vec3 print_dark : source_color = vec3(0.19, 0.39, 0.61);
uniform vec3 print_pale : source_color = vec3(0.91, 0.94, 0.96);
uniform vec3 fringe_color : source_color = vec3(0.965, 0.77, 0.41);

varying vec4 tint;

void vertex() {
	tint = COLOR;
}

void fragment() {
	vec4 t = texture(TEXTURE, UV);
	float lum = dot(t.rgb, vec3(0.3, 0.59, 0.11));
	vec3 print = mix(print_dark, print_pale, clamp(lum * 1.35 + 0.12, 0.0, 1.0));
	print = mix(print, print_pale, ghost * 0.75);
	float n = texture(grain, UV * 1.3 + vec2(seed, seed * 1.7)).r;
	// 显色从根部往上：f 大致均匀铺在 0～1，exposure 是显出来的比例。
	float f = clamp((n - 0.28) * 2.2, 0.0, 1.0) * 0.45 + (1.0 - UV.y) * 0.55;
	float r = clamp((exposure * 1.12 - 0.06 - f) / 0.08 + 0.5, 0.0, 1.0) * step(0.004, exposure);
	vec3 lit = t.rgb * tint.rgb * vec3(1.06, 1.0, 0.9) + 0.03;
	float ember = smoothstep(0.75, 0.86, lum) * smoothstep(0.02, 0.16, t.r - t.b);
	print = mix(print, t.rgb, ember * keep_glow * (1.0 - ghost) * 0.45);
	vec3 col = mix(print, lit, r);
	col = mix(col, fringe_color, 4.0 * r * (1.0 - r) * 0.75);
	col = mix(col, print_pale, washed * 0.35);
	COLOR = imprint ? vec4(print_pale, t.a * tint.a) : vec4(col, t.a * tint.a * mix(1.0, 0.85, ghost));
}
