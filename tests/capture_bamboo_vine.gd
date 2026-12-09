extends SceneTree

## 窜天竹 / 菩提藤重做（12-07）的截图。带窗口运行（不要 --fixed-fps，动效按真实时间走）：
##   godot --path . -s res://tests/capture_bamboo_vine.gd
## 输出到 res://docs/ui-mockup/bamboo-vine-1207/：第 5 天 4 节；第 8 天拔节、玻璃吃力、顶破；
## 第 9 天竹柱；第 12 天藤从种下到缠住灯，和结尾的两个镜头。
## 环境变量 BV_DIR 可改输出目录（迭代对比图用），例如 res://docs/ui-mockup/iterate/03/after 。
var DIRECTORY := "res://docs/ui-mockup/bamboo-vine-1207"
var game: Node
var hud: Control
var bot: Node
var view: Node
var saved := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	if OS.get_environment("BV_DIR") != "":
		DIRECTORY = OS.get_environment("BV_DIR")
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	view = game.find_child("Chamber", true, false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	var column := -1
	if OS.get_environment("BV_ONLY") != "d12":
		# 第 5 天：实验期 4 节。
		game.call("JumpToDayForTest", 5)
		await _wait(.3)
		_skip_story()
		hud.get_node("Pause").pressed.emit()
		var n: int = game.call("GridForTest")
		var slot := 1 * n + 3
		game.call("SetBambooForTest", slot, 0, 4.0)
		await _wait(.8)
		await _shot("d05-0-shoot")
		game.call("SetBambooForTest", slot, 3, 12.0)
		await _wait(.4)
		game.call("SetBambooForTest", slot, 4, 6.0)
		await _wait(.16)
		await _shot("d05-1-jointing")
		await _wait(1.6)
		await _shot("d05-2-four-nodes")
		view.call("ZoomCamera", 6.0, Vector2(760, 260))
		await _wait(.8)
		await _shot("d05-3-four-nodes-near")
		view.call("ResetCamera")

		# 第 8 天：拔节、玻璃吃力、顶破。
		bot.call("LoadLateOpening", game, 8)
		await _wait(.3)
		_skip_story()
		hud.get_node("Pause").pressed.emit()
		var marker: int = game.call("MarkerCellForTest")
		game.call("SetBambooForTest", marker, 3, 6.0)
		await _wait(.8)
		await _shot("d08-0-three-nodes")
		game.call("SetBambooForTest", marker, 4, 1.0)
		await _wait(.12)
		await _shot("d08-1-jointing-a")
		await _wait(.22)
		await _shot("d08-2-jointing-b")
		await _wait(1.2)
		await _shot("d08-3-four-nodes")
		game.call("SetBambooForTest", marker, 5, 18.0)
		await _wait(1.0)
		await _shot("d08-4-glass-strain")
		game.call("GazeAtGlassForTest", marker, 0.9, -1.0)
		await _wait(.3)
		await _shot("d08-4b-glass-strain-up")
		game.call("RestoreCameraForTest")
		await _wait(.2)
		game.call("SetBambooForTest", marker, 6, 0.0)
		game.call("AdvanceForTest", 0.02)
		await _wait(.25)
		await _shot("d08-5-break-a")
		await _wait(.6)
		await _shot("d08-6-break-b")
		await _wait(1.0)
		await _shot("d08-7-break-c")
		await _wait(2.4)
		await _shot("d08-8-after")

		# 第 9 天：竹柱。
		bot.call("LoadLateOpening", game, 9)
		await _wait(.3)
		_skip_story()
		hud.get_node("Pause").pressed.emit()
		await _wait(.8)
		await _shot("d09-0-column")
		column = game.call("ColumnForTest")
		view.call("TurnCamera", Vector2(-260, 0))
		for i in 7:
			view.call("ZoomCamera", 1.0, Vector2(800, 300))
		await _wait(1.0)
		await _shot("d09-1-column-near")
		view.call("ResetCamera")
		await _wait(.4)

	# 第 12 天：藤从 0 爬到灯。
	bot.call("LoadLateOpening", game, 12)
	await _wait(.3)
	_skip_story()
	hud.get_node("Pause").pressed.emit()
	column = game.call("ColumnForTest")
	var nodes: int = game.call("NodesAtForTest", column)
	game.call("SetVineForTest", column, 1, 0, 0.0)
	await _wait(.8)
	await _shot("d12-0-seedling")
	game.call("SetVineForTest", column, 2, 0, 8.0)
	await _wait(1.2)
	await _shot("d12-1-start")
	game.call("SetVineForTest", column, 2, 2, 6.0)
	await _wait(1.5)
	await _shot("d12-2-two-nodes")
	game.call("SetVineForTest", column, 2, nodes / 2 + 1, 12.0)
	await _wait(1.5)
	await _shot("d12-3-half")

	game.call("SetVineForTest", column, 2, nodes, 0.0)
	await _wait(1.5)
	await _shot("d12-4-column-top")
	var cap: int = game.call("VineCapForTest", column)
	game.call("SetVineForTest", column, 2, cap - 1, 10.0)
	await _wait(1.5)
	await _shot("d12-5-near-lamp")
	game.call("GazeAtGlassForTest", column, 1.0, 1.5)
	await _wait(.4)
	await _shot("d12-5b-near-lamp-up")
	game.call("RestoreCameraForTest")
	game.call("SetVineForTest", column, 2, cap, 0.0)
	game.call("AdvanceForTest", 0.02)
	# The ending story: 藤缠住了灯 (5 s), 灯被拉了下来 (3.5 s).
	# 迭代 3：竹和藤合批后帧率正常了，原来按 0.5 帧/秒调的长等待会错过这两句；改成按台词的真实时长。
	await _until_caption("藤缠住了灯。")
	await _wait(1.6)
	await _shot("d12-6-ending-gaze-a")
	await _wait(2.2)
	await _shot("d12-7-ending-gaze-b")
	print("ending: ", game.call("EndingDebugForTest"))
	await _until_caption("灯被拉了下来。")
	await _wait(1.0)
	await _shot("d12-8-ending-pull")
	await _wait(1.6)
	await _shot("d12-9-ending-pull-late")
	print("bamboo/vine capture: %d PNG" % saved)
	quit(0)

func _until_caption(text: String) -> void:
	var until := Time.get_ticks_msec() + 90000
	while Time.get_ticks_msec() < until and game.call("StoryCaptionForTest") != text:
		await process_frame

func _skip_story() -> void:
	for i in 50:
		if not game.call("StoryRunningForTest"):
			return
		game.call("SkipStoryForTest")

## Real time, so the rig's motions (which run on the wall clock) are where they should be.
func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	await process_frame
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	if root.get_texture().get_image().save_png(DIRECTORY.path_join(stem + ".png")) == OK:
		saved += 1
	print("shot ", stem)
