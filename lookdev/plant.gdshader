shader_type spatial;
// 现有植物图的受光：在光里暖而亮、顶上有一道亮边；不在光里发冷、发暗、褪色。
render_mode unshaded, cull_disabled, depth_draw_never;
uniform sampler2D tex : source_color, filter_linear_mipmap;
uniform float lit = 0.0;
uniform vec3 light_color : source_color = vec3(1.0, 0.86, 0.62);
uniform float phase = 0.0;
uniform float sway = 1.0;
void vertex() {
	float k = pow(1.0 - UV.y, 1.8);
	VERTEX.x += (sin(TIME * 1.2 + phase) * 0.018 + sin(TIME * 0.53 + phase * 2.3) * 0.012) * k * sway;
	VERTEX.y *= 1.0 + 0.012 * sin(TIME * 1.65 + phase) * sway;
}
void fragment() {
	vec4 t = texture(tex, UV);
	vec2 px = 1.0 / vec2(textureSize(tex, 0));
	float above = texture(tex, UV - vec2(0.0, px.y * 5.0)).a;
	float rim = t.a * (1.0 - above);
	float g = dot(t.rgb, vec3(0.3, 0.59, 0.11));
	vec3 dark = mix(vec3(g), t.rgb, 0.5) * vec3(0.5, 0.6, 0.84) * 0.62;
	dark += vec3(0.2, 0.3, 0.55) * rim * 0.22;
	vec3 bright = t.rgb * light_color * (0.82 + 0.3 * (1.0 - UV.y));
	bright += light_color * rim * 0.35;
	ALBEDO = mix(dark, bright, lit);
	ALPHA = t.a;
}
