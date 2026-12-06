shader_type spatial;
// Triangular dome panels (12-06 重审, after lookdev/dome): dark frosted glass, a different depth
// per panel, a little colder and lighter toward the top where the outside shows through, a thin
// reflection along each panel's edges, frost, and the warm light of the field on the low panels.
// Where beams pass through is drawn by chamber_glow (an added pass). COLOR codes the panel's centre.
render_mode blend_mix, cull_disabled, depth_draw_never, unshaded, shadows_disabled;

uniform sampler2D droplets : hint_default_black, filter_linear_mipmap, repeat_enable;   // kept for old scenes, unused
uniform float dome_height = 7.9;
uniform vec3 low_color : source_color = vec3(0.035, 0.05, 0.085);
uniform vec3 high_color : source_color = vec3(0.09, 0.13, 0.2);
uniform vec3 warm : source_color = vec3(1.0, 0.72, 0.42);
uniform float warm_amount = 0.6;
uniform vec3 entry_point = vec3(0.0, 100.0, 0.0);

varying vec3 world_pos;
varying float panel_rnd;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	panel_rnd = hash(COLOR.rg * 37.0 + COLOR.b * 11.0);
}

void fragment() {
	float h = clamp(world_pos.y / dome_height, 0.0, 1.0);
	float fresnel = pow(1.0 - abs(dot(NORMAL, VIEW)), 2.0);
	vec3 glass = mix(low_color, high_color, pow(h, 0.8)) * (0.75 + 0.5 * panel_rnd);
	// Blurred shapes of whatever is outside, and frost creeping in from the top.
	glass += 0.018 * vnoise(vec2(world_pos.x + world_pos.z, world_pos.y) * 0.9);
	glass += vec3(0.03, 0.035, 0.045) * smoothstep(0.7, 0.92, vnoise(vec2(world_pos.x - world_pos.y * 0.6, world_pos.z) * 3.0 + panel_rnd * 30.0)) * h;
	glass += vec3(0.03, 0.04, 0.06) * fresnel;
	// The field's warm light on the low panels.
	glass += warm * warm_amount * 0.05 * exp(-world_pos.y * 0.5) * (0.6 + 0.4 * panel_rnd);
	ALBEDO = glass;
	ALPHA = 0.96;
}
