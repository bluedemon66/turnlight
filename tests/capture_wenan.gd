extends SceneTree

## 文案 0.6（合并星彤的文案）的截图：第 1、7、12 天的日志，第 6、7 天图鉴里的光源母体 / 阳光花，第 9 天的灯笼草。
## 带窗口跑：godot --path . -s res://tests/capture_wenan.gd
## 图存到 docs/ui-mockup/iterate/文案/。脚本跑的不读写 user://。
var directory := "res://docs/ui-mockup/iterate/文案/"
var game: Node
var hud: Control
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
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	for day in [1, 7, 12]:
		await _open(day)
		hud.get_node("JournalTab").pressed.emit()
		await _wait(0.6)
		await _shot("d%02d-journal" % day)
		var log := hud.get_node("Journal").find_child("JournalText", true, false) as Label
		print("---- day %d journal ----\n%s" % [day, log.text])
		hud.get_node("JournalTab").pressed.emit()
	for pair in [[6, "sun"], [7, "sun"], [9, "lantern"], [6, "pansy"]]:
		await _open(pair[0])
		game.call("OpenCodexForTest", pair[1])
		await _wait(0.6)
		await _shot("d%02d-codex-%s" % pair)
		hud.get_node("JournalTab").pressed.emit()
	print("wenan capture: %d PNG, %d failures" % [saved, failures])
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

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path(directory.path_join(stem + ".png"))
	if root.get_texture().get_image().save_png(path) == OK:
		saved += 1
		print("saved ", stem)
	else:
		failures += 1
		push_error("Capture failed at " + stem)
