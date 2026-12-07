extends SceneTree

## 最终版（12-07）的场面检查。带窗口跑（不要 --fixed-fps，竹藤动效按真实时间走）：
##   godot --path . -s res://tests/capture_final_scenes.gd -- <段落...>
## 段落：bamboo（第 8 天竹子拔节到破顶，每 0.2 秒一张）、vine（第 12 天藤从种下爬到缠灯，每 0.25 秒一张）、
## ending（藤缠灯后的结尾，default 和 dawn 各拍一遍）、sky（第 12 天 dawn：直射光、抬头看三个破洞）、
## turn（第 2 天三色堇换型，配合环境变量 PLANT_SLOW=0.1 慢放，每 0.25 秒一张裁剪图）、looks（四套方案各一张）。
## 图存到 docs/ui-mockup/iterate/final/<段落>/。不读写 user://。
var base := "res://docs/ui-mockup/iterate/final/"
var game: Node
var hud: Control
var view: Node
var bot: Node

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var parts := OS.get_cmdline_user_args()
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	view = game.find_child("Chamber", true, false)
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	if "bamboo" in parts: await _bamboo()
	if "vine" in parts: await _vine()
	if "ending" in parts:
		await _ending("default")
		await _ending("dawn")
	if "sky" in parts: await _sky()
	if "turn" in parts: await _turn()
	if "looks" in parts: await _all_looks()
	game.call("SetLookForTest", "default")
	quit(0)

func _bamboo() -> void:
	await _open(8)
	hud.get_node("Pause").pressed.emit()
	var marker: int = game.call("MarkerCellForTest")
	game.call("SetBambooForTest", marker, 3, 6.0)
	await _wait(1.0)
	var plan := {0: [4, 1.0], 8: [5, 2.0], 13: [5, 18.0], 17: [6, 0.0]}
	for i in 30:
		if plan.has(i):
			game.call("SetBambooForTest", marker, plan[i][0], plan[i][1])
			if plan[i][0] == 6: game.call("AdvanceForTest", 0.02)
		await _wait(0.2)
		await _shot("bamboo", "b%02d" % i)

func _vine() -> void:
	await _open(12)
	hud.get_node("Pause").pressed.emit()
	var column: int = game.call("ColumnForTest")
	var cap: int = game.call("VineCapForTest", column)
	print("vine: column ", column, " cap ", cap, " bamboo nodes ", game.call("NodesAtForTest", column))
	game.call("SetVineForTest", column, 1, 0, 0.0)
	await _wait(0.8)
	var shot := 0
	for nodes in range(0, cap):
		for half in 2:
			game.call("SetVineForTest", column, 2, nodes, 10.0 * half)
			for k in 1:
				await _wait(0.25)
				await _shot("vine", "v%02d" % shot)
				shot += 1
	game.call("SetVineForTest", column, 2, cap - 1, 19.0)
	await _wait(0.6)
	await _shot("vine", "v%02d" % shot)

func _ending(look: String) -> void:
	await _open(12)
	hud.get_node("Pause").pressed.emit()
	game.call("SetLookForTest", look)
	var column: int = game.call("ColumnForTest")
	var cap: int = game.call("VineCapForTest", column)
	game.call("SetVineForTest", column, 2, cap - 1, 10.0)
	await _wait(1.5)
	await _shot("ending", "%s-0-near-lamp" % look)
	game.call("GazeAtGlassForTest", column, 1.0, 1.5)
	await _wait(0.5)
	await _shot("ending", "%s-0b-near-lamp-up" % look)
	game.call("RestoreCameraForTest")
	game.call("SetVineForTest", column, 2, cap, 0.0)
	game.call("AdvanceForTest", 0.02)
	await _until_caption("藤缠住了灯。")
	print("ending ", look, ": ", game.call("EndingDebugForTest"))
	await _wait(1.6)
	await _shot("ending", "%s-1-gaze-a" % look)
	await _wait(2.2)
	await _shot("ending", "%s-2-gaze-b" % look)
	await _until_caption("灯被拉了下来。")
	await _wait(1.0)
	await _shot("ending", "%s-3-pull" % look)
	await _wait(1.6)
	await _shot("ending", "%s-4-pull-late" % look)
	await _until_caption("光铺满了整个穹顶。")
	await _wait(1.5)
	await _shot("ending", "%s-5-light" % look)
	for i in 40:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
		await process_frame

func _sky() -> void:
	await _open(12)
	bot.call("Begin")
	bot.call("Play", game, 40.0)
	game.call("SetLookForTest", "dawn")
	await _wait(3.0)
	await _shot("sky", "d12-sun-dawn")
	var n: int = game.call("GridForTest")
	for slot in n * n:
		if game.call("SpeciesAtForTest", slot) == "bamboo" and game.call("NodesAtForTest", slot) >= 6:
			game.call("GazeAtGlassForTest", slot, 0.9, -1.0)
			await _wait(0.9)
			await _shot("sky", "d12-hole-%02d-dawn" % slot)
			game.call("RestoreCameraForTest")
			await _wait(0.4)
	game.call("SetLookForTest", "default")
	await _wait(0.6)
	await _shot("sky", "d12-sun-default")

func _turn() -> void:
	await _open(2)
	for slot in 9:
		game.call("SetPlantForTest", slot, 3, 0.0, 0.0, false, 0)
		game.call("SetSpeciesAtForTest", slot, "pansy")
	hud.get_node("Pause").pressed.emit()
	for i in 3:
		view.call("ZoomCamera", 1.0, Vector2(540, 200))
	await _wait(1.0)
	for i in 110:
		await _wait(0.22)
		await RenderingServer.frame_post_draw
		var image := root.get_texture().get_image().get_region(Rect2i(240, 60, 800, 500))
		_save(image, "turn", "t%03d" % i)

func _all_looks() -> void:
	await _open(9)
	bot.call("Begin")
	bot.call("Play", game, 20.0)
	await _wait(1.5)
	for look in ["default", "dawn", "paper", "feed"]:
		game.call("SetLookForTest", look)
		await _wait(0.8)
		await _shot("looks", "d09-" + look)

func _open(day: int) -> void:
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	await _wait(0.4)

func _until_caption(text: String) -> void:
	var until := Time.get_ticks_msec() + 60000
	while Time.get_ticks_msec() < until and game.call("StoryCaptionForTest") != text:
		await process_frame

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	await process_frame
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(part: String, stem: String) -> void:
	await RenderingServer.frame_post_draw
	_save(root.get_texture().get_image(), part, stem)

func _save(image: Image, part: String, stem: String) -> void:
	var folder := ProjectSettings.globalize_path(base.path_join(part))
	DirAccess.make_dir_recursive_absolute(folder)
	image.save_png(folder.path_join(stem + ".png"))
