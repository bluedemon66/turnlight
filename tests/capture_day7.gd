extends SceneTree

## 追加版：第 7 天开局演出的截图，每段 1～2 张，default 和 dawn 各一遍（各自从头放一遍整段演出）。
## 带窗口跑（不要 --headless）：godot --path . -s res://tests/capture_day7.gd
## 图存到 docs/ui-mockup/iterate/final2/第7天/，文件名 <方案>-<序号>-<场面>.png。不读写 user://。
var directory := "res://docs/ui-mockup/iterate/final2/第7天/"
var game: Node
var hud: Control


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)
	for look in ["default", "dawn"]:
		await _show(look)
	print("captured day 7 show")
	quit(0)


func _show(look: String) -> void:
	game.call("SetLookForTest", look)
	# As in play, day 6's field has been on screen before day 7 (the plants' faces start listening then).
	game.call("JumpToDayForTest", 6)
	await _wait(1.0)
	game.call("StartDay7ShowForTest", 3, 3)
	await _wait(2.5)   # the camera arrives
	game.call("PressKeyForTest", "A")
	await _wait(0.8)
	await _shot(look, "1a-看似正常")
	game.call("SelectForTest", 6)
	await _wait(0.5)
	await _shot(look, "1b-信息卡照常")
	game.call("SelectForTest", -1)
	hud.get_node("Pause").pressed.emit()
	await _until(func(): return game.call("Day7FailStageForTest") >= 1, 4.0)
	game.call("PressKeyForTest", "D")
	await _wait(0.06)
	await _shot(look, "2a-按键失效-光斑一动")
	await _until(func(): return game.call("RecTextForTest") == "● AUTO", 6.0)
	await _wait(0.3)
	await _shot(look, "2b-操作无响应-AUTO")
	await _until(func(): return game.call("Day7ShowPartForTest") == "wither", 6.0)
	await _wait(4.5)
	await _shot(look, "3a-枯-一株接一株")
	await _wait(4.2)
	await _shot(look, "3b-枯-最暗")
	await _until(func(): return game.call("Day7ShowPartForTest") == "wake", 3.0)
	await _wait(2.2)
	await _shot(look, "4a-阳光花亮起")
	await _until(func(): return game.call("StoryCaptionForTest") == "灯慢慢停住了。", 6.0)
	await _wait(0.5)
	await _shot(look, "4b-灯慢慢停住了-光一圈圈传开")
	await _until(func(): return game.call("StoryCaptionForTest") == "……没有人来了。", 6.0)
	await _wait(1.0)
	await _shot(look, "5a-阳光花第一句")
	await _until(func(): return game.call("StoryCaptionForTest") == "我会把光分给大家。", 10.0)
	await _wait(1.0)
	await _shot(look, "5b-阳光花第四句")
	await _until(func(): return game.call("Day7ShowPartForTest") == "", 6.0)
	await _wait(1.2)
	await _shot(look, "6-第7天开始")


func _shot(look: String, name: String) -> void:
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path(directory) + "%s-%s.png" % [look, name]
	root.get_texture().get_image().save_png(path)
	print("saved ", path)


func _until(condition: Callable, seconds: float) -> void:
	var started := Time.get_ticks_msec()
	while not condition.call() and Time.get_ticks_msec() - started < seconds * 1000.0:
		await process_frame


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout
