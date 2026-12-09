shader_type canvas_item;
// How a plant looks in the light (12-06, from lookdev/plant). Every plant keeps its own picture;
// only the lighting changes. lit: 0 dark … 1 strong light (0.62 normal, 0.32 weak).
// In light: warm and bright, brighter toward the top, a rim of light on the edges facing up.
// In the dark: cool, dim and half faded, with a faint cold rim. sky = 1 under a broken pane: whiter.
#include "res://shaders/feed_grade.gdshaderinc"
uniform float lit = 0.0;
uniform float sky = 0.0;
uniform vec3 light_color : source_color = vec3(1.0, 0.86, 0.62);
uniform vec3 sky_color : source_color = vec3(1.0, 0.98, 0.93);
uniform float rim_px = 7.0;     // source pixels to look up for the edge facing the light
uniform float starve = 0.0;     // darkness toward the wilt line (0..1), 1 when wilted: drained, browned
uniform float fog = 0.0;        // inside 迷雾: veiled in violet-grey
uniform float saturation = 1.0; // per species: tones down art that is brighter than the rest (窜天竹)
uniform vec3 fog_color : source_color = vec3(0.46, 0.43, 0.56);
// 三色堇 turning (12-07): the petals take the next form's picture one by one. turn_order: R = when a spot
// changes (0 first … 1 last), A = the flowers; same crop box as the two mother pictures.
uniform float turn_progress = 0.0;
uniform sampler2D turn_next : filter_linear;
uniform sampler2D turn_order : filter_linear;

void fragment() {
	vec4 t = texture(TEXTURE, UV);
	if (turn_progress > 0.001) {
		vec4 order = texture(turn_order, UV);
		float k = smoothstep(order.r, order.r + 0.06, turn_progress * 1.06) * step(0.5, order.a);
		vec4 next = texture(turn_next, UV);
		// The two forms differ in outline (the green form's seed head), so mix them premultiplied.
		vec4 m = mix(vec4(t.rgb * t.a, t.a), vec4(next.rgb * next.a, next.a), k);
		t = vec4(m.a > 0.001 ? m.rgb / m.a : m.rgb, m.a);
		t.rgb += 0.16 * 4.0 * k * (1.0 - k);   // the petal that is changing right now is a little brighter
	}
	float g0 = dot(t.rgb, vec3(0.3, 0.59, 0.11));
	t.rgb = mix(vec3(g0), t.rgb, saturation);
	// Lack of light drains colour first, then browns and dims it.
	float st = smoothstep(0.25, 1.0, starve);
	t.rgb = mix(t.rgb, vec3(g0) * vec3(0.95, 0.85, 0.68), st * 0.65) * (1.0 - 0.22 * st);
	float above = texture(TEXTURE, UV - vec2(0.0, TEXTURE_PIXEL_SIZE.y * rim_px)).a;
	float rim = t.a * (1.0 - above);
	float g = dot(t.rgb, vec3(0.3, 0.59, 0.11));
	vec3 lamp = mix(light_color, sky_color, sky);
	// Dark but readable: the stage of a plant in the dark must still show (the player picks whom to light).
	vec3 dark = mix(vec3(g), t.rgb, 0.6) * vec3(0.55, 0.64, 0.86) * 0.78;
	dark += vec3(0.2, 0.3, 0.55) * rim * 0.22;
	// 迭代 10 画面方案: on paper a plant out of the light fades to a pencil sketch (lighter, not darker); at dawn the
	// dark is milder. Default and night vision keep the dark above.
	if (look > 0.5 && look < 1.5) dark = mix(vec3(0.9, 0.87, 0.79), mix(vec3(g), t.rgb, 0.3), 0.58);
	else if (look > 1.5 && look < 2.5) dark = mix(vec3(g), t.rgb, 0.75) * vec3(0.7, 0.79, 0.95) * 0.95 + vec3(0.2, 0.3, 0.5) * rim * 0.2;
	vec3 bright = t.rgb * lamp * (1.08 + 0.4 * clamp(1.0 - UV.y, 0.0, 1.0)) * (1.0 + 0.12 * sky);
	bright += lamp * rim * (0.5 + 0.25 * sky);
	vec3 col = mix(dark, bright, clamp(lit, 0.0, 1.0));
	col = mix(col, fog_color * (0.5 + 0.6 * g0), fog * 0.45);
	COLOR = vec4(col, t.a) * COLOR;
	COLOR.rgb = feed_grade_color(COLOR.rgb);   // 迭代 5: the feed's grade, when chamber_post does not do it
}
