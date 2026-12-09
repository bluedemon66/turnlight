extends SceneTree

## 迭代 8：标题、Esc 菜单、设置、存档、结尾之后。
## headless：godot --headless --path . --script res://tests/shell_iterate08.gd --fixed-fps 60
## 带窗口拍图：godot --path . --script res://tests/shell_iterate08.gd -- capture
## （截图放 docs/ui-mockup/iterate/08/）

const OUT := "res://docs/ui-mockup/iterate/08/"
var game: Node
var hud: Control
var capture := false


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	capture = OS.get_cmdline_user_args().has("capture")
	if capture:
		DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)

	# Scripted runs go straight into day 1, as before.
	if not _check(not game.call("TitleShownForTest") and game.call("DayForTest") == 1 and (game.get_node("Hud") as CanvasLayer).visible, "scripted run skips the title"):
		return

	# The title over the empty field, the light sweeping.
	game.call("ShowTitleForTest")
	await _wait(capture, 2.5)
	if not _check(game.call("TitleShownForTest") and not (game.get_node("Hud") as CanvasLayer).visible and not game.call("ClockRunsForTest"), "title shows over the field, the HUD hidden, no clock"):
		return
	await _capture("title.png")
	await _wait(capture, 3.0)
	await _capture("title-later.png")
	game.call("OpenSettingsForTest")
	await _frames(3)
	if not _check(game.call("SettingsShownForTest"), "settings open from the title"):
		return
	await _capture("settings.png")
	game.call("PressEscapeForTest")
	await _frames(2)
	if not _check(not game.call("SettingsShownForTest") and game.call("TitleShownForTest"), "Esc closes the settings back to the title"):
		return

	# A broken save opens the saved day on its expected field, never crashes.
	if not _check(game.call("ContinueFromJsonForTest", "{\"day\": 4, \"plants\": [{\"slot\": 999") == "opening" and game.call("DayForTest") == 4 and not game.call("TitleShownForTest"), "a broken save falls back to the day's opening"):
		return
	if not _check(game.call("ContinueFromJsonForTest", "{\"Day\":4,\"GridSize\":4,\"CampaignSeed\":1,\"Plants\":[{\"Slot\":3,\"Plant\":{\"Species\":\"nonsense\"}}]}") == "opening", "a save with an unknown plant falls back"):
		return

	# The field a day opened with comes back as it was (day 9: panes broken, a column, lantern seeds).
	game.call("JumpToDayForTest", 9)
	await _frames(2)
	var start: String = game.call("DayStartJsonForTest")
	game.call("SetPlantForTest", 7, -1, 0, 0, false, 0)
	game.call("AdvanceForTest", 30.0)
	if not _check(game.call("DayStartJsonForTest") == start, "the save is the day's opening, not what happened since"):
		return
	game.call("ShowTitleForTest")
	await _frames(2)
	if not _check(game.call("ContinueFromJsonForTest", start) == "resumed" and game.call("DayForTest") == 9 and game.call("DayStartJsonForTest") == start and game.call("StatusForTest") == "Playing", "continue opens the saved day as it was"):
		return
	if not _check(game.call("PaneBrokenForTest", 1) and game.call("SpeciesAtForTest", 7) == "sun", "saved panes and plants are back"):
		return

	game.call("ShowTitleForTest")
	await _wait(capture, 1.5)
	if not _check(str(game.call("TitleContinueForTest")).contains("9"), "the title offers to continue the saved day"):
		return
	await _capture("title-continue.png")

	# Esc on a day that can be paused: the clock stops while the menu is open.
	game.call("JumpToDayForTest", 3)
	await _frames(2)
	(hud.get_node("Pause") as Button).pressed.emit()   # start the clock
	await _frames(2)
	if not _check(game.call("ClockRunsForTest"), "day 3 clock runs"):
		return
	game.call("AdvanceForTest", 20.0)
	game.call("PressEscapeForTest")
	await _frames(3)
	if not _check(game.call("MenuShownForTest") and not game.call("ClockRunsForTest") and game.call("MenuStateForTest") == "已暂停。", "Esc pauses day 3 under the menu"):
		return
	await _capture("pause-d03.png")
	game.call("OpenSettingsForTest")
	await _frames(3)
	await _capture("settings-over-menu.png")
	game.call("PressEscapeForTest")
	game.call("PressEscapeForTest")
	await _frames(2)
	if not _check(not game.call("MenuShownForTest") and game.call("ClockRunsForTest"), "Esc twice: settings, then the menu closes and the clock runs again"):
		return

	# From day 7 the monitor cannot be stopped: the menu opens over the running day.
	game.call("JumpToDayForTest", 8)
	await _frames(2)
	(hud.get_node("Pause") as Button).pressed.emit()
	await _frames(2)
	game.call("AdvanceForTest", 15.0)
	game.call("PressEscapeForTest")
	await _frames(3)
	if not _check(game.call("MenuShownForTest") and game.call("ClockRunsForTest") and game.call("MenuStateForTest") == "没有人会来按下暂停，时间照常在走。", "day 8: the menu opens, the clock keeps running"):
		return
	await _capture("pause-d08.png")
	game.call("PressEscapeForTest")
	await _frames(2)

	# After the ending: black, two lines, the name; a click goes back (to day 1 in a scripted run).
	game.call("JumpToDayForTest", 12)
	await _frames(2)
	game.call("EndingForTest")
	await _frames(2)
	# 追加版: the ending has more steps now (拉灯与环视): skip until the black screen, not a fixed count.
	for i in 20:
		if game.call("EndedForTest"):
			break
		game.call("SkipStoryForTest")
		await _frames(2)
	if not _check(game.call("EndedForTest"), "ending reached"):
		return
	game.call("SkipStoryForTest")
	await _wait(capture, 1.0)
	if not _check(game.call("StoryCaptionForTest").begins_with("植物日记 · 第 12 天"), "the first line after the ending"):
		return
	await _capture("ending-1.png")
	game.call("SkipStoryForTest")
	await _wait(capture, 1.0)
	await _capture("ending-2.png")
	game.call("SkipStoryForTest")
	await _wait(capture, 3.0)
	if not _check(game.call("StoryCaptionForTest") == "一束光线", "the name last"):
		return
	await _capture("ending-3.png")
	game.call("SkipStoryForTest")
	await _frames(3)
	if not _check(game.call("DayForTest") == 1 and not game.call("StoryRunningForTest"), "a click after the name starts over"):
		return

	game.call("ShowTitleForTest")
	await _wait(capture, 1.5)
	await _capture("title-after-ending.png")

	print("shell_iterate08: all checks passed")
	quit(0)


func _capture(name: String) -> void:
	if not capture:
		return
	await RenderingServer.frame_post_draw
	root.get_viewport().get_texture().get_image().save_png(ProjectSettings.globalize_path(OUT + name))


func _wait(really: bool, seconds: float) -> void:
	if really:
		await create_timer(seconds).timeout
	else:
		await _frames(3)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _check(ok: bool, what: String) -> bool:
	if not ok:
		push_error("FAIL: " + what)
		quit(1)
	return ok
