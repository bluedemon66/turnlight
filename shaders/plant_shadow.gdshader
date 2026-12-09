shader_type canvas_item;
#include "res://shaders/feed_grade.gdshaderinc"
// A plant's shadow on the ground (12-06, from lookdev/shadow): its picture laid flat, blurred more the
// farther from the root. The overlay draws it as a quad from the foot away from the light.
// UV.y runs from the far end (0) to the root row (v_base).
uniform float strength = 0.6;
// 迭代 4: 5 = a 5×5 blur (high), 3 = 3×3 with the same reach (medium, low).
uniform int taps = 5;
void fragment() {
	vec2 px = TEXTURE_PIXEL_SIZE;
	float blur = mix(9.0, 2.0, UV.y);
	float a = 0.0;
	if (taps >= 5) {
		for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++)
			a += texture(TEXTURE, UV + vec2(float(x), float(y)) * px * blur).a;
		a = min(a / 25.0 * 1.6, 1.0);
	} else {
		for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
			a += texture(TEXTURE, UV + vec2(float(x), float(y)) * px * blur * 1.6).a;
		a = min(a / 9.0 * 1.6, 1.0);
	}
	COLOR = vec4(0.01, 0.015, 0.035, a * COLOR.a * strength * mix(0.35, 1.0, UV.y));
	// 迭代 10 画面方案: the shadow takes the look's colour; on paper it is a lighter wash.
	if (look > 0.5) { COLOR.rgb = look_color(COLOR.rgb); if (look < 1.5) COLOR.a *= 0.55; }
}
