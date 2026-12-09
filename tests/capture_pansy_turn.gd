extends SceneTree

## 三色堇轮换在游戏里的截图（12-07）。带窗口、--fixed-fps 60 运行：
##   godot --path . --fixed-fps 60 -s res://tests/capture_pansy_turn.gd
## 第 2 天在光里摆几株三色堇母体，推近镜头，每 1.5 秒拍一张，换型前后每 0.1 秒拍一张。
## 输出到 res://docs/ui-mockup/pansy-turn-1207/。
const DIRECTORY := "res://docs/ui-mockup/pansy-turn-1207"
var game: Node
var saved := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	var view: Node = game.find_child("Chamber", true, false)
	game.call("JumpToDayForTest", 2)
	await _frames(4)
	for frame in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	await _frames(10)
	var mid := Vector2(640, 380)
	var slots := range(int(game.call("GridSizeForTest")) ** 2) if game.has_method("GridSizeForTest") else range(9)
	for slot in slots:
		game.call("SetPlantForTest", slot, 3, 0.0, 0.0, false, 0)
		game.call("SetSpeciesAtForTest", slot, "pansy")
	game.get_node("Hud/Root/Pause").pressed.emit()
	for i in 3:
		view.call("ZoomCamera", 1.0, Vector2(540, 200))
	await _frames(60)
	print("light %s" % [Array(slots).map(func(s): return game.call("LightAtForTest", s))])
	# 一圈 青→黄→绿→青：平时每 1.5 秒一张，到换型前后连拍。
	for step in 36:
		await _frames(90)
		await _shot("t%02d" % step)
		if step in [8, 9, 10, 19, 29]:
			for k in 9:
				await _frames(6)
				await _shot("t%02d-%d" % [step, k])
	print("pansy turn capture: %d PNG" % saved)
	quit(0)

func _frames(count: int) -> void:
	for i in count:
		await process_frame

func _shot(name: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path("%s/%s.png" % [DIRECTORY, name]))
	saved += 1
