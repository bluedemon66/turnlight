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
// 12-10 贴图地面 (interface.photoFloor; ChamberLook.PhotoOn): 0 = the computed stone and soil. 1: the soil is a painted
// soil texture (art/textures/floor/soil.png, from 落雪's reference) and the floor a concrete painted in the same hand
// (concrete.png); joints, bevels, the pit lips, light, fog and mist stay as they were. Each cell / slab takes the
// texture at its own offset so the repeat does not line up.
uniform float photo = 0.0;
uniform sampler2D soil_photo : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D concrete_photo : source_color, filter_linear_mipmap, repeat_enable;
uniform float soil_tile = 0.75;       // world units one soil texture covers
uniform float concrete_tile = 3.0;    // 12-10 第二版: 落雪's concrete (2.webp), tiled across the floor
uniform float soil_gain = 1.3;        // the texture's mean brought to the computed soil's
uniform float concrete_gain = 0.56;
// 12-10 第二版: the field's frame (the rims between the pits and the pit walls) is wood (wood.png), or brushed metal
// (metal.png) when rim_metal = 1; soil lies dusted over it in patches, thicker toward the pits and down the walls.
uniform sampler2D wood_photo : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D metal_photo : source_color, filter_linear_mipmap, repeat_enable;
uniform float rim_metal = 0.0;
uniform float wood_tile = 2.4;
uniform float wood_gain = 1.35;
uniform float metal_tile = 2.4;
uniform float metal_gain = 0.55;
uniform float dust = 0.85;           // how much soil the thickest patches lay over the frame

int oct_mist() { return detail >= 2 ? 4 : 2; }

// ---- 12-09 钢笔素描 (interface.sketchFloor; ChamberLook.SketchOn) ---------------------------------------
// 0 = the floor as it was. 1: the stone is paper, shaded with ink: hatching and cross-hatching drawn from the light that
// reaches it (the brightest light leaves the paper blank, the dark gets dense cross-hatching), pen lines along the pit
// edges and the joints, short dashes and dots on the soil. Every line lies on the floor (world x, z), so it holds still
// when the camera turns or zooms; where the strokes get closer than a few pixels they merge into their average tone.
uniform float sketch = 0.0;
uniform vec3 paper_color : source_color = vec3(0.43, 0.45, 0.5);
uniform vec3 ink_color : source_color = vec3(0.02, 0.028, 0.06);
uniform vec3 far_paper : source_color = vec3(0.05, 0.055, 0.07);
uniform float pit_inset = 0.09;
// 12-09 第二版（棕色细线、低对比）: how much of the line colour a full stroke lays down.
uniform float ink_strength = 0.75;
// In the dark a brown line would sink into the blue floor: the line keeps this much of its colour unlit, so there it
// reads as a soft sepia line a little lighter than the ground (in the light it is darker than the paper).
uniform float ink_glow = 1.6;

// One family of parallel pen strokes at angle ang (radians, on the floor), spacing world units apart. density: the share
// of strokes drawn (0..1; a stroke appears where the tone asks for it, so the strokes thin out toward the light one by
// one); weight scales their width. dq = (dq/dx, dq/dy) of the point, for the width of a pixel.
float strokes(vec2 q, vec4 dq, float ang, float spacing, float density, float weight, float seed, float wob) {
	if (density <= 0.002) return 0.0;
	vec2 dir = vec2(cos(ang), sin(ang));
	vec2 across = vec2(-dir.y, dir.x);
	float du = length(vec2(dot(dq.xy, across), dot(dq.zw, across))) / spacing;   // stroke periods per pixel
	float u = dot(q, across) / spacing + wob;
	float idx = floor(u);
	float h = hash(vec2(idx, seed));
	float h2 = hash(vec2(seed + 7.3, idx * 1.37));
	float on = smoothstep(h - 0.1, h + 0.1, density);
	// The pen lifts now and then and starts again a little off; each piece is thicker in its middle.
	float a = dot(q, dir) / spacing * (0.2 + 0.12 * h2) + h * 17.0;
	float piece = floor(a);
	float hp = hash(vec2(piece, idx + seed));
	float gap = step(hp, 0.32);
	float taper = sin(3.14159 * fract(a));
	float half_w = (0.06 + 0.05 * h2) * weight * (0.5 + 0.6 * sqrt(taper));
	float d = abs(fract(u) - 0.5 + (h2 - 0.5) * 0.14 + (hp - 0.5) * 0.06);
	float line = clamp((half_w - d) / max(du, 1e-4) + 0.5, 0.0, 1.0) * on * (1.0 - gap);
	// Far away (strokes closer than ~3 px) the strokes become their average tone instead of shimmering.
	float avg = 2.0 * 0.085 * weight * 0.8 * density * 0.86;
	return mix(line, avg, smoothstep(0.16, 0.42, du));
}

// A pen line along an edge at distance d (world units) with half width w (world), at least ~0.6 px wide.
float pen(float d, float w, float px) {
	float wp = max(w / px, 0.6);
	return clamp(wp - abs(d) / px + 0.5, 0.0, 1.0) * min(1.0, w / px * 1.6 + 0.35);
}

// Soil: rows of short dashes along the furrows and a stipple of dots, by tone, instead of the stone's hatching.
float soil_marks(vec2 p, vec4 dq, float tone, float wob) {
	vec2 g = p + grid_size * 0.5;
	float density = smoothstep(0.92, 0.35, tone) * 0.6;
	float dots = smoothstep(0.75, 0.15, tone) * 0.4;
	// dashes
	float rows = 10.0;
	float du = length(vec2(dq.y, dq.w)) * rows;
	float u = g.y * rows + wob * 0.5;
	float row = floor(u);
	float hr = hash(vec2(row, 41.0));
	float a = g.x * 6.0 + hr * 9.0;
	float da = length(vec2(dq.x, dq.z)) * 6.0;
	float k = floor(a);
	float hk = hash(vec2(k, row + 17.0));
	float len = 0.22 + 0.4 * hash(vec2(row, k + 5.0));
	float fa = fract(a);
	float along = clamp((len * 0.5 - abs(fa - 0.5 + (hk - 0.5) * 0.2)) / max(da, 1e-4) + 0.5, 0.0, 1.0);
	float half_w = (0.04 + 0.03 * hk) * mix(1.3, 1.0, tone);
	float d = abs(fract(u) - 0.5 + (hr - 0.5) * 0.35 + 0.12 * sin(fa * 3.0 + hk * 6.0));
	float dash = clamp((half_w - d) / max(du, 1e-4) + 0.5, 0.0, 1.0) * along * smoothstep(hk - 0.1, hk + 0.1, density);
	dash = mix(dash, 2.0 * 0.095 * mix(1.5, 1.0, tone) * 0.4 * density, smoothstep(0.16, 0.42, max(du, da)));
	// dots
	float freq = 26.0;
	vec2 c = floor(g * freq);
	float hd = hash(c + 3.3);
	vec2 o = vec2(hash(c + 9.1), hash(c + 1.7)) * 0.5 + 0.25;
	float px = max(length(dq.xy), length(dq.zw)) * freq;
	float r = 0.1 + 0.08 * hd;
	float dot_ = clamp((r - length(fract(g * freq) - o)) / max(px, 1e-4) + 0.5, 0.0, 1.0) * step(hd, dots * 0.55);
	dot_ = mix(dot_, 3.14 * r * r * dots * 0.55, smoothstep(0.25, 0.6, px));
	return max(dash, dot_);
}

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

vec3 stone_at(vec2 p, vec4 dp, float lod, bool plate, out float outside) {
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
	vec3 tex = textureGrad(concrete_photo, p / concrete_tile + vec2(rnd * 5.3, hash(id + 8.1) * 3.7), dp.xy / concrete_tile, dp.zw / concrete_tile).rgb;
	if (photo > 0.5) stone = tex * concrete_gain * (0.94 + 0.12 * rnd);
	if (crack_mask > 0.0) {
		float crack = smoothstep(0.022, 0.0, crack_d) * crack_mask;
		stone *= 1.0 - (photo > 0.5 ? 0.3 : 0.55) * crack;
	}
	if (!in_field) {
		float joint = smoothstep(0.5 - 0.022 * jw, 0.5 - 0.004 * jw, edge);
		stone *= 1.0 - 0.7 * joint;
		stone *= 1.0 + 0.22 * smoothstep(0.5 - 0.06 * jw, 0.5 - 0.03 * jw, edge) * (1.0 - joint) * step(f.y, 0.0);   // bevel
	}
	outside = in_field ? 0.0 : 1.0;
	return stone;
}

vec3 soil_at(vec2 p, vec4 dp, float lod) {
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
	vec3 tex = textureGrad(soil_photo, p / soil_tile + vec2(rnd * 7.3, hash(id + 2.9) * 4.1), dp.xy / soil_tile, dp.zw / soil_tile).rgb;
	if (photo > 0.5) { dirt = tex * soil_gain; lod = 0.0; }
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
	vec2 sp = wall ? vec2(dot(p, vec2(-n.z, n.x)), world_pos.y) * 2.0 + p * 0.3 : p;
	vec4 dp = vec4(dFdx(sp), dFdy(sp));   // 12-10 贴图地面: the textures' footprint, taken outside any branch
	if (surface > 0.5) albedo = soil_at(p, dp, lod);
	else {
		albedo = stone_at(sp, dp, lod, !wall, outside);
		if (wall) albedo *= 0.5 + 0.5 * clamp(1.0 + world_pos.y * 4.0, 0.0, 1.0);   // pit walls darken downward
		else if (outside < 0.5) albedo *= 0.9;                                      // the narrow rims between pits
	}
	{
		// 12-10 第二版: the frame. Its grain runs along each rim (and along each wall); every rim segment takes the texture
		// at its own offset, so the boards meet at the crossings like separate pieces.
		vec2 cg = p + grid_size * 0.5;
		vec2 cf = fract(cg) - 0.5;
		bool along_z = abs(cf.x) > abs(cf.y);
		vec2 rid = along_z ? vec2(floor(cg.x + 0.5), floor(cg.y)) : vec2(floor(cg.x), floor(cg.y + 0.5)) + 50.0;
		vec2 wq = vec2(world_pos.y, dot(p, vec2(-n.z, n.x)));
		vec2 ruv = wall ? wq : (along_z ? p : p.yx);
		vec4 rg = wall ? vec4(dFdx(wq), dFdy(wq)) : (along_z ? vec4(dFdx(p), dFdy(p)) : vec4(dFdx(p).yx, dFdy(p).yx));
		ruv += vec2(hash(rid + 1.3) * 3.1, hash(rid + 6.7) * 5.3);
		vec3 wood = textureGrad(wood_photo, ruv / wood_tile, rg.xy / wood_tile, rg.zw / wood_tile).rgb * wood_gain;
		vec3 metal = textureGrad(metal_photo, ruv / metal_tile, rg.xy / metal_tile, rg.zw / metal_tile).rgb * metal_gain;
		vec3 dirt = textureGrad(soil_photo, p / soil_tile, dFdx(p) / soil_tile, dFdy(p) / soil_tile).rgb * soil_gain;
		vec3 frame = rim_metal > 0.5 ? metal : wood;
		// Where the soil lies: big soft patches, broken up finely at their edges, more near the pit lip and down the walls.
		float lip = max(abs(cf.x), abs(cf.y)) - (0.5 - pit_inset);   // 0 at a pit edge .. pit_inset in a rim's middle
		float patches = fbm_n(p * 2.2 + 4.0, 3) + 0.35 * (vnoise(p * 16.0) - 0.5);
		float lay = wall ? smoothstep(-0.02, -0.2, world_pos.y) * 0.8 + 0.3 * smoothstep(0.45, 0.7, patches)
			: smoothstep(0.6, 0.78, patches + 0.25 * smoothstep(0.05, 0.0, lip));
		frame = mix(frame, dirt, clamp(lay, 0.0, 1.0) * dust);
		if (wall) frame *= 0.5 + 0.5 * clamp(1.0 + world_pos.y * 4.0, 0.0, 1.0);
		if (photo > 0.5 && surface < 0.5 && (wall || outside < 0.5)) albedo = frame;
	}
	// 12-09 钢笔素描: the coordinates the strokes lie on (a pit wall's own: along it and up) and how much of them a pixel
	// spans, taken here outside any branch.
	vec2 q = (wall && surface < 0.5) ? vec2(dot(p, vec2(-n.z, n.x)), world_pos.y * 1.6) : p;
	vec4 dq = vec4(dFdx(q), dFdy(q));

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

	if (sketch > 0.5) {
		// 12-09 钢笔素描. The tone is the light that reaches the point (the stone's own marks only a little): the lamp's
		// pool leaves the paper blank, a weaker light gets a few strokes, the dark dense cross-hatching.
		float ref = surface > 0.5 ? 0.27 : 0.36;
		float shade = clamp(dot(albedo, vec3(0.3, 0.59, 0.11)) / ref, 0.25, 1.35);
		float lit = dot(light, vec3(0.3, 0.59, 0.11)) * mix(1.0, shade, 0.7);
		float tone = 1.0 - exp(-lit * 1.15);
		vec3 paper = mix(albedo, paper_color * mix(1.0, shade, 0.35), 0.7);
		float px = max(length(dq.xy), length(dq.zw));
		float wob = (vnoise(q * 1.4 + 3.0) - 0.5) * 1.4;   // the hand's slow wander
		float far_out = smoothstep(grid_size * 0.55, grid_size * 1.45, length(p));
		float ink = 0.0;
		if (surface > 0.5) {
			paper = mix(albedo, paper_color * vec3(0.8, 0.7, 0.58) * mix(1.0, shade, 0.35), 0.7);   // the soil: a warmer, darker wash, dashes and dots instead of hatching
			ink = soil_marks(p, dq, tone, wob);
			vec2 f = fract(p + grid_size * 0.5) - 0.5;
			float e = 0.5 - pit_inset - max(abs(f.x), abs(f.y));
			ink = max(ink, pen(e - 0.008 - 0.004 * wob, 0.004, px) * 0.8);   // where the soil meets the wall
		} else {
			vec2 id, f; float jw; bool in_field;
			slab_at(p, grid_size, id, f, jw, in_field);
			float hs = hash(id + 0.71);
			float ang;
			if (wall) ang = 1.571 + (hs - 0.5) * 0.35;
			else if (in_field) ang = (hs < 0.5 ? 0.785 : -0.785) + (hash(id + 5.1) - 0.5) * 0.4;
			else {
				// Out on the plate: one direction, each big slab a little off it (across the low sun at dawn).
				ang = dawn > 0.0 ? atan(dawn_dir.y, dawn_dir.x) + 0.6 : 0.6;
				ang += (hs - 0.5) * 0.35;
			}
			// Out past the field fewer strokes the farther out, and never more than two layers.
			float sparse = 1.0 - 0.9 * smoothstep(grid_size * 0.5, grid_size * 1.2, length(p));
			float deep = in_field || wall ? 1.0 : 0.0;
			// Drawn tile by tile: a little darker toward a slab's edges, and the cross layers laid in patches.
			float rim = wall ? 0.0 : smoothstep(0.25, 0.5, max(abs(f.x), abs(f.y)));
			float t = tone - 0.12 * rim;
			float blot = smoothstep(-0.45, 0.45, wob + (hs - 0.5));
			float w = mix(0.6, 0.45, t);
			float s1 = strokes(q, dq, ang, 0.085, smoothstep(0.8, 0.3, t) * 0.7 * sparse, w, 1.0 + hs * 50.0, wob);
			float s2 = strokes(q, dq, ang + 1.05 + (hs - 0.5) * 0.4, 0.095, smoothstep(0.38, 0.1, t + 0.1 * blot) * 0.5 * sparse * mix(1.0 - far_out, 1.0, deep), w, 2.0 + hs * 40.0, wob * 0.8);
			float s3 = 0.0;
			float s4 = 0.0;
			ink = (1.0 - (1.0 - s1) * (1.0 - s2) * (1.0 - s3) * (1.0 - s4)) * 0.8;
			if (!wall) {
				if (in_field) {
					// The pit edges, each its own stroke, overshooting the corners a little as drawn by hand.
					vec2 g = p + grid_size * 0.5;
					vec2 gf = fract(g) - 0.5;
					vec2 cid = floor(g);
					vec2 af = abs(gf);
					float hw = 0.5 - pit_inset;
					float os = 0.015 + 0.035 * hash(cid + 2.2);
					float wv = 0.0035 + 0.0025 * hash(cid + sign(gf.x) * 0.37);
					float wh = 0.0035 + 0.0025 * hash(cid + sign(gf.y) * 0.53 + 9.0);
					float lv = pen(af.x - hw - 0.005 * wob, wv, px) * step(af.y, hw + os);
					float lh = pen(af.y - hw + 0.005 * wob, wh, px) * step(af.x, hw + os);
					ink = max(ink, max(lv, lh) * 0.9);
				} else {
					// The joints between the big slabs out on the plate, fainter farther out.
					float jd = (0.5 - max(abs(f.x), abs(f.y))) * 2.0;
					ink = max(ink, pen(jd - 0.008 + 0.006 * wob, 0.004, px) * 0.75 * (1.0 - 0.6 * far_out));
				}
			}
		}
		col = mix(paper * light, ink_color * (light + ink_glow), clamp(ink, 0.0, 1.0) * ink_strength) + select_color * outline * 0.6;
	}
	// Ink hatching: thin, faint lines only in the darkest stone outside the field, never near light.
	float lum = dot(col, vec3(0.33));
	float hatch = smoothstep(11.0, 3.5, dist) * (1.0 - surface) * outside * smoothstep(grid_size * 0.55, grid_size * 0.75, length(p));
	if (sketch < 0.5 && hatch > 0.0 && lum < 0.07) {   // 迭代 4: the noise only where hatching can show (same picture)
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
		col = mix(col, sketch > 0.5 ? far_paper : mist_color, mist * 0.9);
	}
	ALBEDO = col;
}
