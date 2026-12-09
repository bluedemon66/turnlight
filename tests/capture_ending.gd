extends SceneTree

## 追加版（12-07）结尾拉灯与环视的截图：整段按时间顺序拍 18 张，default 和 dawn 各一遍。
## 带窗口跑（不要 --headless、不要 --fixed-fps）：
##   godot --path . -s res://tests/capture_ending.gd              # default 和 dawn
##   godot --path . -s res://tests/capture_ending.gd -- default   # 只拍一套
## 图存到 docs/ui-mockup/iterate/final2/结尾/<方案>-<序号>-<秒>.png。不读写 user://。
var directory := "res://docs/ui-mockup/iterate/final2/结尾/"
var game: Node
var hud: Control
var bot: Node
const TIMES := [0.9, 2.8, 4.6, 6.1, 7.7, 9.3, 11.4, 12.5, 13.3, 14.6, 16.4, 18.5, 21.5, 24.5, 27.5, 30.5, 33.0]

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
	var looks := OS.get_cmdline_user_args()
	if looks.is_empty(): looks = ["default", "dawn"]
	for look in looks:
		await _ending(look)
	game.call("SetLookForTest", "default")
	quit(0)

func _ending(look: String) -> void:
	bot.call("LoadLateOpening", game, 12)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	await _wait(0.4)
	hud.get_node("Pause").pressed.emit()
	game.call("SetLookForTest", look)
	var column: int = game.call("ColumnForTest")
	var cap: int = game.call("VineCapForTest", column)
	game.call("SetVineForTest", column, 2, cap - 1, 10.0)
	await _wait(1.5)
	game.call("SetVineForTest", column, 2, cap, 0.0)
	game.call("AdvanceForTest", 0.02)
	var until := Time.get_ticks_msec() + 60000
	while Time.get_ticks_msec() < until and game.call("StoryCaptionForTest") != "藤蔓缠住了灯。":
		await process_frame
	var n := 0
	for t in TIMES:
		while game.call("EndingTimeForTest") < t and game.call("EndingTimeForTest") >= 0 and game.call("StoryStepForTest") <= 7:
			await process_frame
		n += 1
		await _shot("%s-%02d-%04.1f秒" % [look, n, game.call("EndingTimeForTest")])
	until = Time.get_ticks_msec() + 20000
	while Time.get_ticks_msec() < until and game.call("StoryStepForTest") < 8:   # 12-09: leaving the dome has no words now
		await process_frame
	await _wait(2.2)
	await _shot("%s-18-实验室" % look)
	print("ending captured ", look, " column ", column)

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	await process_frame
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path(directory.path_join(stem + ".png")))
