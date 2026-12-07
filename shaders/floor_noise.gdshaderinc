// 迭代 5: the floor's noise, shared by chamber_floor (live) and chamber_floor_bake (baked once per field size).
float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) { float a = 0.5, s = 0.0; for (int i = 0; i < 4; i++) { s += a * vnoise(p); p = p * 2.03 + 7.1; a *= 0.5; } return s; }
// Fewer octaves for the lower qualities; the missing ones are filled with their average so the brightness stays.
float fbm_n(vec2 p, int octaves) {
	float a = 0.5, s = 0.0;
	for (int i = 0; i < 4; i++) {
		if (i >= octaves) { s += a * (1.0 - pow(0.5, float(4 - i))); break; }
		s += a * vnoise(p); p = p * 2.03 + 7.1; a *= 0.5;
	}
	return s;
}

// Where a point of the floor plate lies: the slab it belongs to (id), its place in the slab (f), its random (rnd).
// Inside the field the slabs are the cells; outside, bigger slabs with staggered joints (jw 0.5).
void slab_at(vec2 p, float gs, out vec2 id, out vec2 f, out float jw, out bool in_field) {
	vec2 g = p + gs * 0.5;
	in_field = g.x >= 0.0 && g.y >= 0.0 && g.x < gs && g.y < gs;
	id = floor(g);
	f = fract(g) - 0.5;
	jw = 1.0;
	if (!in_field) {
		vec2 g2 = p / 2.0;
		g2.x += 0.5 * mod(floor(g2.y), 2.0);
		id = floor(g2) + 100.0;
		f = fract(g2) - 0.5;
		jw = 0.5;
	}
}
