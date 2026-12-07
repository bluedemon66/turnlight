extends SceneTree

## 最终版（12-07）温室清晨补的三样：水珠、反光、落叶。带窗口跑（不要 --fixed-fps）：
##   godot --path . -s res://tests/capture_dawn_fx.gd -- <前缀>
## 图存到 docs/ui-mockup/iterate/final/dawn-fx/<前缀>_*.png。环境变量 DAWN_FX=none / all / drops,glint 用来对比。
## 第 4 天 dawn 等 11 秒（等到一片落叶）拍两张、抬头看玻璃一张、default 一张；第 12 天 dawn 一张。不读写 user://。
var directory := "res://docs/ui-mockup/iterate/final/dawn-fx/"
var prefix := "fx"
var game: Node
var bot: Node

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() > 0: prefix = args[0]
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	await _open(4)
	game.get_node("Hud/Root/Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 30.0)
	game.call("SetLookForTest", "dawn")
	await _wait(11.0)
	await _shot("d04-dawn-a")
	await _wait(4.0)
	await _shot("d04-dawn-b")
	game.call("GazeAtGlassForTest", 5, 0.9, -1.0)
	await _wait(1.0)
	await _shot("d04-dawn-glass")
	game.call("RestoreCameraForTest")
	game.call("SetLookForTest", "default")
	await _wait(0.8)
	await _shot("d04-default")
	await _open(12)
	bot.call("Begin")
	bot.call("Play", game, 40.0)
	game.call("SetLookForTest", "dawn")
	await _wait(3.0)
	await _shot("d12-dawn")
	game.call("SetLookForTest", "default")
	quit(0)

func _open(day: int) -> void:
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path(directory.path_join(prefix + "_" + stem + ".png")))
