shader_type spatial;
// Dome struts: dark metal, catching light near where a beam enters the glass (12-06 画面提升).
render_mode blend_mix, cull_disabled, unshaded, shadows_disabled;

const int MAX_ENTRIES = 6;
uniform vec3 base_color : source_color = vec3(0.085, 0.1, 0.13);
uniform vec3 entries[MAX_ENTRIES];
uniform vec4 entry_colors[MAX_ENTRIES];
uniform int entry_count = 0;
uniform float room_scale = 1.0;
uniform float reach = 1.4;

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 col = base_color;
	for (int i = 0; i < MAX_ENTRIES; i++) {
		if (i >= entry_count) break;
		float d = distance(world_pos, entries[i]) / room_scale;
		col += entry_colors[i].rgb * entry_colors[i].a * exp(-pow(d / reach, 2.0)) * 0.9;
	}
	ALBEDO = col;
}
