shader_type spatial;
// 所有光束的体积：一个罩住整个场地的盒子，每个像素沿视线穿过每根光柱取样。
// 光柱是椭圆截面，可以斜（破口的直射光）。亮度来自视线在光里走过的长度，所以天然有体积。
render_mode unshaded, blend_add, cull_front, depth_test_disabled, shadows_disabled;

uniform int beam_count = 0;
uniform vec4 beams[8];       // 落点中心 x、z，半径 x、z
uniform vec4 beam_color[8];  // 颜色 × 亮度，a = 硬度
uniform vec4 beam_tilt[8];   // 每升高 1 的 x、z 偏移，z 分量 = 选中（1）
uniform float top = 9.0;
varying vec3 wp;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	vec3 ro = CAMERA_POSITION_WORLD;
	vec3 rd = normalize(wp - ro);
	float jitter = hash(FRAGCOORD.xy + fract(TIME) * 61.0);
	vec3 sum = vec3(0.0);
	for (int i = 0; i < beam_count; i++) {
		float hard = beam_color[i].a;
		float outer = mix(1.3, 1.04, hard);
		vec2 rr = beams[i].zw * outer;
		vec2 sh = beam_tilt[i].xy;
		// 变到「光柱是单位圆柱」的空间
		vec2 o = (vec2(ro.x - beams[i].x - sh.x * ro.y, ro.z - beams[i].y - sh.y * ro.y)) / rr;
		vec2 d = (vec2(rd.x - sh.x * rd.y, rd.z - sh.y * rd.y)) / rr;
		float a = dot(d, d), b = dot(o, d), c = dot(o, o) - 1.0;
		float disc = b * b - a * c;
		if (disc <= 0.0 || a < 1e-6) continue;
		float sq = sqrt(disc);
		float t0 = (-b - sq) / a, t1 = (-b + sq) / a;
		// 夹在地面和顶之间
		if (abs(rd.y) > 1e-5) {
			float ta = (0.0 - ro.y) / rd.y, tb = (top - ro.y) / rd.y;
			t0 = max(t0, min(ta, tb)); t1 = min(t1, max(ta, tb));
		}
		t0 = max(t0, 0.0);
		if (t1 <= t0) continue;
		const int STEPS = 12;
		float dt = (t1 - t0) / float(STEPS);
		float acc = 0.0;
		for (int s = 0; s < STEPS; s++) {
			float t = t0 + (float(s) + jitter) * dt;
			vec3 pos = ro + rd * t;
			vec2 q = (vec2(pos.x - beams[i].x - sh.x * pos.y, pos.z - beams[i].y - sh.y * pos.y)) / beams[i].zw;
			float r = length(q);
			float dens = mix(pow(smoothstep(1.18, 0.62, r), 1.3), smoothstep(1.04, 0.96, r), hard);
			// 沿光的方向不变的条纹：光穿过磨砂玻璃留下的明暗
			float rays = 0.55 + 0.9 * vnoise(q * 2.6 + vec2(TIME * 0.03, float(i) * 7.0))
				* (0.6 + 0.8 * vnoise(q * 7.0 - vec2(TIME * 0.05, 3.0)));
			float h = pos.y;
			float along = mix(0.1, 1.0, smoothstep(0.5, 3.4, h)) * (1.0 + 1.2 * exp(-h * 7.0));   // 贴地一层尘气略亮
			acc += dens * rays * along * dt;
		}
		sum += beam_color[i].rgb * acc;
	}
	ALBEDO = sum;
}
