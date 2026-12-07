shader_type canvas_item;
// 迭代 5: the floor's unchanging noise baked once per field size (ChamberView.BakeFloor), so chamber_floor only
// reads it back and computes light and fog every frame. On the dev machine's integrated graphics the noise was
// about 13 ms of the frame on day 12.
// mode 0, the stone plate (extent = half its size in x and z): R grain, G moss, B crack distance ×4, A crack mask.
// mode 1, the soil of the pits: R clumps, G furrow wobble.
render_mode blend_disabled, unshaded;
#include "res://shaders/floor_noise.gdshaderinc"
uniform int mode = 0;
uniform vec2 extent = vec2(10.0);
uniform float grid_size = 5.0;
void fragment() {
	vec2 p = (UV * 2.0 - 1.0) * extent;
	vec2 id, f; float jw; bool in_field;
	if (mode == 0) {
		slab_at(p, grid_size, id, f, jw, in_field);
		float rnd = hash(id + 3.7);
		float grain = fbm(p * 2.3 + rnd * 20.0);
		float moss = fbm(p * 0.9 + 31.0);
		float crack = clamp(abs(fbm(p * 1.6 + 11.0) - 0.5) * 4.0, 0.0, 1.0);
		float mask = vnoise(p * 0.7 + 5.0);
		COLOR = vec4(grain, moss, crack, mask);
	} else {
		id = floor(p + grid_size * 0.5);
		float rnd = hash(id + 3.7);
		COLOR = vec4(fbm(p * 5.0 + rnd * 40.0), vnoise(p * 4.0 + rnd * 9.0), 0.0, 1.0);
	}
}
