shader_type canvas_item;
// 迭代 4: the camera feed's finish without reading the screen (GraphicsQuality medium / low). Reading the screen
// (chamber_post) makes the Compatibility renderer copy the whole picture and wait for it, which on the dev machine
// cost about as much as the rest of the field layer. This one only multiplies: vignette, faint scan lines and grain,
// and the warm tint of 破顶期. No colour fringing. 迭代 5: the shadow / highlight split is back, done before this by
// the pictures' shaders (feed_grade.gdshaderinc) and the 3D's colour correction (ChamberView.SetFeedGrade).
render_mode blend_mul;
uniform float live = 0.0;
// 迭代 4: seconds, set by FieldOverlay every frame. A canvas shader reading the built-in time cost the Compatibility
// renderer about 25 ms a frame on the dev machine (day 12); the same value through a uniform costs nothing.
uniform float clock = 0.0;
// 迭代 10 画面方案 (ChamberLook.Post). The defaults are the picture as it was.
uniform float scan = 0.035;      // scan lines
uniform float grain = 0.09;      // grain
uniform float vignette = 0.45;   // how dark the corners go
uniform vec3 edge_tint = vec3(1.0);   // and in what colour
uniform float paper = 0.0;       // 1: still paper grain and blotches instead of moving grain
uniform float roll = 0.0;        // 1: a dark band rolling slowly down (night-vision feed)
float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
void fragment() {
	vec2 uv = SCREEN_UV;
	vec2 c = uv - 0.5;
	float r2 = dot(c, c);
	vec3 m = mix(vec3(1.0), vec3(1.05, 1.0, 0.93), live);
	float v = smoothstep(0.22, 0.7, r2 * 1.35 + 0.1 * c.y * c.y);
	m *= mix(vec3(1.0), edge_tint, v) * (1.0 - vignette * v);
	m *= 1.0 + (hash(uv * vec2(1280.0, 720.0) + fract(clock) * 100.0 * (1.0 - paper)) - 0.5) * grain * (1.0 - 0.7 * live);
	m *= 1.0 - scan * (1.0 - live) * sin(uv.y * 720.0 * 3.14159);
	if (paper > 0.0) {
		// Paper: soft blotches and a fine fibre that run along the sheet.
		m *= 1.0 - paper * (0.05 * vnoise(uv * vec2(7.0, 4.0)) + 0.035 * vnoise(uv * vec2(260.0, 1100.0)) + 0.025 * vnoise(uv * vec2(1400.0, 160.0)));
	}
	if (roll > 0.0) {
		// The night-vision feed: a soft dark band rolls down the picture every 14 seconds.
		float d = fract(uv.y - clock / 14.0) - 0.5;
		m *= 1.0 - roll * 0.09 * exp(-d * d / 0.004);
	}
	COLOR = vec4(m, 1.0);
}
