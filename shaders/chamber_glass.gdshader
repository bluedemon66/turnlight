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
// 温室清晨 (12-07): the sky outside. 0 = none (every other look). The sun is low in sun_dir (xz, unit): the panels
// that face it carry its peach near the horizon, the zenith stays a clear morning blue, and the low panels are
// misted over with the night's condensation, running in streaks.
uniform float sun_amount = 0.0;
uniform vec2 sun_dir = vec2(0.8, -0.6);
uniform vec3 sun_color : source_color = vec3(1.0, 0.7, 0.46);
uniform vec3 mist_tint : source_color = vec3(0.62, 0.66, 0.7);
// 最终版 (12-07), dawn only, each its own switch: drops = drops running slowly down the misted glass, each leaving a
// clear track behind it; glint = the chamber's warm light glancing off the panes that face the right way.
uniform float drops = 0.0;
uniform float glint = 0.0;
// 12-09 钢笔素描 (interface.sketchFloor): 0 = as it was. 1: the panels take a little of the paper's tone, the frame is
// gone over in ink along every panel edge (a line of uneven weight, a little off the strut now and then) and each pane
// carries a very faint diagonal hatching, its own direction per pane. UV2 holds the barycentric corner (ChamberView.BuildDome).
uniform float sketch = 0.0;
uniform float strut_half = 0.066;   // the struts' half width (ChamberView sets it with the room's size)
uniform vec3 paper_color : source_color = vec3(0.43, 0.45, 0.5);
uniform vec3 ink_color : source_color = vec3(0.02, 0.028, 0.06);
varying vec3 bary;

varying vec3 world_pos;
varying float panel_rnd;
varying vec3 to_field;   // view space, from the vertex toward the middle of the field (glint)

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	panel_rnd = hash(COLOR.rg * 37.0 + COLOR.b * 11.0);
	to_field = (VIEW_MATRIX * vec4(vec3(0.0, 1.2, 0.0) - world_pos, 0.0)).xyz;
	bary = vec3(UV2, 1.0 - UV2.x - UV2.y);
}

void fragment() {
	vec3 bw = fwidth(bary);
	vec2 duv = fwidth(UV);
	float wpp = max(length(fwidth(world_pos)) * 0.7, 1e-5);   // world units per pixel here
	float h = clamp(world_pos.y / dome_height, 0.0, 1.0);
	float fresnel = pow(1.0 - abs(dot(NORMAL, VIEW)), 2.0);
	vec3 glass = mix(low_color, high_color, pow(h, 0.8)) * (0.75 + 0.5 * panel_rnd);
	// Blurred shapes of whatever is outside, and frost creeping in from the top.
	glass += 0.018 * vnoise(vec2(world_pos.x + world_pos.z, world_pos.y) * 0.9);
	glass += vec3(0.03, 0.035, 0.045) * smoothstep(0.7, 0.92, vnoise(vec2(world_pos.x - world_pos.y * 0.6, world_pos.z) * 3.0 + panel_rnd * 30.0)) * h;
	glass += vec3(0.03, 0.04, 0.06) * fresnel;
	// The field's warm light on the low panels.
	glass += warm * warm_amount * 0.05 * exp(-world_pos.y * 0.5) * (0.6 + 0.4 * panel_rnd);
	if (sun_amount > 0.0) {
		vec2 out_dir = normalize(world_pos.xz + vec2(0.0001));
		float toward = dot(out_dir, sun_dir) * 0.5 + 0.5;
		// Sunrise: strongest low and toward the sun, a pale wash of it round half the horizon.
		float low = 1.0 - h;
		float rise = toward * toward * toward * low * sqrt(low);
		glass += sun_color * sun_amount * (0.55 * rise + 0.1 * toward * (1.0 - h)) * (0.8 + 0.4 * panel_rnd);
		// Condensation on the low glass, thinner where the sun has reached it; streaks where drops have run.
		float across = (world_pos.x + world_pos.z) * 7.0 + panel_rnd * 20.0;
		float streak = vnoise(vec2(across, world_pos.y * 0.7));
		float wet = smoothstep(0.55, 0.0, h) * (0.55 + 0.45 * panel_rnd) * (1.0 - 0.5 * rise);
		float mist = wet * sun_amount * (0.62 - 0.22 * smoothstep(0.55, 0.8, streak));
		float bead = 0.0;
		if (drops > 0.0 && wet > 0.05) {
			// One lane in three carries a drop. It creeps down (a few centimetres a second), wipes the mist behind it
			// into a clear track that slowly closes again, and catches a point of light at its head.
			float lane = floor(across * 1.3);
			float pick = hash(vec2(lane, 3.7));
			float gone = fract(world_pos.y * 0.3 + TIME * (0.012 + 0.03 * hash(vec2(lane, 9.1))) + pick * 7.0);
			float off = abs(fract(across * 1.3) - 0.5 + 0.2 * sin(world_pos.y * 11.0 + pick * 40.0));
			float on_lane = step(0.66, pick) * drops;
			float track = smoothstep(0.2, 0.08, off) * smoothstep(0.0, 0.03, gone) * (1.0 - smoothstep(0.03, 0.6, gone));
			mist *= 1.0 - 0.85 * track * on_lane;
			bead = on_lane * smoothstep(0.2, 0.06, off) * smoothstep(0.012, 0.004, abs(gone - 0.008));
		}
		glass = mix(glass, mist_tint * (0.9 + 0.2 * rise), mist);
		glass += (vec3(0.22, 0.23, 0.25) + 0.3 * sun_color * rise) * bead;
	}
	if (glint > 0.0) {
		// The warm light of the field mirrored in the glass: where a pane's reflection of the eye's ray points back at
		// the middle of the field it carries a soft warm patch, different on every pane.
		vec3 n = FRONT_FACING ? NORMAL : -NORMAL;
		float mirror = max(dot(reflect(-VIEW, n), normalize(to_field)), 0.0);
		mirror *= mirror; mirror *= mirror;
		glass += warm * glint * (0.42 * mirror * mirror + 0.1 * mirror) * (0.6 + 0.8 * panel_rnd);
	}
	if (sketch > 0.5) {
		float h_ink = 1.0 - h;
		// The glass takes the paper's hue at its own brightness (the drawing's palette, the same light).
		vec3 lw = vec3(0.3, 0.59, 0.11);
		glass = mix(glass, paper_color * dot(glass, lw) / max(dot(paper_color, lw), 0.01), 0.35);
		// Faint diagonal hatching on the pane (its own UV, so it stays on the glass), thinning toward the top.
		float ang = 0.6 + 1.9 * panel_rnd;
		vec2 dir = vec2(cos(ang), sin(ang));
		float spacing = 0.05;
		float u = dot(UV, dir) / spacing + 0.25 * vnoise(UV * 1.5 + panel_rnd * 20.0);
		float du = length(duv) / spacing;
		float idx = floor(u);
		float on = step(hash(vec2(idx, panel_rnd * 91.0)), 0.55);
		float d = abs(fract(u) - 0.5);
		float line = clamp((0.09 - d) / max(du, 1e-4) + 0.5, 0.0, 1.0) * on;
		line = mix(line, 0.09 * 0.55, smoothstep(0.2, 0.5, du));
		glass = mix(glass, ink_color, line * (0.06 + 0.05 * h_ink));
		// The frame gone over in ink: a line of 1.2–3 px just outside each strut (the strut is strut_half wide each side
		// of the panel's edge), wavering a little.
		vec3 e = bary / max(bw, vec3(1e-5));   // distance to each edge in pixels
		float wander = vnoise(world_pos.xz * 2.5 + world_pos.y * 1.7);
		float edge_px = min(e.x, min(e.y, e.z)) - strut_half / wpp - 1.2 * (wander - 0.5);
		float weight = 0.8 + 0.8 * vnoise(world_pos.xz * 1.3 - world_pos.y * 2.1 + 5.0);
		glass = mix(glass, ink_color, clamp(0.5 * weight - abs(edge_px - 0.5 * weight) + 0.5, 0.0, 1.0) * 0.55);
	}
	ALBEDO = glass;
	ALPHA = 0.96;
}
