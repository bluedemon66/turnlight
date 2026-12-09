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
	_check(game.call("TutorialStepForTest") == "A0", "day 1 asks first")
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
	_check(game.call("TutorialStepForTest") == "A0", "the next time day 1 starts it asks again")
	game.call("TutorialChooseForTest", 0)
	await _frames(3)
	_check(game.call("TutorialStepForTest") == "A1", "and it can be walked through")
	_check(game.call("TutorialSettingForTest"), "the switch stays on while the tutorial runs")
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
