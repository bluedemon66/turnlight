shader_type canvas_item;
// 监控画面的后期：轻微色散、调色、暗角、颗粒、扫描线。
uniform sampler2D screen : hint_screen_texture, filter_linear;
float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
void fragment() {
	vec2 uv = SCREEN_UV;
	vec2 c = uv - 0.5;
	float r2 = dot(c, c);
	vec3 col;
	col.r = texture(screen, uv + c * r2 * 0.012).r;
	col.g = texture(screen, uv).g;
	col.b = texture(screen, uv - c * r2 * 0.012).b;
	float lum = dot(col, vec3(0.3, 0.59, 0.11));
	col = mix(col, col * vec3(0.9, 0.98, 1.14), 1.0 - smoothstep(0.0, 0.35, lum));   // 暗部偏蓝
	col = mix(col, col * vec3(1.06, 1.0, 0.9), smoothstep(0.4, 0.9, lum));            // 亮部偏暖
	col *= 1.0 - 0.45 * smoothstep(0.22, 0.7, r2 * 1.35 + 0.1 * c.y * c.y);
	col += (hash(uv * vec2(1280.0, 720.0) + fract(TIME) * 100.0) - 0.5) * 0.028;
	col *= 1.0 - 0.035 * sin(uv.y * 720.0 * 3.14159);
	COLOR = vec4(col, 1.0);
}
