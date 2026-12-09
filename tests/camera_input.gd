extends SceneTree

## 镜头可控（12-07）后的鼠标输入：点击（按下再松开）照常播种、开信息卡；按住拖动只转镜头、不触发点击；
## 滚轮推近后再点格子仍点中同一格；换天后镜头回到看全场。带窗口、--fixed-fps 60 运行。
## 迭代 14：镜头动画的等待改按引擎时间（原 20 / 40 / 60 帧 = 60 帧每秒时的秒数），headless 不加 --fixed-fps 也一样。
var game: Node
var hud: Control
var view: Node

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	view = game.find_child("Chamber", true, false)
	game.call("JumpToDayForTest", 2)
	await _frames(3)
	var seeds := hud.get_node("Seeds") as Button
	var before := seeds.text
	_click(seeds.get_global_rect().get_center())
	await _frames(2)
	# 拖动：从 A1 按下，拖 120 像素再松开，不该播种。
	var a1: Vector2 = game.call("CellScreen", 0)
	_press(a1, true)
	for i in 12:
		_move(a1 + Vector2(10 * (i + 1), 0), Vector2(10, 0), true)
		await process_frame
	_press(a1 + Vector2(120, 0), false)
	await _seconds(20 / 60.0)
	if not _check(game.call("StageAtForTest", 0) < 0 and game.call("StageAtForTest", 1) < 0, "a drag does not sow"): return
	if not _check(view.get("CameraMoved"), "the drag turned the camera"): return
	# 转过之后点 A1（位置变了，重新取）：应该播下一颗。
	_click(game.call("CellScreen", 0))
	await _frames(3)
	if not _check(game.call("StageAtForTest", 0) >= 0, "A1 has a plant"): return
	# 滚轮推近，再点 B1。
	for i in 4:
		_wheel(Vector2(640, 360))
	await _seconds(40 / 60.0)
	var count := seeds.text
	_click(game.call("CellScreen", 1))
	await _frames(3)
	if not _check(game.call("StageAtForTest", 1) >= 0, "a click after zooming sows B1"): return
	# 换天：回到看全场（角度保留）。
	game.call("JumpToDayForTest", 3)
	await _seconds(60 / 60.0)
	var all_in := true
	var n: int = view.get("GridSize")
	for slot in [0, n * n - 1]:
		var p: Vector2 = game.call("CellScreen", slot)
		all_in = all_in and p.x > 0 and p.x < 1280 and p.y > 0 and p.y < 720
	if not _check(all_in, "a new day shows the whole field again (grid %d, %s %s)" % [n, game.call("CellScreen", 0), game.call("CellScreen", n * n - 1)]): return
	print("PASS camera input")
	quit(0)

func _check(ok: bool, what: String) -> bool:
	if not ok:
		push_error("FAIL camera input: " + what)
		quit(1)
	return ok

## Engine seconds (sum of frame deltas): game time with --fixed-fps 60, real time without.
func _seconds(limit: float) -> void:
	var waited := 0.0
	while waited < limit:
		await process_frame
		waited += game.get_process_delta_time()

func _frames(n: int) -> void:
	for i in n:
		await process_frame

func _move(point: Vector2, rel: Vector2, held: bool) -> void:
	var motion := InputEventMouseMotion.new()
	motion.position = point
	motion.global_position = point
	motion.relative = rel
	motion.button_mask = MOUSE_BUTTON_MASK_LEFT if held else 0
	root.push_input(motion, true)

func _press(point: Vector2, down: bool) -> void:
	_move(point, Vector2.ZERO, false)
	var e := InputEventMouseButton.new()
	e.position = point
	e.global_position = point
	e.button_index = MOUSE_BUTTON_LEFT
	e.button_mask = MOUSE_BUTTON_MASK_LEFT if down else 0
	e.pressed = down
	root.push_input(e, true)

func _click(point: Vector2) -> void:
	_press(point, true)
	_press(point, false)

func _wheel(point: Vector2) -> void:
	var e := InputEventMouseButton.new()
	e.position = point
	e.global_position = point
	e.button_index = MOUSE_BUTTON_WHEEL_UP
	e.pressed = true
	root.push_input(e, true)
