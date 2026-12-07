shader_type canvas_item;
// 迭代 5: the bamboo / vine rig (BambooRig). The rig used to rebuild all its shapes (tens of thousands of vertices)
// every few frames only to sway; now the shapes are built without the sway and this moves them sideways, more
// toward the top (as BambooRig.Axis does), so a rig standing still is not rebuilt at all.
// Vertices whose UV.x was pushed up by 2 (the lamp, the glass, the hole) stay where they are.
#include "res://shaders/feed_grade.gdshaderinc"
uniform float foot_y = 0.0;   // the foot and the top of the stalk in the rig's drawing space
uniform float top_y = -100.0;
uniform float sway_px = 0.0;  // the sway at the top, in pixels

void vertex() {
	if (UV.x > 1.5) {
		UV.x -= 2.0;
	} else {
		float k = clamp((foot_y - VERTEX.y) / max(foot_y - top_y, 1.0), 0.0, 1.3);
		VERTEX.x += sway_px * pow(k, 1.6);
	}
}

void fragment() {
	COLOR = texture(TEXTURE, UV) * COLOR;
	COLOR.rgb = feed_grade_color(COLOR.rgb);
}
