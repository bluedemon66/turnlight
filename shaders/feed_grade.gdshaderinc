// 迭代 5: the camera feed's colour grade (cool shadows, warm highlights; a little more colour in 破顶期), as
// chamber_post does it to the whole picture. With the default quality chamber_post no longer reads the screen
// (on the dev machine that copy cost 15–25 ms a frame), so the 2D pictures grade themselves with this, and the 3D
// gets the same curve through the WorldEnvironment's colour correction (ChamberView.FeedGradeLut).
// feed_grade: 1 while the grade is done this way, 0 when chamber_post does it (high quality).
global uniform float feed_grade;
global uniform float feed_live;
// 迭代 10: 画面方案 (ChamberLook): 0 default, 1 纸上记录, 2 温室清晨, 3 夜视监控. Default leaves everything as it was.
global uniform float look;

// The look's curve for the 2D pictures (plants, bamboo, shadows). The 3D gets its own through ChamberLook.SceneGrade.
vec3 look_color(vec3 col) {
	if (look < 0.5) return col;
	float lum = dot(col, vec3(0.3, 0.59, 0.11));
	if (look < 1.5) {
		// Paper: the drawing's ink stays ink, the colour thins to a wash and warms to the paper.
		col = mix(vec3(lum), col, 0.6) * vec3(1.03, 0.99, 0.9);
		return col * 0.9 + vec3(0.07, 0.06, 0.04);
	}
	if (look < 2.5) {
		// Dawn: cool lifted shadows, warmer light, a little more colour.
		col = col * 0.9 + vec3(0.03, 0.05, 0.07) * (1.0 - smoothstep(0.0, 0.6, lum));
		col = mix(col, col * vec3(1.07, 1.0, 0.87), smoothstep(0.4, 0.95, lum));
		return mix(vec3(dot(col, vec3(0.3, 0.59, 0.11))), col, 1.1);
	}
	// Night vision: one green by brightness (ChamberLook.FeedRamp, with less gain: lit flowers kept their drawing).
	float k = pow(clamp(lum * 0.95 + 0.02, 0.0, 1.0), 0.85);
	vec3 g = mix(vec3(0.0, 0.03, 0.012), vec3(0.38, 0.95, 0.46), k);
	return mix(g, vec3(0.9, 1.0, 0.88), smoothstep(0.78, 1.0, k));
}

vec3 feed_grade_color(vec3 col) {
	if (look > 0.5) return look_color(col);
	if (feed_grade < 0.5) return col;
	float lum = dot(col, vec3(0.3, 0.59, 0.11));
	col = mix(col, col * vec3(0.95, 0.99, 1.06), 1.0 - smoothstep(0.0, 0.35, lum));
	col = mix(col, col * vec3(1.06, 1.0, 0.9), smoothstep(0.4, 0.9, lum));
	col = mix(vec3(dot(col, vec3(0.3, 0.59, 0.11))), col, 1.0 + 0.16 * feed_live);
	return col;
}
