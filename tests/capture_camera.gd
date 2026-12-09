extends SceneTree

## 镜头可控（12-07）的截图。带窗口、--fixed-fps 60 运行：
##   godot --path . --fixed-fps 60 -s res://tests/capture_camera.gd
## 输出到 res://docs/ui-mockup/camera-1207/：第 5、9、11 天各拍默认、推近、左转、右转加俯仰；
## 第 5 天另拍推近后迷雾在画面外时的边缘提示，和换天后镜头回到看全场。
const DIRECTORY := "res://docs/ui-mockup/camera-1207"
var game: Node
var hud: Control
var bot: Node
var view: Node
var saved := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	view = game.find_child("Chamber", true, false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	var mid := Vector2(640, 380)

	game.call("JumpToDayForTest", 5)
	await _frames(4)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 14.0)
	await _poses("d05", mid)
	# 推近到右下角，等迷雾预告（第 5 天 5 点，左边通风口）出现在画面外。
	for i in 8:
		view.call("ZoomCamera", 1.0, Vector2(1000, 560))
	bot.call("Play", game, 6.0)
	await _frames(40)
	await _shot("d05-fog-offscreen")
	view.call("ResetCamera")

	for day in [9, 11]:
		bot.call("LoadLateOpening", game, day)
		await _frames(4)
		for frame in 600:
			if not game.call("StoryRunningForTest"):
				break
			game.call("SkipStoryForTest")
			await process_frame
		hud.get_node("Pause").pressed.emit()
		bot.call("Begin")
		bot.call("Play", game, 14.0)
		await _poses("d%02d" % day, mid)
	print("camera capture: %d PNG" % saved)
	quit(0)

func _poses(stem: String, mid: Vector2) -> void:
	view.call("ResetCamera")
	await _frames(30)
	await _shot(stem + "-0-default")
	for i in 5:
		view.call("ZoomCamera", 1.0, mid)
	await _frames(50)
	await _shot(stem + "-1-near")
	for i in 8:
		view.call("ZoomCamera", 1.0, mid)
	await _frames(50)
	await _shot(stem + "-2-nearest")
	# 已经最近时再滚：画面朝指针走，后排从顶栏下面出来。
	for i in 5:
		view.call("ZoomCamera", 1.0, Vector2(640, 110))
	await _frames(50)
	await _shot(stem + "-2b-nearest-back")
	view.call("TurnCamera", Vector2(400, 0))
	await _frames(50)
	await _shot(stem + "-3-nearest-left")
	view.call("ResetCamera")
	view.call("TurnCamera", Vector2(400, 0))
	await _frames(50)
	await _shot(stem + "-4-far-left")
	view.call("TurnCamera", Vector2(-800, 80))
	await _frames(50)
	await _shot(stem + "-5-far-right-up")
	view.call("TurnCamera", Vector2(0, -200))
	for i in 4:
		view.call("ZoomCamera", 1.0, mid)
	await _frames(50)
	await _shot(stem + "-6-right-low")
	view.call("ResetCamera")
	await _frames(10)

func _frames(count: int) -> void:
	for frame in count:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	if root.get_texture().get_image().save_png(DIRECTORY.path_join(stem + ".png")) == OK:
		saved += 1
