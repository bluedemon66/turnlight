extends SceneTree

## 追加版（12-07）拟人化的帧率：第 12 天把 7×7 摆满（空格里轮流放场上已有的几种植物，母株 / 平常交替），
## default 方案，medium，量 5 轮取中位。脸的开关是环境变量，一次只能量一种，所以开和关各跑若干遍交替着来：
##   PLANT_FACES=0 godot --path . -s res://tests/perf_faces.gd
##   PLANT_FACES=1 godot --path . -s res://tests/perf_faces.gd
## 带窗口跑（不要 --fixed-fps）。PERF_SHOT=1 时存一张图。不读写 user://。
var game: Node
var bot: Node
const SECONDS := 2.5
const ROUNDS := 5

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	Engine.max_fps = 0
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	game.call("SetQualityForTest", "medium")
	game.call("SetAutoQualityForTest", false)
	bot.call("LoadLateOpening", game, 12)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	bot.call("Begin")
	bot.call("Play", game, 40.0)
	await _wait(2.0)
	var grid: int = game.call("GridForTest")
	var kinds := []
	for slot in grid * grid:
		var s: String = game.call("SpeciesAtForTest", slot)
		if s != "" and s != "bamboo" and not kinds.has(s): kinds.append(s)
	var filled := 0
	for slot in grid * grid:
		if game.call("SpeciesAtForTest", slot) != "" or not game.call("IsPitEmptyForTest", slot) or kinds.is_empty():
			continue
		game.call("SetPlantForTest", slot, 3 if filled % 2 == 0 else 2, 0.0, 0.0, false, 0)
		game.call("SetSpeciesAtForTest", slot, kinds[filled % kinds.size()])
		filled += 1
	var plants := 0
	for slot in grid * grid:
		if game.call("SpeciesAtForTest", slot) != "": plants += 1
	await _wait(3.0)
	var runs := []
	for round in ROUNDS:
		runs.append(await _measure())
	runs.sort()
	print("PERF faces=%s 第 12 天 %d×%d 场上 %d 株（补了 %d 株，种类 %s） 中位 %.1f fps  各轮 %s" % [OS.get_environment("PLANT_FACES"), grid, grid, plants, filled, str(kinds), runs[ROUNDS / 2], str(runs.map(func(x): return snappedf(x, 0.1)))])
	if OS.get_environment("PERF_SHOT") != "":
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png(ProjectSettings.globalize_path("res://docs/ui-mockup/iterate/final2/拟人化/小修_第12天摆满7x7.png"))
	quit(0)

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _measure() -> float:
	for i in 10:
		await process_frame
	var start := Time.get_ticks_usec()
	var frames := 0
	while Time.get_ticks_usec() - start < SECONDS * 1000000.0:
		await process_frame
		frames += 1
	return frames / ((Time.get_ticks_usec() - start) / 1000000.0)
