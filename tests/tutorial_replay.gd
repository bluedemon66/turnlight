extends SceneTree

## 12-09 新手引导重放：走完（或跳过）引导之后，设置里还能再进。
##   godot --headless --path . --script res://tests/tutorial_replay.gd
var game: Node
var failed := false


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	game.call("EnableGuideForTest")
	await _frames(4)
	_check(game.call("TutorialStepForTest") == "G01", "day 1 asks first")
	game.call("TutorialChooseForTest", 1)   # 「直接开始」: the tutorial is over and remembered
	await _frames(3)
	_check(game.call("TutorialStepForTest") == "", "skipping ends the tutorial")
	_check(not game.call("TutorialSettingForTest"), "and the settings switch goes off by itself")
	game.call("JumpToDayForTest", 2)
	await _frames(3)
	game.call("JumpToDayForTest", 1)
	await _frames(4)
	_check(game.call("TutorialStepForTest") == "", "a finished tutorial is not asked again by itself")
	game.call("JumpToDayForTest", 3)
	await _frames(3)
	game.call("SwitchTutorialSettingForTest", true)   # 设置里把「新手引导」打开（游戏进行中）
	await _frames(4)
	_check(game.call("TutorialStepForTest") == "", "switching it on mid-game does not start it")
	_check(game.call("DayForTest") == 3, "and does not move the player off the day")
	game.call("JumpToDayForTest", 1)   # 新一局走到第 1 天
	await _frames(4)
	_check(game.call("TutorialStepForTest") == "G01", "the next time day 1 starts it asks again")
	game.call("TutorialChooseForTest", 0)
	await _frames(3)
	_check(game.call("TutorialStepForTest") == "G02", "and it can be walked through")
	_check(game.call("TutorialSettingForTest"), "the switch stays on while the tutorial runs")
	await _skip_paths()
	print("tutorial_replay: ", "FAILED" if failed else "ok")
	quit(1 if failed else 0)


func _check(ok: bool, what: String) -> void:
	if what == "":
		return
	if not ok:
		failed = true
		print("FAIL: ", what)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


## 12-10 受控引导：中途跳过 / 重来 / 90 秒选退出，第 1 天都回到普通版（60 秒、空田、2 颗种子、没有雾），设置里的引导关掉。
func _skip_paths() -> void:
	for way in ["restart", "skip", "idle"]:
		game.call("SwitchTutorialSettingForTest", true)
		game.call("EnableGuideForTest")
		await _frames(4)
		_check(game.call("TutorialStepForTest") == "G01", "%s: day 1 asks" % way)
		game.call("TutorialChooseForTest", 0)
		await _frames(3)
		_check(game.call("TutorialStepForTest") == "G02" and game.call("GuidedDayForTest") and absf(game.call("RemainingForTest") - 600.0) < 1.0, "%s: the guided day (600 s) begins" % way)
		game.call("TutorialClickForTest")
		await _frames(3)
		current_scene.get_node("Hud/Root/Seeds").pressed.emit()
		await _frames(3)
		game.call("PressPitForTest", 1)
		await _frames(3)
		_check(not game.call("IsPitEmptyForTest", 1), "%s: a seed is down" % way)
		match way:
			"restart":
				current_scene.get_node("Hud/Root/Restart").pressed.emit()
			"skip":
				current_scene.get_node("Hud/Root/Tutorial").find_child("Skip", true, false).pressed.emit()
			"idle":
				game.call("TutorialIdleForTest", 100.0)
				await _frames(3)
				_check(game.call("TutorialAskingForTest"), "idle: 90 seconds ask")
				game.call("TutorialChooseForTest", 1)
		await _frames(4)
		_check(game.call("TutorialStepForTest") == "" and not game.call("TutorialBlockingForTest"), "%s: the tutorial is over" % way)
		_check(not game.call("GuidedDayForTest") and game.call("DayForTest") == 1, "%s: day 1 is the plain one" % way)
		_check(absf(game.call("RemainingForTest") - 60.0) < 1.0 and game.call("IsPitEmptyForTest", 1) and game.call("SeedsForTest") == 2 and not game.call("FogActiveForTest"), "%s: 60 s, an empty field, 2 seeds, no fog" % way)
		_check(not game.call("TutorialSettingForTest") and game.call("WrapNextForTest") < 0, "%s: the settings switch is off and no wrap-up waits" % way)
