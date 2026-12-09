shader_type spatial;
// Light where beams pass through the dome (12-06 画面提升). Drawn on the glass as an added pass
// and on the struts. Each entry: a hot spot where the beam crosses the glass, a wide halo, and the
// whole triangular panel it crosses lit faintly, so the bright patch slides from panel to panel
// over the struts as the beam moves. Sunlight entries (broken panes) are white and stronger.
render_mode blend_add, cull_disabled, depth_draw_never, unshaded, shadows_disabled;

const int MAX_ENTRIES = 6;
uniform vec3 entries[MAX_ENTRIES];
uniform vec3 entry_panels[MAX_ENTRIES];   // centre of the panel each beam crosses (dome space)
uniform vec4 entry_colors[MAX_ENTRIES];   // rgb, a = energy
uniform int entry_count = 0;
uniform float room_scale = 1.0;
uniform float core_radius = 0.32;
uniform float halo_radius = 1.5;
uniform float panel_fill = 0.22;
uniform float strut = 0.0;                // 1 on the struts: a tighter, brighter rim

varying vec3 world_pos;
varying vec3 panel;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	panel = (COLOR.rgb * 2.0 - 1.0) * 6.0;
}

void fragment() {
	vec3 light = vec3(0.0);
	for (int i = 0; i < MAX_ENTRIES; i++) {
		if (i >= entry_count) break;
		float d = distance(world_pos, entries[i]) / room_scale;
		vec3 c = entry_colors[i].rgb * entry_colors[i].a;
		float core = exp(-pow(d / core_radius, 2.0));
		float halo = exp(-pow(d / halo_radius, 2.0));
		if (strut > 0.5) {
			light += c * (exp(-pow(d / (halo_radius * 0.9), 2.0)) * 1.6 + core * 2.0);
		} else {
			float same = 1.0 - step(0.3, distance(panel, entry_panels[i]));
			light += c * (core * 1.4 + halo * 0.28 + same * panel_fill * exp(-pow(d / 2.4, 2.0)));
		}
	}
	ALBEDO = light;
}
