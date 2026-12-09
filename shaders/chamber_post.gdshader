shader_type canvas_item;
// The camera feed's finish (12-06, from lookdev/post): slight colour fringing at the edges, cool shadows
// and warm highlights, vignette, grain and faint scan lines. Covers the chamber and the field overlay,
// not the HUD (it sits in the field layer, drawn last).
uniform sampler2D screen : hint_screen_texture, filter_linear;
// 12-07 破顶期: 0 the monitor picture of the experiment; towards 1 less of the monitor (fringing, grain, scan lines) and a warmer, fuller picture.
uniform float live = 0.0;
// 迭代 4: seconds, set by FieldOverlay every frame. A canvas shader reading the built-in time cost the Compatibility
// renderer about 25 ms a frame on the dev machine (day 12); the same value through a uniform costs nothing.
uniform float clock = 0.0;
float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
void fragment() {
	vec2 uv = SCREEN_UV;
	vec2 c = uv - 0.5;
	float r2 = dot(c, c);
	vec3 col;
	float fringe = 0.012 * (1.0 - live);
	col.r = texture(screen, uv + c * r2 * fringe).r;
	col.g = texture(screen, uv).g;
	col.b = texture(screen, uv - c * r2 * fringe).b;
	float lum = dot(col, vec3(0.3, 0.59, 0.11));
	col = mix(col, col * vec3(0.95, 0.99, 1.06), 1.0 - smoothstep(0.0, 0.35, lum));
	col = mix(col, col * vec3(1.06, 1.0, 0.9), smoothstep(0.4, 0.9, lum));
	col = mix(vec3(dot(col, vec3(0.3, 0.59, 0.11))), col, 1.0 + 0.16 * live) * mix(vec3(1.0), vec3(1.05, 1.0, 0.93), live);
	col *= 1.0 - 0.45 * smoothstep(0.22, 0.7, r2 * 1.35 + 0.1 * c.y * c.y);
	col += (hash(uv * vec2(1280.0, 720.0) + fract(clock) * 100.0) - 0.5) * 0.028 * (1.0 - 0.7 * live);
	col *= 1.0 - 0.035 * (1.0 - live) * sin(uv.y * 720.0 * 3.14159);
	COLOR = vec4(col, 1.0);
}
