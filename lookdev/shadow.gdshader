shader_type spatial;
// 植物落在地上的影子：把植物图压平投在地上，取几次样糊一下。
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
uniform sampler2D tex : filter_linear_mipmap;
uniform float strength = 0.6;
void fragment() {
	vec2 px = 1.0 / vec2(textureSize(tex, 0));
	float blur = mix(9.0, 2.0, UV.y);            // 离根越远越糊
	float a = 0.0;
	for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++)
		a += texture(tex, UV + vec2(float(x), float(y)) * px * blur).a;
	a /= 25.0;
	ALBEDO = vec3(0.01, 0.015, 0.035);
	ALPHA = a * strength * mix(0.35, 1.0, UV.y);
}
