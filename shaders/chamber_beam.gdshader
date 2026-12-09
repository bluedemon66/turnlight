shader_type spatial;
// Visible shaft of a beam, from the glass it enters through down to the floor (12-06 画面提升).
// UV.x runs around the shaft, UV.y from the glass (0) to the floor (1).
// It reads as a volume: brightest where the view crosses most of it (the middle of its silhouette)
// and just under the glass, thinning toward the floor; long rays drift slowly inside, dust motes float.
// hard = 1 is sunlight through a broken pane: whiter, crisper edges, stronger rays.
render_mode blend_add, cull_disabled, depth_draw_never, unshaded, shadows_disabled;

uniform vec3 beam_color : source_color = vec3(1.0, 0.8, 0.5);
uniform vec3 top_color : source_color = vec3(1.0, 0.93, 0.76);
uniform float energy = 0.2;
uniform float top_boost = 0.9;     // extra brightness just under the glass
uniform float floor_level = 0.45;   // brightness left at the floor, relative to the middle
uniform float ray_amount = 0.9;
uniform float dust_amount = 1.0;
uniform float hard = 0.0;
uniform float selected = 0.0;      // the beam the keys move now: a thin gold outline
uniform float aspect = 3.0;        // shaft length / circumference, keeps motes round
uniform vec3 select_color : source_color = vec3(1.0, 0.82, 0.38);
uniform sampler2D noise : filter_linear_mipmap, repeat_enable;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void fragment() {
	float v = UV.y;
	float facing = abs(dot(NORMAL, VIEW));
	// Soft lamp light: a smooth volume. Sunlight: nearly flat inside, sharp at the edge.
	// A bright core with a soft skirt, so it reads as light and not as a curtain.
	float body = mix(pow(facing, 2.6) + 0.22 * facing, smoothstep(0.05, 0.32, facing), hard);
	float along = smoothstep(0.0, 0.05, v) * mix(1.0 + top_boost, floor_level, pow(v, 0.45));
	along += smoothstep(0.9, 1.0, v) * 0.12;   // a little lift where it meets the floor

	// Long rays: two layers of stretched noise drifting the opposite ways.
	float r1 = texture(noise, vec2(UV.x * 2.0 + TIME * 0.004, v * 0.09)).r;
	float r2 = texture(noise, vec2(UV.x * 5.0 - TIME * 0.007, v * 0.16 + 0.41)).r;
	float streak = smoothstep(0.3, 0.75, r1 * 0.6 + r2 * 0.4);
	float rays = mix(1.0, 0.35 + 1.4 * streak, mix(ray_amount, 0.85, hard));

	vec3 col = mix(top_color, beam_color, smoothstep(0.0, 0.7, v));
	vec3 light = col * energy * body * along * rays;

	// Dust: sparse motes on the near side only, drifting down slowly and twinkling.
	if (FRONT_FACING) {
		vec2 g = vec2(UV.x * 22.0, v * 22.0 * aspect - TIME * 0.35);
		vec2 id = floor(g);
		vec2 f = fract(g);
		float h = hash(id);
		vec2 at = vec2(hash(id + 3.1), hash(id + 7.7)) * 0.7 + 0.15
			+ 0.12 * vec2(sin(TIME * 0.6 + h * 40.0), cos(TIME * 0.45 + h * 23.0));
		float d = length(f - at);
		float twinkle = 0.55 + 0.45 * sin(TIME * (1.3 + h * 2.0) + h * 60.0);
		float mote = step(0.86, h) * smoothstep(0.11, 0.0, d) * twinkle;
		light += top_color * mote * dust_amount * body * smoothstep(0.02, 0.15, v) * (0.5 + 0.5 * hard);
	}

	// Selected beam: gold lines along both edges of the silhouette, breathing gently.
	float edge = smoothstep(0.32, 0.08, facing) * smoothstep(0.0, 0.04, facing);
	light += select_color * edge * selected * (0.5 + 0.12 * sin(TIME * 3.0)) * smoothstep(0.0, 0.1, v);
	ALBEDO = light;
}
