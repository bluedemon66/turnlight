extends SceneTree

## 温室清晨做深收尾（12-07）的截图。带窗口跑（不要 --fixed-fps），UI 质感开着：
##   UI_FINISH=1 godot --path . -s res://tests/capture_dawn.gd
## 图存到 docs/ui-mockup/iterate/dawn/，文件名 dawn3_<场面>-<方案>.png：
##   第 4 天游玩中（default / dawn）；第 12 天 dawn：破顶直射光、抬头看破洞、结尾的灯；
##   UI：图鉴、商店、失败卡、引导气泡（default / dawn）。
## 另外检查切回 default 后暗色带隐藏、顶栏没有留下描边。不读写 user://。
var directory := "res://docs/ui-mockup/iterate/dawn/"
var game: Node
var hud: Control
var view: Node
var bot: Node
var saved := 0
var failures := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	view = game.find_child("Chamber", true, false)
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	# 第 4 天游玩中（和 capture_ui_finish.gd 的 d04-play 同样走法，便于和 dawn2_ 比）。
	await _open(4)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 30.0)
	await _wait(0.8)
	await _looks("d04-play")
	_check_default_clean()

	# 第 12 天 7×7，dawn。
	await _open(12)
	bot.call("Begin")
	bot.call("Play", game, 40.0)
	await _wait(2.5)
	game.call("SetLookForTest", "dawn")
	var broken := []
	for pane in range(1, 10):
		if game.call("PaneBrokenForTest", pane):
			broken.append(pane)
	print("d12 grid ", game.call("GridForTest"), " broken panes ", broken, " shafts [", view.call("ShaftsForTest"), "] column ", game.call("ColumnForTest"))
	await _wait(0.6)
	await _shot("d12-sun-dawn")
	var column: int = game.call("ColumnForTest")
	if column >= 0:
		game.call("GazeAtGlassForTest", column, 0.9, -1.0)
		await _wait(0.8)
		await _shot("d12-hole-dawn")
		game.call("RestoreCameraForTest")
		await _wait(0.4)
	else:
		print("d12: no column (bamboo through the glass), no hole shot")
	game.call("EndingForTest")
	await _wait(3.6)
	print("ending rig: ", game.call("EndingDebugForTest"), " caption ", game.call("StoryCaptionForTest"))
	await _shot("d12-ending-vine-dawn")
	await _wait(3.2)
	print("ending caption ", game.call("StoryCaptionForTest"))
	await _shot("d12-ending-lamp-dawn")
	await _wait(3.0)
	print("ending caption ", game.call("StoryCaptionForTest"))
	await _shot("d12-ending-light-dawn")
	for i in 8:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	game.call("SetLookForTest", "default")

	# UI：图鉴。
	await _open(6)
	game.call("OpenCodexForTest", "sun")
	await _wait(0.6)
	await _looks("ui-codex")
	hud.get_node("JournalTab").pressed.emit()
	# 商店。
	await _open(3)
	hud.get_node("Shop").pressed.emit()
	await _wait(0.5)
	await _looks("ui-shop")
	if hud.get_node("ShopRow").visible:
		hud.get_node("Shop").pressed.emit()
	# 失败卡：第 4 天什么都不做。
	await _open(4)
	hud.get_node("Pause").pressed.emit()
	for second in 200:
		if game.call("StatusForTest") != "Playing":
			break
		game.call("AdvanceForTest", 1.0)
		await process_frame
	var card := hud.get_node("Result") as Control
	for frame in 1200:
		if card.visible:
			break
		await process_frame
	await _wait(1.0)
	print("fail card: status ", game.call("StatusForTest"), " visible ", card.visible)
	await _looks("ui-fail")
	# 引导气泡（第 1 天新手引导：开场的提问，再选「带我走一遍」后的第一步）。
	game.call("EnableGuideForTest")
	await _wait(1.2)
	print("guide step ", game.call("TutorialStepForTest"), " text ", game.call("TutorialTextForTest"))
	await _looks("ui-guide-ask")
	game.call("TutorialChooseForTest", 0)
	await _wait(1.0)
	print("guide step ", game.call("TutorialStepForTest"), " text ", game.call("TutorialTextForTest"))
	await _looks("ui-guide-step")
	_check_default_clean()

	print("dawn capture: %d PNG, %d failures" % [saved, failures])
	quit(0 if failures == 0 else 1)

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
	await _wait(0.5)

## default 下：暗色带不存在或隐藏，顶栏的字没有 outline_size 覆盖。
func _check_default_clean() -> void:
	var veil := hud.get_node_or_null("DawnVeil") as Control
	var inked := 0
	for name in ["Cam", "Rec", "Day", "Level", "Clock", "Score", "Goal", "Tasks", "Points", "Opening"]:
		var node := hud.get_node_or_null(name)
		if node == null:
			continue
		for label in [node] + node.find_children("*", "Label", true, false):
			if label is Label and (label as Label).has_theme_constant_override("outline_size"):
				inked += 1
	var ok := (veil == null or not veil.visible) and inked == 0
	print("default clean: veil ", "none" if veil == null else ("visible" if veil.visible else "hidden"), ", outlined labels ", inked, " -> ", "OK" if ok else "FAIL")
	if not ok:
		failures += 1

func _looks(stem: String) -> void:
	Engine.time_scale = 0.02
	for look in ["default", "dawn"]:
		game.call("SetLookForTest", look)
		await _wait(0.5)
		await _shot("%s-%s" % [stem, look])
	game.call("SetLookForTest", "default")
	Engine.time_scale = 1.0

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path(directory.path_join("dawn3_" + stem + ".png"))
	if root.get_texture().get_image().save_png(path) == OK:
		saved += 1
		print("saved dawn3_", stem)
	else:
		failures += 1
		push_error("Capture failed at " + stem)
