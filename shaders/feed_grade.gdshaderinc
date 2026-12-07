// 迭代 5: the camera feed's colour grade (cool shadows, warm highlights; a little more colour in 破顶期), as
// chamber_post does it to the whole picture. With the default quality chamber_post no longer reads the screen
// (on the dev machine that copy cost 15–25 ms a frame), so the 2D pictures grade themselves with this, and the 3D
// gets the same curve through the WorldEnvironment's colour correction (ChamberView.FeedGradeLut).
// feed_grade: 1 while the grade is done this way, 0 when chamber_post does it (high quality).
global uniform float feed_grade;
global uniform float feed_live;

vec3 feed_grade_color(vec3 col) {
	if (feed_grade < 0.5) return col;
	float lum = dot(col, vec3(0.3, 0.59, 0.11));
	col = mix(col, col * vec3(0.95, 0.99, 1.06), 1.0 - smoothstep(0.0, 0.35, lum));
	col = mix(col, col * vec3(1.06, 1.0, 0.9), smoothstep(0.4, 0.9, lum));
	col = mix(vec3(dot(col, vec3(0.3, 0.59, 0.11))), col, 1.0 + 0.16 * feed_live);
	return col;
}
