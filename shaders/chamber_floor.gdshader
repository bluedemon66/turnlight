shader_type spatial;
// Chamber floor, pit walls and soil, all computed here (12-06: the lookdev approach, no tiled textures):
// stone slabs, each different; soil with clumps, furrows and pebbles, darker under the pit lip; ink
// hatching in the darkest stone; mist far out. surface = 0 stone (plate and pit walls), 1 soil.
// Light: every pool comes from the rules' light tiers. light_map holds one texel per cell (R: tier of
// the cell 0..1, G: under a broken pane, B: lantern light, A: fern light), so a pool is bright only on
// a lit cell; past its rim only a faint halo reaches the stone and less still the next soil.
// Lamp footprints keep their soft ellipse shape (penumbra, brighter middle) and slide smoothly.
// Dome struts throw shadows projected from the unseen lamp every frame.
render_mode cull_disabled, unshaded;

uniform float surface = 0.0;
uniform float clip_radius = 100.0;
uniform float clip_xscale = 1.0;
uniform vec3 ambient : source_color = vec3(0.2, 0.22, 0.28);
// 温室清晨 (12-07): 0 = off. The low sun rakes the floor from dawn_dir (xz, unit): the ambient light is warm toward
// it and cool away from it, and the dome's frame lies across the floor in long soft bars. Only the ambient is
// touched, so the cells the lamp lights keep all their light and stand out more against the barred floor.
uniform float dawn = 0.0;
uniform vec2 dawn_dir = vec2(0.8, -0.6);

uniform vec2 beam_center = vec2(0.0);
uniform vec2 beam_axis = vec2(1.0, 0.0);
uniform vec2 beam_half = vec2(1.0, 0.5);
uniform vec2 aux_centers[2];
uniform int aux_count = 0;
uniform int selected_beam = -1;          // 0 main, 1.. auxiliary; -1 shows no outline
uniform vec3 beam_color : source_color = vec3(1.0, 0.8, 0.52);
uniform float beam_energy = 1.75;
uniform float aux_energy = 1.5;
uniform vec3 lamp_position = vec3(0.0, 12.0, -1.0);

uniform sampler2D light_map : filter_nearest, repeat_disable;
uniform float grid_size = 5.0;
uniform vec3 sky_color : source_color = vec3(1.0, 0.97, 0.9);
uniform float sky_energy = 2.0;
uniform vec3 lantern_color : source_color = vec3(1.0, 0.66, 0.3);
uniform float lantern_energy = 0.8;
uniform vec3 fern_color : source_color = vec3(0.95, 0.97, 0.84);
uniform float fern_energy = 1.4;
uniform vec3 select_color : source_color = vec3(1.0, 0.8, 0.36);
uniform vec3 mist_color : source_color = vec3(0.1, 0.095, 0.17);
// 迷雾 (the fog pressure): x, z of the vent's area centre, radius, amount (warning ≈ 0.3, covering 1).
uniform vec4 fog_areas[4];
uniform int fog_count = 0;
uniform vec3 fog_color : source_color = vec3(0.4, 0.37, 0.5);
// 黄形挡雾: plant cells whose own cell and four neighbours the fog does not touch.
uniform vec2 shields[8];
uniform int shield_count = 0;
uniform vec3 shield_color : source_color = vec3(1.0, 0.82, 0.4);

// 迭代 4 (GraphicsQuality): 2 high (as before), 1 medium (moss and grain one octave less), 0 low (two less).
uniform int detail = 2;

const int MAX_SEGMENTS = 48;
uniform vec4 shadow_segments[MAX_SEGMENTS];
uniform int shadow_count = 0;
uniform float shadow_width = 0.06;

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

#include "res://shaders/floor_noise.gdshaderinc"

// 迭代 5: the unchanging noise of the plate and the soil, baked once per field size (chamber_floor_bake,
// ChamberView.BakeFloor). Until it is ready (the first frame of a field) the noise is computed here as before.
uniform bool use_baked = false;
uniform sampler2D baked_stone : filter_linear_mipmap, repeat_disable;
uniform sampler2D baked_soil : filter_linear_mipmap, repeat_disable;
uniform vec2 stone_extent = vec2(10.0);
uniform float soil_extent = 2.5;

int oct_mist() { return detail >= 2 ? 4 : 2; }

// ---- light ----------------------------------------------------------------------------

float footprint_r(vec2 p) {
	vec2 d = p - beam_center;
	vec2 q = vec2(dot(d, beam_axis), dot(d, vec2(-beam_axis.y, beam_axis.x))) / beam_half;
	return pow(pow(abs(q.x), 2.4) + pow(abs(q.y), 2.4), 1.0 / 2.4);
}

// Penumbra and a brighter middle.
float pool(float r) {
	return smoothstep(1.2, 0.82, r) * (0.82 + 0.18 * smoothstep(1.0, 0.2, r));
}
float halo(float r) { return exp(-max(r - 0.8, 0.0) * 2.2) * 0.3; }
float ring(float r) { return smoothstep(0.86, 0.95, r) * (1.0 - smoothstep(0.98, 1.06, r)); }

float segment_distance(vec2 p, vec2 a, vec2 b) {
	vec2 ab = b - a;
	float t = clamp(dot(p - a, ab) / max(dot(ab, ab), 1e-5), 0.0, 1.0);
	return length(p - a - ab * t);
}

float strut_shadow(vec2 p) {
	float shade = 0.0;
	for (int i = 0; i < MAX_SEGMENTS; i++) {
		if (i >= shadow_count) break;
		vec4 s = shadow_segments[i];
		float d = segment_distance(p, s.xy, s.zw);
		shade = max(shade, 1.0 - smoothstep(shadow_width * 0.3, shadow_width, d));
	}
	return shade;
}

vec4 cell_texel(ivec2 c) {
	int n = int(grid_size);
	if (c.x < 0 || c.y < 0 || c.x >= n || c.y >= n) return vec4(0.0);
	return texelFetch(light_map, c, 0);
}

// Per-cell light values at p, constant inside a cell and blended only across the stone between pits.
vec4 cells_at(vec2 p, vec4 s) {
	vec2 g = p + grid_size * 0.5 - 0.5;
	vec2 i = floor(g);
	vec2 f = g - i;
	ivec2 c = ivec2(i);
	vec4 a = cell_texel(c), b = cell_texel(c + ivec2(1, 0));
	vec4 d = cell_texel(c + ivec2(0, 1)), e = cell_texel(c + ivec2(1, 1));
	vec4 wx = smoothstep(vec4(0.5) - s, vec4(0.5) + s, vec4(f.x));
	vec4 wy = smoothstep(vec4(0.5) - s, vec4(0.5) + s, vec4(f.y));
	return mix(mix(a, b, wx), mix(d, e, wx), wy);
}

// ---- materials ------------------------------------------------------------------------

vec3 stone_at(vec2 p, float lod, bool plate, out float outside) {
	vec2 id, f; float jw; bool in_field;
	slab_at(p, grid_size, id, f, jw, in_field);
	float edge = max(abs(f.x), abs(f.y));
	float rnd = hash(id + 3.7);
	vec2 buv = p / stone_extent * 0.5 + 0.5;
	float grain, moss, crack_mask, crack_d = 1.0;
	vec4 b = texture(baked_stone, buv);   // sampled outside the branch (mipmaps need it)
	if (use_baked && plate && all(greaterThan(buv, vec2(0.0))) && all(lessThan(buv, vec2(1.0)))) {
		// 迭代 5: the baked noise (same values; filtered, so a little softer right under the camera).
		grain = b.r; moss = b.g; crack_d = b.b * 0.25; crack_mask = smoothstep(0.45, 0.7, b.a) * lod;
	} else {
		int oct = 2 + detail;
		grain = fbm_n(p * 2.3 + rnd * 20.0, oct);
		moss = fbm_n(p * 0.9 + 31.0, oct);
		// 迭代 4: the crack's fbm only where the crack mask is open (same picture).
		crack_mask = smoothstep(0.45, 0.7, vnoise(p * 0.7 + 5.0)) * lod;
		if (crack_mask > 0.0) crack_d = abs(fbm(p * 1.6 + 11.0) - 0.5);
	}
	vec3 stone = vec3(0.41, 0.42, 0.45) * (0.62 + 0.55 * grain) * (0.88 + 0.24 * rnd);
	stone = mix(stone, stone * vec3(0.8, 1.02, 0.95), smoothstep(0.55, 0.8, moss));   // a little moss
	if (crack_mask > 0.0) {
		float crack = smoothstep(0.022, 0.0, crack_d) * crack_mask;
		stone *= 1.0 - 0.55 * crack;
	}
	if (!in_field) {
		float joint = smoothstep(0.5 - 0.022 * jw, 0.5 - 0.004 * jw, edge);
		stone *= 1.0 - 0.7 * joint;
		stone *= 1.0 + 0.22 * smoothstep(0.5 - 0.06 * jw, 0.5 - 0.03 * jw, edge) * (1.0 - joint) * step(f.y, 0.0);   // bevel
	}
	outside = in_field ? 0.0 : 1.0;
	return stone;
}

vec3 soil_at(vec2 p, float lod) {
	vec2 g = p + grid_size * 0.5;
	vec2 id = floor(g);
	vec2 f = fract(g) - 0.5;
	float rnd = hash(id + 3.7);
	float half_size = 0.5 - 0.09;
	float edge = max(abs(f.x), abs(f.y));
	float clump, wobble;
	vec2 buv = p / soil_extent * 0.5 + 0.5;
	vec2 b = texture(baked_soil, buv).rg;
	if (use_baked) {   // 迭代 5: baked (the soil lies inside the field, always within the bake)
		clump = b.r; wobble = b.g;
	} else {
		clump = fbm(p * 5.0 + rnd * 40.0);
		wobble = vnoise(p * 4.0 + rnd * 9.0);
	}
	vec3 dirt = mix(vec3(0.24, 0.15, 0.10), vec3(0.50, 0.33, 0.20), clump);
	float furrow = sin((f.y + 0.035 * wobble) * 6.2832 * 5.0);
	dirt *= 0.82 + 0.2 * furrow * lod;
	dirt *= 0.85;
	if (lod > 0.0) {   // 迭代 5: the fine grain and pebbles only where they show (same picture)
		dirt *= 1.0 + 0.3 / 0.85 * vnoise(p * 34.0) * lod;
		dirt += vec3(0.16, 0.13, 0.1) * smoothstep(0.83, 0.95, vnoise(p * 21.0 + 3.0)) * lod;   // pebbles
	}
	float inner = half_size - edge;
	dirt *= 0.45 + 0.55 * smoothstep(0.0, 0.11, inner);                // dark under the pit lip
	dirt *= 1.0 - 0.3 * smoothstep(0.1, 0.0, half_size + f.y);         // the far pit wall's shadow
	return dirt;
}

void fragment() {
	if (length(vec2(world_pos.x / clip_xscale, world_pos.z)) > clip_radius) discard;
	vec3 n = world_normal;
	vec2 p = world_pos.xz;
	float dist = length(world_pos - CAMERA_POSITION_WORLD);
	float lod = smoothstep(16.0, 5.0, dist);
	bool wall = abs(n.y) < 0.5;
	float outside = 0.0;
	vec3 albedo;
	if (surface > 0.5) albedo = soil_at(p, lod);
	else {
		vec2 sp = wall ? vec2(dot(p, vec2(-n.z, n.x)), world_pos.y) * 2.0 + p * 0.3 : p;
		albedo = stone_at(sp, lod, !wall, outside);
		if (wall) albedo *= 0.5 + 0.5 * clamp(1.0 + world_pos.y * 4.0, 0.0, 1.0);   // pit walls darken downward
		else if (outside < 0.5) albedo *= 0.9;                                      // the narrow rims between pits
	}

	vec3 to_lamp = normalize(lamp_position - world_pos);
	float facing = mix(0.35, 1.0, clamp(dot(n, to_lamp), 0.0, 1.0));
	vec4 cells = cells_at(p, vec4(0.09, 0.025, 0.4, 0.14));
	float tier = cells.r;

	float r_main = footprint_r(p);
	float lamp = pool(r_main) * beam_energy;
	float glow = halo(r_main) * beam_energy;
	float outline = selected_beam == 0 ? ring(r_main) : 0.0;
	for (int i = 0; i < aux_count; i++) {
		float r = length(p - aux_centers[i]) * 2.0 / 1.15;
		lamp = max(lamp, pool(r) * aux_energy);
		glow = max(glow, halo(r) * aux_energy);
		if (selected_beam == i + 1) outline = max(outline, ring(r));
	}
	// Pools only where the cells are lit (fog dims them with the tier); the halo reaches the stone
	// rims, and only faintly the soil of a cell that is not lit.
	lamp *= tier;
	glow *= surface > 0.5 ? mix(0.2, 1.0, tier) : 1.0;

	vec3 light = ambient * mix(1.0, 0.4, smoothstep(3.5, 12.0, length(p)));
	if (dawn > 0.0) {
		float along = dot(p, dawn_dir);
		vec2 side = vec2(-dawn_dir.y, dawn_dir.x);
		// Two families of frame shadows, stretched along the sun's direction (a triangular frame seen at a low angle).
		float a1 = abs(fract(dot(p, side) * 0.42 + along * 0.11) - 0.5);
		float a2 = abs(fract(dot(p, side) * 0.42 - along * 0.11 + 0.37) - 0.5);
		float bars = clamp((0.075 - min(a1, a2)) * 18.0, 0.0, 1.0);
		vec3 tint = mix(vec3(0.82, 0.93, 1.1), vec3(1.2, 1.02, 0.8), clamp(along * 0.1 + 0.5, 0.0, 1.0));
		light *= mix(vec3(1.0), tint * (1.0 - 0.34 * bars), dawn);
	}
	// 迭代 5: the strut shadows (48 segments) only where the beam's light is strong enough for them to show; they
	// only ever dim that light by 30 %, so below 1/200 of it the picture is the same.
	float shadow = lamp + glow > 0.005 ? strut_shadow(p) : 0.0;
	light += beam_color * (lamp + glow) * (1.0 - 0.3 * shadow) * facing;
	// Sunlight fills the soil of its cell; the stone rim around it only catches part, or it frames the cell in white.
	light += sky_color * sky_energy * cells.g * facing * (surface > 0.5 ? 1.0 : 0.4);
	light += lantern_color * lantern_energy * cells.b * facing;
	light += fern_color * fern_energy * cells.a * facing;
	vec3 col = albedo * light;
	col += select_color * outline * 0.6;

	// Ink hatching: thin, faint lines only in the darkest stone outside the field, never near light.
	float lum = dot(col, vec3(0.33));
	float hatch = smoothstep(11.0, 3.5, dist) * (1.0 - surface) * outside * smoothstep(grid_size * 0.55, grid_size * 0.75, length(p));
	if (hatch > 0.0 && lum < 0.07) {   // 迭代 4: the noise only where hatching can show (same picture)
		float h1 = smoothstep(0.86, 0.98, sin((p.x * 0.8 + p.y) * 22.0 + 2.0 * vnoise(p * 3.0)));
		float h2 = smoothstep(0.88, 0.98, sin((p.x * 0.8 - p.y) * 22.0 + 2.0 * vnoise(p * 3.0 + 9.0)));
		col *= 1.0 - hatch * (0.22 * h1 * smoothstep(0.07, 0.03, lum) + 0.18 * h2 * smoothstep(0.04, 0.015, lum));
	}

	// 迷雾: a slow, swirling violet-grey layer over the cells it covers; while it is announced only its
	// edge shows, breathing, so the player sees where it will come.
	for (int i = 0; i < fog_count; i++) {
		vec4 fa = fog_areas[i];
		float d = length(p - fa.xy) / max(fa.z, 0.01);
		if (d > 1.25) continue;   // 迭代 5: nothing of this area reaches here (same picture)
		float swirl = fbm(p * 1.3 + vec2(TIME * 0.09, -TIME * 0.06) + float(i) * 13.0);
		float body = smoothstep(1.08, 0.82, d + (swirl - 0.5) * 0.25);
		float edge = smoothstep(0.7, 0.98, d) * smoothstep(1.2, 0.98, d);
		float cover = fa.w >= 0.99 ? body * (0.55 + 0.35 * swirl)
			: edge * (0.45 + 0.3 * sin(TIME * 3.0)) + body * 0.12;
		// Held back inside a yellow pansy's cross of five cells.
		for (int k = 0; k < shield_count; k++) {
			vec2 q = abs(p - shields[k]);
			float cross_d = min(max(q.x - 0.5, q.y - 1.5), max(q.x - 1.5, q.y - 0.5));
			cover *= smoothstep(-0.12, 0.08, cross_d);
		}
		col = mix(col, fog_color * (0.55 + 0.6 * swirl), clamp(cover, 0.0, 0.85));
	}
	// The cross of a fog shield: a faint warm floor and a thin shimmering rim.
	for (int k = 0; k < shield_count; k++) {
		vec2 q = abs(p - shields[k]);
		float cross_d = min(max(q.x - 0.5, q.y - 1.5), max(q.x - 1.5, q.y - 0.5));
		float rim = smoothstep(0.06, 0.0, abs(cross_d + 0.03)) * (0.55 + 0.45 * sin(TIME * 2.0 + dot(p, vec2(3.0, 2.0))));
		float inside = step(abs(p.x), grid_size * 0.5) * step(abs(p.y), grid_size * 0.5);   // only cells of the field
		col += shield_color * (rim * 0.35 + step(cross_d, 0.0) * 0.04) * inside;
	}

	// Mist far out and at the sides.
	float far = smoothstep(grid_size * 0.76, grid_size * 1.8, length(p * vec2(1.0, 1.15)));
	if (far > 0.0) {   // 迭代 4: no mist noise inside (same picture)
		float mist = far * (0.35 + 0.65 * fbm_n(p * 0.33 + vec2(TIME * 0.025, -TIME * 0.012), oct_mist()));
		col = mix(col, mist_color, mist * 0.9);
	}
	ALBEDO = col;
}
