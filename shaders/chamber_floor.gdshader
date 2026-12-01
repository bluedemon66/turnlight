shader_type spatial;
// Chamber floor, pit walls and soil. The beam is not a Godot light: its footprint is
// drawn here so it matches the lit cells exactly, and dome struts throw shadows that
// the presentation projects from the (unseen) lamp onto the floor every frame.
render_mode cull_disabled, unshaded;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 tint : source_color = vec3(1.0);
uniform float uv_scale = 0.35;
uniform float clip_radius = 100.0;
uniform float clip_xscale = 1.0;
uniform vec3 ambient : source_color = vec3(0.66, 0.67, 0.72);

uniform vec2 beam_center = vec2(0.0);
uniform vec2 beam_axis = vec2(1.0, 0.0);
uniform vec2 beam_half = vec2(1.0, 0.5);
uniform float beam_soft = 0.16;
uniform vec3 beam_color : source_color = vec3(1.0, 0.83, 0.54);
uniform float beam_energy = 1.9;
uniform vec3 lamp_position = vec3(0.0, 12.0, -1.0);
uniform float scatter_energy = 0.5;
uniform float scatter_radius = 3.2;

// 蓝晒试验（CyanoLook）：地面画成蓝晒图，只有光斑里显出原色。
uniform float cyano = 0.0;
uniform float cyano_soil = 0.0;      // 1 = 培养土（点状纹理），0 = 台面（蓝图线）
uniform float grid_half = 2.5;
uniform sampler2D cyano_grain : filter_linear_mipmap, repeat_enable;
uniform vec3 cyano_deep : source_color = vec3(0.055, 0.157, 0.314);
uniform vec3 cyano_mid : source_color = vec3(0.173, 0.361, 0.573);
uniform vec3 cyano_pale : source_color = vec3(0.91, 0.94, 0.96);

uniform bool washed_stage = false;
uniform vec4 direct_regions[3];
uniform int direct_count = 0;
uniform vec4 weak_regions[8];
uniform int weak_count = 0;

const int MAX_SEGMENTS = 48;
uniform vec4 shadow_segments[MAX_SEGMENTS];
uniform int shadow_count = 0;
uniform float shadow_width = 0.05;

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float footprint(vec2 p) {
	vec2 d = p - beam_center;
	vec2 q = vec2(dot(d, beam_axis), dot(d, vec2(-beam_axis.y, beam_axis.x))) / beam_half;
	float r = pow(pow(abs(q.x), 3.0) + pow(abs(q.y), 3.0), 1.0 / 3.0);
	return 1.0 - smoothstep(1.0 - beam_soft, 1.0 + beam_soft, r);
}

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
		shade = max(shade, 1.0 - smoothstep(shadow_width * 0.4, shadow_width, d));
	}
	return shade;
}

void fragment() {
	if (length(vec2(world_pos.x / clip_xscale, world_pos.z)) > clip_radius) discard;
	vec3 n = world_normal;
	vec2 uv = abs(n.y) > 0.5 ? world_pos.xz : (abs(n.x) > 0.5 ? world_pos.zy : world_pos.xy);
	vec3 base = texture(albedo_tex, uv * uv_scale).rgb * tint;

	vec3 to_lamp = normalize(lamp_position - world_pos);
	float facing = clamp(dot(n, to_lamp), 0.0, 1.0);
	float pool = footprint(world_pos.xz) * mix(0.35, 1.0, facing);
	float spread = exp(-pow(length(world_pos.xz - beam_center) / scatter_radius, 2.0));
	float shadow = strut_shadow(world_pos.xz);
	// Deeper inside a pit is darker; the soil sits about 0.22 below the plate.
	float depth_dark = clamp(1.0 + world_pos.y * 1.6, 0.55, 1.0);

	if (cyano > 0.5) {
		float lum = dot(base, vec3(0.3, 0.59, 0.11));
		float wash = texture(cyano_grain, world_pos.xz * vec2(0.03, 0.16)).r;
		vec3 print = mix(cyano_deep, cyano_mid, clamp(0.25 + wash * 0.5 + cyano_soil * 0.28, 0.0, 1.0));
		print = mix(print, cyano_pale, cyano_soil * smoothstep(0.42, 0.75, lum) * 0.22);
		print *= mix(0.72, 1.0, depth_dark);
		if (washed_stage) {
			float stain = texture(cyano_grain, world_pos.xz * vec2(0.095, 0.13) + 0.23).r;
			print = mix(cyano_deep * 0.70, print, smoothstep(0.22, 0.83, stain) * 0.68);
		}
		if (cyano_soil < 0.5 && n.y > 0.5 && max(abs(world_pos.x), abs(world_pos.z)) < grid_half + 0.35) {
			vec2 g = abs(fract(world_pos.xz + grid_half + 0.5) - 0.5);
			vec2 w = fwidth(world_pos.xz) * 1.2;
			float line = max(1.0 - smoothstep(0.0, w.x, g.x), 1.0 - smoothstep(0.0, w.y, g.y));
			print = mix(print, cyano_pale, line * (washed_stage ? 0.165 : 0.55));
		}
		// 光斑：中心最亮、偏奶白，往外变成琥珀色，边缘毛糙并带一圈金线，外面再有一层淡淡的暖晕。
		vec2 dd = world_pos.xz - beam_center;
		vec2 q = vec2(dot(dd, beam_axis), dot(dd, vec2(-beam_axis.y, beam_axis.x))) / beam_half;
		float rr = length(q);
		float ragged = texture(cyano_grain, world_pos.xz * 0.45).r;
		float shown = clamp((pool * 1.3 - ragged * 0.45) / 0.3, 0.0, 1.0);
		float core = exp(-rr * rr * 1.6);
		vec3 glow_col = mix(vec3(1.0, 0.70, 0.34), vec3(1.0, 0.90, 0.66), core);
		vec3 warm;
		if (cyano_soil > 0.5) {
			warm = base * glow_col * (2.1 + 0.9 * core);
		} else {
			warm = glow_col * (0.62 + 0.5 * lum + 0.22 * core);
			vec2 g2 = abs(fract(world_pos.xz + grid_half + 0.5) - 0.5);
			vec2 w2 = fwidth(world_pos.xz) * 1.2;
			float line2 = max(1.0 - smoothstep(0.0, w2.x, g2.x), 1.0 - smoothstep(0.0, w2.y, g2.y));
			warm = mix(warm, vec3(0.55, 0.33, 0.12), line2 * 0.45 * step(max(abs(world_pos.x), abs(world_pos.z)), grid_half + 0.35));
		}
		warm *= 1.0 - 0.22 * shadow;
		vec3 c = mix(print, warm, shown);
		c = mix(c, vec3(1.0, 0.86, 0.52), 4.0 * shown * (1.0 - shown) * 0.55);
		float halo = exp(-pow(max(rr - 0.9, 0.0) / 0.55, 2.0)) * (1.0 - shown);
		c += vec3(1.0, 0.74, 0.40) * halo * 0.20;
		c += beam_color * spread * 0.07;
		float weak = 0.0;
		for (int i = 0; i < 8; i++) {
			if (i >= weak_count) break;
			vec4 region = weak_regions[i];
			float distance_to_glow = length(world_pos.xz - region.xy) / region.z;
			weak = max(weak, 1.0 - smoothstep(0.05, 1.0, distance_to_glow));
		}
		c += vec3(1.0, 0.73, 0.38) * weak * 0.23 * (1.0 - shown);
		float direct = 0.0;
		float direct_core = 0.0;
		float direct_halo = 0.0;
		for (int i = 0; i < 3; i++) {
			if (i >= direct_count) break;
			vec4 region = direct_regions[i];
			vec2 qd = abs(world_pos.xz - region.xy) / region.zw;
			float edge = max(qd.x, qd.y) + (ragged - 0.5) * 0.19;
			direct = max(direct, 1.0 - smoothstep(0.94, 1.06, edge));
			direct_core = max(direct_core, exp(-dot(qd, qd) * 1.5));
			direct_halo = max(direct_halo, 1.0 - smoothstep(1.0, 1.6, edge));
		}
		vec3 gold = vec3(1.0, 0.86, 0.5);
		vec3 direct_ink = mix(gold, vec3(1.0, 0.94, 0.70), direct_core * 0.8);
		vec3 direct_warm = cyano_soil > 0.5 ? base * direct_ink * (2.1 + 0.9 * direct_core)
			: direct_ink * (0.62 + 0.50 * lum + 0.22 * direct_core);
		direct_warm *= 1.25;
		c = mix(c + gold * direct_halo * (1.0 - direct) * 0.19, direct_warm, direct);
		c = mix(c, gold, 2.4 * direct * (1.0 - direct));
		ALBEDO = c;
	} else {
	vec3 light = ambient * depth_dark;
	light += beam_color * scatter_energy * spread * (1.0 - 0.55 * shadow);
	light += beam_color * beam_energy * pool * (1.0 - 0.8 * shadow);
	ALBEDO = base * light;
	}
}
