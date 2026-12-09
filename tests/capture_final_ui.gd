extends SceneTree

## 最终版（12-07）UI 逐屏：capture_ui_finish.gd 和 capture_dawn.gd 没拍到的几屏，default 和 dawn 各一张。
## 带窗口跑（不要 --fixed-fps）：UI_FINISH=1 godot --path . -s res://tests/capture_final_ui.gd
## 图存到 docs/ui-mockup/iterate/final/ui/<场面>-<方案>.png：标题、设置、Esc 菜单（第 3 天、第 8 天）、
## 图鉴长条目（窜天竹、菩提藤）、第 12 天的日志面板、第 10 天任务行。不读写 user://。
var directory := "res://docs/ui-mockup/iterate/final/ui/"
var game: Node
var hud: Control
var bot: Node

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	game.call("ShowTitleForTest")
	await _wait(2.5)
	await _looks("title")
	game.call("OpenSettingsForTest")
	await _wait(0.4)
	await _looks("settings")
	game.call("PressEscapeForTest")

	await _open(3)
	hud.get_node("Pause").pressed.emit()
	await _wait(0.3)
	game.call("PressEscapeForTest")
	await _wait(0.4)
	await _looks("menu-d03")
	game.call("PressEscapeForTest")

	await _open(8)
	hud.get_node("Pause").pressed.emit()
	await _wait(0.3)
	game.call("PressEscapeForTest")
	await _wait(0.4)
	await _looks("menu-d08")
	game.call("PressEscapeForTest")

	await _open(12)
	for id in ["bamboo", "bodhi"]:
		game.call("OpenCodexForTest", id)
		await _wait(0.6)
		await _looks("codex-" + id)
	hud.get_node("JournalTab").pressed.emit()
	await _wait(0.3)
	hud.get_node("JournalTab").pressed.emit()
	await _wait(0.5)
	await _looks("journal-d12")
	hud.get_node("JournalTab").pressed.emit()

	# 第 10 天：有「破顶前没有植株死亡」的任务行；让一株死掉看划掉态。
	await _open(10)
	hud.get_node("Pause").pressed.emit()
	await _wait(0.5)
	await _looks("tasks-d10")
	for second in 120:
		game.call("AdvanceForTest", 1.0)
		await process_frame
		if game.call("StatusForTest") != "Playing":
			break
	await _wait(0.8)
	await _looks("tasks-d10-later")
	game.call("SetLookForTest", "default")
	quit(0)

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

func _looks(stem: String) -> void:
	var keep := Engine.time_scale
	Engine.time_scale = 0.02
	for look in ["default", "dawn"]:
		game.call("SetLookForTest", look)
		await _wait(0.5)
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png(ProjectSettings.globalize_path(directory.path_join("%s-%s.png" % [stem, look])))
	game.call("SetLookForTest", "default")
	Engine.time_scale = keep

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame
