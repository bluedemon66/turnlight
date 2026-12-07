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
float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
void fragment() {
	vec2 uv = SCREEN_UV;
	vec2 c = uv - 0.5;
	float r2 = dot(c, c);
	vec3 m = mix(vec3(1.0), vec3(1.05, 1.0, 0.93), live);
	m *= 1.0 - 0.45 * smoothstep(0.22, 0.7, r2 * 1.35 + 0.1 * c.y * c.y);
	m *= 1.0 + (hash(uv * vec2(1280.0, 720.0) + fract(clock) * 100.0) - 0.5) * 0.09 * (1.0 - 0.7 * live);
	m *= 1.0 - 0.035 * (1.0 - live) * sin(uv.y * 720.0 * 3.14159);
	COLOR = vec4(m, 1.0);
}
