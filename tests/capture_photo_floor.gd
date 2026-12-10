extends SceneTree

## 12-10 贴图地面（interface.photoFloor：参考图的土 + 同画风混凝土）的效果图和帧率。由 capture_photo_floor.gd 改来。带窗口跑（1280×720，不要 --fixed-fps）：
##   godot --path . -s res://tests/capture_photo_floor.gd -- [after] [only9|only12] [perf]
## 每个场面拍两张：关掉贴图（SetPhotoFloorForTest false，就是原来的地板）存 改前/，打开存到目录本身（同一帧附近，场面相同）。
## 加 before 只拍关掉的那张。
## 场面：第 9 天（主光、破口天光、灯笼草的光、暗处植物）默认和温室清晨；推近看排线；第 3 天（4×4、雾）；第 12 天全景。
## perf：第 12 天默认镜头，素描开 / 关轮流各量 5 轮（每轮 2.5 秒）取中位。不读写 user://。
var directory := "res://docs/ui-mockup/iterate/final2/贴图地面2/木格/"   # 12-10 第二版；加 metal 拍金属格
var game: Node
var hud: Control
var view: Node
var bot: Node
var sketch := true
var prefix := ""

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	sketch = not ("before" in args)
	if "metal" in args:
		directory = "res://docs/ui-mockup/iterate/final2/贴图地面2/金属格/"
	if not sketch:
		directory = directory.path_join("改前")
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	view = game.find_child("Chamber", true, false)
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	_set_sketch(sketch)
	if game.has_method("SetPhotoRimForTest"):
		game.call("SetPhotoRimForTest", "metal" in args)
	print("window ", DisplayServer.window_get_size(), " sketch ", sketch)
	if "perf" in args:
		await _perf()
		quit(0)
		return
	if not ("only12" in args):
		await _day9()
	if not ("only9" in args):
		if not ("only12" in args):
			await _day3()
		await _day12()
	game.call("SetLookForTest", "default")
	Engine.time_scale = 1.0
	quit(0)

func _set_sketch(on: bool) -> void:
	if game.has_method("SetPhotoFloorForTest"):
		game.call("SetPhotoFloorForTest", on)

func _day9() -> void:
	await _open(9)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 12.0)
	var n: int = game.call("GridForTest")
	# 灯笼草：放在一个空着、没被照到、靠近植物的格子，存满光。
	var lantern := -1
	for slot in [n * 5 + 4, n * 5 + 3, n * 5 + 1, n * 4 + 5, n * 3 + 5]:
		if slot < n * n and game.call("SpeciesAtForTest", slot) == "" and not game.call("IsSlotLit", slot):
			lantern = slot
			break
	if lantern >= 0:
		game.call("SetPlantForTest", lantern, 3, 0.0, 0.0, false, 0)
		game.call("SetSpeciesAtForTest", lantern, "lantern")
		game.call("SetChargeForTest", lantern, 50.0)
	# 主光照着的两格里，不是光源母体的那一株拿掉，让光斑露出来。
	for slot in n * n:
		if game.call("IsSlotLit", slot) and game.call("SpeciesAtForTest", slot) == "pansy":
			game.call("SetPlantForTest", slot, -1, 0.0, 0.0, false, 0)
			break
	var row := []
	for slot in n * n:
		row.append("%s%s" % [game.call("SpeciesAtForTest", slot).substr(0, 2), "*" if game.call("IsSlotLit", slot) else ""])
	print("d09 lantern ", lantern, " field ", row)
	Engine.time_scale = 0.02
	await _wait(1.2)
	await _shot("效果图_第9天_默认")
	game.call("SetLookForTest", "dawn")
	await _wait(1.0)
	await _shot("效果图_第9天_温室清晨")
	game.call("SetLookForTest", "default")
	await _wait(0.6)
	# 推近：朝主光光斑的边上推五格。
	var lamp: Vector2 = game.call("CellScreen", game.call("LampTargetSlot"))
	Engine.time_scale = 1.0   # the camera eases with the game's time
	for i in 8:
		view.call("ZoomCamera", 1.0, lamp + Vector2(90, 60))
	await _wait(1.2)
	Engine.time_scale = 0.02
	await _wait(0.3)
	await _shot("推近_第9天_默认")
	game.call("SetLookForTest", "dawn")
	await _wait(0.8)
	await _shot("推近_第9天_温室清晨")
	game.call("SetLookForTest", "default")
	Engine.time_scale = 1.0

func _day3() -> void:
	await _open(3)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 37.0)
	Engine.time_scale = 0.02
	await _wait(1.2)
	await _shot("第3天_默认")
	Engine.time_scale = 1.0

func _day12() -> void:
	await _open(12)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 40.0)
	Engine.time_scale = 0.02
	await _wait(1.5)
	await _shot("第12天_全景_默认")
	game.call("SetLookForTest", "dawn")
	await _wait(1.0)
	await _shot("第12天_全景_温室清晨")
	game.call("SetLookForTest", "default")
	Engine.time_scale = 1.0

func _perf() -> void:
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	Engine.max_fps = 0
	await _open(12)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 40.0)
	await _wait(2.5)
	Engine.time_scale = 0.02   # the day must not end while measuring (the picture still draws every frame)
	var runs := {"on": [], "off": []}
	for round in 5:
		for mode in ["off", "on"]:
			_set_sketch(mode == "on")
			var fps: float = await _measure()
			runs[mode].append(fps)
			print("PERF d12 第%d轮 sketch %s %.1f fps" % [round + 1, mode, fps])
	for mode in runs:
		runs[mode].sort()
	print("PERF d12 中位 sketch on %.1f, off %.1f" % [runs["on"][2], runs["off"][2]])

func _measure() -> float:
	for i in 10:
		await process_frame
	var start := Time.get_ticks_usec()
	var frames := 0
	while Time.get_ticks_usec() - start < 2.5 * 1000000.0:
		await process_frame
		frames += 1
	return frames / ((Time.get_ticks_usec() - start) / 1000000.0)

func _open(day: int) -> void:
	Engine.time_scale = 1.0
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	await _wait(0.6)

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	await process_frame
	while Time.get_ticks_msec() < until:
		await process_frame

## after 时同一个场面拍两张：先关掉素描存到 改前/，再打开存到目录本身（时间放慢到 0.02 倍，场面不变）。
func _shot(stem: String) -> void:
	var targets := [[sketch, directory]]
	if sketch:
		targets = [[false, directory.path_join("改前")], [true, directory]]
	for t in targets:
		_set_sketch(t[0])
		for i in 3:
			await process_frame
		await RenderingServer.frame_post_draw
		DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(t[1]))
		var path := ProjectSettings.globalize_path(t[1].path_join(stem + ".png"))
		var ok := root.get_texture().get_image().save_png(path) == OK
		print("saved " if ok else "FAILED ", t[1].get_file(), "/", stem)
