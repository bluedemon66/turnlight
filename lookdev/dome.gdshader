shader_type spatial;
// 穹顶：三角玻璃板加支架。COLOR 是重心坐标，UV.x 是每块板的随机数。
render_mode unshaded, cull_disabled;
uniform float height = 7.0;
uniform vec3 warm : source_color = vec3(1.0, 0.72, 0.42);
uniform float warm_amount = 1.0;
varying vec3 wp;
float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	float b = min(COLOR.r, min(COLOR.g, COLOR.b));
	float fw = fwidth(b);
	float strut = 1.0 - smoothstep(0.022, 0.022 + fw * 1.5, b);
	float h = clamp(wp.y / height, 0.0, 1.0);
	float rnd = UV.x;
	// 磨砂玻璃：越往上越透一点外面的冷光，每块板深浅略有不同
	vec3 glass = mix(vec3(0.06, 0.09, 0.15), vec3(0.16, 0.24, 0.36), pow(h, 0.7));
	glass *= 0.8 + 0.4 * rnd;
	glass += 0.025 * vnoise(vec2(wp.x + wp.z, wp.y) * 1.3);                      // 外面模糊的东西
	glass += vec3(0.05, 0.07, 0.1) * (1.0 - smoothstep(0.0, 0.1, b));             // 板边的反光
	glass += vec3(0.04) * smoothstep(0.75, 0.9, vnoise(vec2(wp.x - wp.y * 0.6, wp.z) * 5.0 + rnd * 30.0)) * h;   // 霜花
	// 场地里的暖光映在低处的板上
	glass += warm * warm_amount * 0.07 * exp(-wp.y * 0.45) * (0.6 + 0.4 * rnd);
	vec3 metal = vec3(0.012, 0.018, 0.03) + vec3(0.05, 0.065, 0.09) * smoothstep(0.012, 0.0, abs(b - 0.008));
	ALBEDO = mix(glass, metal, strut);
}
