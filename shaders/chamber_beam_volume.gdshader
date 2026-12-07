shader_type spatial;
// Every beam's volume (12-06, from lookdev/beam): one box around the room; each pixel samples along
// its view ray through every shaft, so brightness comes from how far the view travels inside the light.
// A shaft: footprint ellipse on the floor (centre, radii, long axis), leaning toward its lamp and
// narrowing toward it (lamp_y > 0), or parallel for sunlight (lamp_y = 0, tilt = sun direction).
// Samples stop at the floor and at the dome, so shafts start where they come through the glass.
render_mode unshaded, blend_add, cull_front, depth_test_disabled, shadows_disabled;

const int MAX_BEAMS = 8;
uniform int beam_count = 0;
uniform vec4 beams[MAX_BEAMS];       // floor centre x, z; radius along, across
uniform vec4 beam_shape[MAX_BEAMS];  // long axis x, z; lamp height (0 = parallel); selected (1)
uniform vec4 beam_tilt[MAX_BEAMS];   // x, z offset per unit of height; hardness; streak grain (1 = usual, finer above)
uniform vec4 beam_color[MAX_BEAMS];  // colour × brightness; drift (1 = streaks drift, 0 = a lamp that stands still)
// 迭代 4: samples along the view ray per shaft (GraphicsQuality: high 28, medium 16, low 10).
uniform int steps = 28;
uniform float dome_radius = 7.9;
uniform float dome_width = 0.66;
uniform vec3 select_color : source_color = vec3(1.0, 0.8, 0.36);
varying vec3 wp;
// 迭代 5 (GraphicsQuality medium, low): the streak noise read from a texture (ChamberView.BeamNoise: the same value
// noise, repeating every 64 units) instead of computed twice per sample; high computes it as before.
uniform bool noise_texture = false;
uniform sampler2D beam_noise : repeat_enable, filter_linear;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float streak_noise(vec2 p) {
	return noise_texture ? textureLod(beam_noise, p / 64.0, 0.0).r : vnoise(p);
}

void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

// Where the ray leaves the dome (an ellipsoid narrower side to side), or a large t.
float dome_exit(vec3 ro, vec3 rd) {
	vec3 s = vec3(1.0 / (dome_radius * dome_width), 1.0 / dome_radius, 1.0 / dome_radius);
	vec3 o = ro * s, d = rd * s;
	float a = dot(d, d), b = dot(o, d), c = dot(o, o) - 1.0;
	float disc = b * b - a * c;
	if (disc <= 0.0) return 1e4;
	return (-b + sqrt(disc)) / a;
}

void fragment() {
	vec3 ro = CAMERA_POSITION_WORLD;
	vec3 rd = normalize(wp - ro);
	// Interleaved gradient noise: an even, still pattern instead of grain (no temporal filter here).
	// The density is smooth, so a small per-pixel offset is enough; it changes every frame and averages out.
	float jitter = 0.5 + 0.5 * (hash(FRAGCOORD.xy + floor(TIME * 60.0) * 7.3) - 0.5);
	float exit_t = dome_exit(ro, rd);
	vec3 sum = vec3(0.0);
	for (int i = 0; i < MAX_BEAMS; i++) {
		if (i >= beam_count) break;
		float hard = beam_tilt[i].z;
		vec2 sh = beam_tilt[i].xy;
		vec2 ax = beam_shape[i].xy;
		float lamp_y = beam_shape[i].z;
		float selected = beam_shape[i].w;
		float grain = max(beam_tilt[i].w, 0.2);
		float drift = beam_color[i].a;
		float rmax = max(beams[i].z, beams[i].w) * mix(1.3, 1.06, hard);
		// Bounding cylinder (the cone is narrower above, so this holds it).
		vec2 o = (vec2(ro.x - beams[i].x - sh.x * ro.y, ro.z - beams[i].y - sh.y * ro.y)) / rmax;
		vec2 d = (vec2(rd.x - sh.x * rd.y, rd.z - sh.y * rd.y)) / rmax;
		float a = dot(d, d), b = dot(o, d), c = dot(o, o) - 1.0;
		float disc = b * b - a * c;
		if (disc <= 0.0 || a < 1e-6) continue;
		float sq = sqrt(disc);
		float t0 = (-b - sq) / a, t1 = (-b + sq) / a;
		if (abs(rd.y) > 1e-5) {
			float ta = (0.0 - ro.y) / rd.y;
			if (rd.y < 0.0) t1 = min(t1, ta); else t0 = max(t0, ta);
		}
		t0 = max(t0, 0.0);
		t1 = min(t1, exit_t);
		if (t1 <= t0) continue;
		int n_steps = clamp(steps, 4, 28);
		float dt = (t1 - t0) / float(n_steps);
		float acc = 0.0, rim = 0.0;
		for (int s = 0; s < 28; s++) {
			if (s >= n_steps) break;
			float t = t0 + (float(s) + jitter) * dt;
			vec3 pos = ro + rd * t;
			float h = pos.y;
			float narrow = lamp_y > 0.0 ? max(1.0 - h / lamp_y, 0.05) : 1.0;
			vec2 rel = vec2(pos.x - beams[i].x - sh.x * h, pos.z - beams[i].y - sh.y * h);
			vec2 q = vec2(dot(rel, ax), dot(rel, vec2(-ax.y, ax.x))) / (beams[i].zw * narrow);
			float r = length(q);
			float dens = mix(pow(smoothstep(1.18, 0.62, r), 1.3), smoothstep(1.04, 0.96, r), hard);
			float rim_here = smoothstep(0.84, 0.97, r) * (1.0 - smoothstep(0.99, 1.1, r)) * smoothstep(0.2, 1.5, h) * dt;
			rim += rim_here;
			// 迭代 4: outside the shaft (most samples of the bounding cylinder, the cone narrows toward the lamp) there is
			// nothing to add: skip the two noise lookups. Same picture, less work.
			if (dens <= 0.0) continue;
			// Streaks that run along the light: frosted glass leaves them.
			vec2 qs = q * narrow;
			float rays = 0.3 + 1.5 * smoothstep(0.2, 0.8, streak_noise(qs * 2.6 * grain + vec2(TIME * 0.03 * drift, float(i) * 7.0)))
				* (0.45 + 1.0 * streak_noise(qs * 7.0 * grain - vec2(TIME * 0.05 * drift, 3.0)));
			// Brightest high up under the glass, thin through the plants, a dusty layer on the floor.
			// Lamp light also gathers toward the glass it comes through; sunlight stays even.
			float along = mix(0.1, 1.0, smoothstep(0.5, 3.4, h)) * (1.0 + 1.2 * exp(-h * 7.0))
				* mix(0.7 + 0.9 * smoothstep(2.0, dome_radius, h), 1.0, hard);
			acc += dens * rays * along * dt;
		}
		sum += beam_color[i].rgb * acc + select_color * rim * selected * (0.5 + 0.12 * sin(TIME * 3.0));
	}
	ALBEDO = sum;
}
