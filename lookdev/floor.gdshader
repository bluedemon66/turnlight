shader_type spatial;
// 验证场景的地面：石板、土格、光斑、支架影子、排线、边缘的雾，全部在这里算，不用贴图。
render_mode unshaded;

uniform int spot_count = 0;
uniform vec4 spots[8];       // 中心 x、z，半径 x、z
uniform vec4 spot_color[8];  // 颜色 × 亮度，a = 边缘硬度
uniform float grid_n = 5.0;
uniform float soil_half = 0.405;
uniform vec3 ambient : source_color = vec3(0.21, 0.25, 0.34);
varying vec3 wp;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) { float a = 0.5, s = 0.0; for (int i = 0; i < 4; i++) { s += a * vnoise(p); p = p * 2.03 + 7.1; a *= 0.5; } return s; }

void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	vec2 p = wp.xz;
	float dist = length(wp - CAMERA_POSITION_WORLD);
	float lod = smoothstep(16.0, 5.0, dist);            // 远处收掉细节，免得闪
	vec2 g = p + grid_n * 0.5;
	vec2 id = floor(g);
	vec2 f = fract(g) - 0.5;
	float edge = max(abs(f.x), abs(f.y));
	bool in_field = g.x >= 0.0 && g.y >= 0.0 && g.x < grid_n && g.y < grid_n;
	float aa = fwidth(edge) * 1.5;
	float soil = in_field ? smoothstep(soil_half + aa, soil_half - aa, edge) : 0.0;
	float rnd = hash(id + 3.7);

	// 石板
	// 场地外面是大一号、错缝的石板
	if (!in_field) {
		vec2 g2 = p / 2.0;
		g2.x += 0.5 * mod(floor(g2.y), 2.0);
		id = floor(g2) + 100.0;
		f = fract(g2) - 0.5;
		edge = max(abs(f.x), abs(f.y));
		rnd = hash(id + 3.7);
	}
	float grain = fbm(p * 2.3 + rnd * 20.0);
	vec3 stone = vec3(0.40, 0.43, 0.48) * (0.62 + 0.55 * grain) * (0.88 + 0.24 * rnd);
	stone = mix(stone, stone * vec3(0.8, 1.02, 0.95), smoothstep(0.55, 0.8, fbm(p * 0.9 + 31.0)));   // 一点青苔色
	float crack = smoothstep(0.022, 0.0, abs(fbm(p * 1.6 + 11.0) - 0.5)) * smoothstep(0.45, 0.7, vnoise(p * 0.7 + 5.0));
	stone *= 1.0 - 0.55 * crack * lod;
	float jw = in_field ? 1.0 : 0.5;
	float joint = smoothstep(0.5 - 0.022 * jw, 0.5 - 0.004 * jw, edge);
	stone *= 1.0 - 0.7 * joint;
	stone *= 1.0 + 0.22 * smoothstep(0.5 - 0.06 * jw, 0.5 - 0.03 * jw, edge) * (1.0 - joint) * step(f.y, 0.0);   // 石板近侧的倒角亮边

	// 土
	float clump = fbm(p * 5.0 + rnd * 40.0);
	vec3 dirt = mix(vec3(0.24, 0.15, 0.10), vec3(0.50, 0.33, 0.20), clump);
	float furrow = sin((f.y + 0.035 * vnoise(p * 4.0 + rnd * 9.0)) * 6.2832 * 5.0);
	dirt *= 0.82 + 0.2 * furrow * lod;
	float speck = vnoise(p * 34.0);
	dirt *= 0.85 + 0.3 * speck * lod;
	dirt += vec3(0.16, 0.13, 0.1) * smoothstep(0.83, 0.95, vnoise(p * 21.0 + 3.0)) * lod;   // 小石子
	float inner = soil_half - edge;
	dirt *= 0.45 + 0.55 * smoothstep(0.0, 0.11, inner);                                       // 坑沿压下来的暗
	dirt *= 1.0 - 0.3 * smoothstep(0.1, 0.0, soil_half + f.y) ;                                // 远侧坑壁的影子
	vec3 lip = stone * 1.12;
	vec3 albedo = mix(stone, dirt, soil);
	float lipmask = in_field ? smoothstep(0.022, 0.0, abs(edge - soil_half - 0.012)) : 0.0;
	albedo = mix(albedo, lip, lipmask * 0.6);

	// 光
	vec3 light = ambient * mix(1.0, 0.4, smoothstep(3.5, 12.0, length(p)));
	float pool = 0.0;
	for (int i = 0; i < spot_count; i++) {
		vec2 d = (p - spots[i].xy) / spots[i].zw;
		float r = length(d);
		float hard = spot_color[i].a;
		float w = mix(0.26, 0.025, hard);
		float core = smoothstep(1.0 + w, 1.0 - w, r);
		float halo = exp(-max(r - 0.8, 0.0) * mix(1.7, 5.0, hard)) * mix(0.5, 0.3, hard);
		// 穹顶支架落下来的影子：三个方向的细带，跟着光的位置滑动
		vec2 q = p * 0.55 + spots[i].xy * 0.35;
		float band = 0.0;
		band = max(band, smoothstep(0.035, 0.0, abs(fract(q.x) - 0.5)));
		band = max(band, smoothstep(0.035, 0.0, abs(fract(dot(q, vec2(0.5, 0.866))) - 0.5)));
		band = max(band, smoothstep(0.035, 0.0, abs(fract(dot(q, vec2(-0.5, 0.866))) - 0.5)));
		core *= 1.0 - 0.28 * band * (1.0 - hard);
		core *= 0.82 + 0.18 * smoothstep(1.0, 0.2, r);       // 中心略亮
		light += spot_color[i].rgb * (core + halo);
		pool = max(pool, core);
	}
	vec3 col = albedo * light;

	// 排线：暗处的石板上有斜的墨线，最暗处加一层交叉
	float lum = dot(col, vec3(0.33));
	float h1 = smoothstep(0.55, 0.95, sin((p.x * 0.8 + p.y) * 46.0 + 2.0 * vnoise(p * 3.0)));
	float h2 = smoothstep(0.6, 0.95, sin((p.x * 0.8 - p.y) * 46.0 + 2.0 * vnoise(p * 3.0 + 9.0)));
	float fade = smoothstep(11.0, 4.0, dist) * (1.0 - soil);
	col *= 1.0 - fade * (0.42 * h1 * smoothstep(0.11, 0.03, lum) + 0.4 * h2 * smoothstep(0.05, 0.015, lum));

	// 远处和两侧的雾
	float far = smoothstep(3.8, 9.0, length(p * vec2(1.0, 1.15)));
	float mist = far * (0.35 + 0.65 * fbm(p * 0.33 + vec2(TIME * 0.025, -TIME * 0.012)));
	col = mix(col, vec3(0.10, 0.095, 0.17), mist * 0.9);
	ALBEDO = col;
}
