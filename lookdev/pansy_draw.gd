extends Node2D
## 用代码画的三色堇。growth 0～1 连续生长；form 是当前形态（0 青 1 黄 2 绿），
## progress 0～1 是轮换进度：花瓣一片片换成下一形的颜色。画在 400×400 的画布上，地面在 (200, 388)。

const FORMS := [Color(0.60, 0.84, 0.88), Color(0.97, 0.78, 0.24), Color(0.56, 0.80, 0.42)]
const INK := Color(0.09, 0.12, 0.13)
const LEAF := Color(0.33, 0.47, 0.31)
const LEAF_LIGHT := Color(0.47, 0.62, 0.40)
const STEM := Color(0.38, 0.52, 0.30)
const BLOTCH := Color(0.22, 0.13, 0.34)
const GROUND := Vector2(200, 388)

var growth := 1.0
var form := 0
var progress := 0.0
var wilt := 0.0
var phase := 0.0
var t := 0.0

func _process(delta: float) -> void:
	t += delta
	queue_redraw()

func _ellipse(center: Vector2, rx: float, ry: float, angle: float, pinch := 0.0) -> PackedVector2Array:
	var pts := PackedVector2Array()
	for i in 28:
		var a := TAU * i / 28.0
		var x := cos(a)
		var y := sin(a)
		var k := 1.0 - pinch * (0.5 - 0.5 * x)      # 朝花心的一头收窄
		pts.append(center + Vector2(x * rx, y * ry * k).rotated(angle))
	return pts

func _shape(pts: PackedVector2Array, fill: Color, line := 2.2) -> void:
	draw_colored_polygon(pts, fill)
	var closed := pts.duplicate()
	closed.append(pts[0])
	draw_polyline(closed, INK, line, true)

func _leaf(base: Vector2, angle: float, length: float, width: float) -> void:
	var dir := Vector2.from_angle(angle)
	var side := dir.orthogonal()
	var pts := PackedVector2Array()
	for i in 13:
		var u := i / 12.0
		pts.append(base + dir * length * u + side * width * sin(PI * pow(u, 0.75)) * 0.5)
	for i in 13:
		var u := 1.0 - i / 12.0
		pts.append(base + dir * length * u - side * width * sin(PI * pow(u, 0.75)) * 0.5)
	_shape(pts, LEAF)
	var hi := PackedVector2Array()
	for i in 9:
		var u := 0.12 + 0.7 * i / 8.0
		hi.append(base + dir * length * u + side * width * sin(PI * pow(u, 0.75)) * 0.22)
	draw_polyline(hi, LEAF_LIGHT, 3.0, true)
	draw_line(base, base + dir * length * 0.9, INK.lerp(LEAF, 0.35), 1.6, true)

func _flower(at: Vector2, size: float, index: int, open: float) -> void:
	var here: Color = FORMS[form]
	var next: Color = FORMS[(form + 1) % 3]
	# 5 片花瓣：后面两片、两侧两片、前面一片。换色顺序从后往前。
	var petals := [[-2.05, 0.95, 0.9], [-1.1, 0.95, 0.9], [2.75, 0.88, 0.95], [0.4, 0.88, 0.95], [1.5708, 0.92, 1.15]]
	var changed := int(floor(progress * 5.0 + 0.001))
	var blend := fposmod(progress * 5.0, 1.0)
	var nod := 0.06 * sin(t * 1.1 + phase + index * 1.7)
	for i in 5:
		var a: float = petals[i][0] + nod
		var c := here
		if i < changed: c = next
		elif i == changed: c = here.lerp(next, smoothstep(0.0, 1.0, blend))
		var shade := 0.86 if i < 2 else 1.0
		var r: float = size * petals[i][1] * open
		var center := at + Vector2.from_angle(a) * r * 0.62
		_shape(_ellipse(center, r * 0.72, r * 0.62 * petals[i][2], a, 0.45), Color(c.r * shade, c.g * shade, c.b * shade))
		draw_colored_polygon(_ellipse(center + Vector2.from_angle(a) * r * 0.12, r * 0.4, r * 0.3 * petals[i][2], a, 0.3), c.lightened(0.22))
		if i >= 2:      # 花脸：从花心放出去的深色纹
			for k in 5:
				var b := a + (k - 2) * 0.2
				draw_line(at + Vector2.from_angle(b) * size * 0.1, at + Vector2.from_angle(b) * r * (0.62 - 0.07 * abs(k - 2)), BLOTCH, 2.4 * open, true)
	draw_circle(at, size * 0.13 * open, Color(1.0, 0.74, 0.2))
	draw_arc(at, size * 0.13 * open, 0, TAU, 16, INK, 1.6, true)

func _draw() -> void:
	var g := clampf(growth, 0.0, 1.0)
	var droop := wilt
	# 叶丛：先画后面的，再画前面的
	var leaves := [[-2.75, 0.9], [-0.4, 0.9], [-2.2, 1.0], [-0.95, 1.0], [-3.0, 0.72], [-0.12, 0.72], [-1.57, 0.8]]
	var lg := smoothstep(0.0, 0.55, g)
	for i in leaves.size():
		if i >= 3 + int(lg * 4.0): break
		var a: float = leaves[i][0] + 0.04 * sin(t * 0.9 + phase + i)
		a = lerpf(a, 0.25 if cos(a) > 0.0 else PI - 0.25, droop * 0.7)
		_leaf(GROUND + Vector2(0, -4), a, 105.0 * leaves[i][1] * (0.35 + 0.65 * lg), 50.0 * (0.4 + 0.6 * lg))
	# 花茎和花
	var fg := smoothstep(0.35, 1.0, g)
	if fg <= 0.0: return
	var stems := [[-0.02, 265.0, 1.0], [-0.46, 205.0, 0.86], [0.44, 190.0, 0.8]]
	var count := 1 + int(fg * 2.01)
	for s in range(count - 1, -1, -1):
		var lean: float = stems[s][0] + 0.035 * sin(t * 0.8 + phase + s * 2.1) + droop * (0.9 if s != 1 else -0.9)
		var h: float = stems[s][1] * (0.3 + 0.7 * fg) * (1.0 - 0.35 * droop)
		var top := GROUND + Vector2(sin(lean) * h * 0.75, -cos(lean) * h)
		var ctrl := GROUND + Vector2(sin(lean) * h * 0.1, -h * 0.62)
		var pts := PackedVector2Array()
		for i in 15:
			var u := i / 14.0
			pts.append(GROUND.lerp(ctrl, u).lerp(ctrl.lerp(top, u), u))
		draw_polyline(pts, INK, 7.0, true)
		draw_polyline(pts, STEM, 3.6, true)
		_flower(top, 62.0 * stems[s][2], s, 0.45 + 0.55 * smoothstep(0.0, 0.8, fg - 0.25 * s))
