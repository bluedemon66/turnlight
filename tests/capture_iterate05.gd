extends SceneTree

## 迭代 5 的对比图：第 2、6、12 天默认镜头（和 perf_iterate05.gd 同样的局面），外加第 12 天推近一张。
## 带窗口跑：godot --path . -s res://tests/capture_iterate05.gd -- <输出目录> [high|medium|low] [ab]
## ab：每张再拍一张地面不用烘焙贴图的（文件名加 -live），比较烘焙前后。
## vs-high：每张再换高档拍一张（-high），同一局面比较默认档和原画面。
## hint：最后模拟一次自动降档，打出提示行并拍 d12-lowered。
var game: Node
var bot: Node
var view: Node

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var dir: String = args[0] if args.size() > 0 else "res://docs/ui-mockup/iterate/04/after"
	var quality: String = args[1] if args.size() > 1 else ""
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(dir) if dir.begins_with("res://") else dir)
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	view = game.find_child("Chamber", true, false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	if quality != "" and game.has_method("SetQualityForTest"):
		game.call("SetQualityForTest", quality)
	for day in [2, 6, 12]:
		if day >= 7:
			bot.call("LoadLateOpening", game, day)
		else:
			game.call("JumpToDayForTest", day)
		for i in 600:
			if not game.call("StoryRunningForTest"):
				break
			game.call("SkipStoryForTest")
			await process_frame
		if day < 7:
			game.get_node("Hud/Root/Pause").pressed.emit()
		bot.call("Begin")
		bot.call("Play", game, 40.0 if day == 12 else 20.0)
		await _wait(3.0)
		await _shot(dir, "d%02d" % day, "ab" in args)
		if day == 12:
			view.call("ZoomCamera", 5.0, Vector2(640, 380))
			await _wait(2.0)
			await _shot(dir, "d12-near", "ab" in args)
			if "hint" in args:
				view.call("RecenterCamera", false)
				game.get_node("Hud/Root/Pause").pressed.emit()   # 开始：时间走起来才会降档
				await _wait(1.5)
				game.call("ForceAutoLowerForTest")
				await _wait(0.5)
				print("HINT ", game.call("HintForTest"))
				_save(dir, "d12-lowered")
	quit(0)

func _shot(dir: String, name: String, ab: bool) -> void:
	_save(dir, name)
	if "vs-high" in OS.get_cmdline_user_args():
		# 同一时刻换成高档（原画面）再拍一张，文件名加 -high。
		var keep: String = OS.get_cmdline_user_args()[1] if OS.get_cmdline_user_args().size() > 1 else "medium"
		game.call("SetQualityForTest", "high")
		await _wait(0.4)
		_save(dir, name + "-high")
		game.call("SetQualityForTest", keep)
		await _wait(0.4)
	if not ab:
		return
	var mesh: Mesh = view.get_node("Floor").mesh
	for i in mesh.get_surface_count():
		mesh.surface_get_material(i).set_shader_parameter("use_baked", false)
	await process_frame
	await process_frame
	_save(dir, name + "-live")
	for i in mesh.get_surface_count():
		mesh.surface_get_material(i).set_shader_parameter("use_baked", true)

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _save(dir: String, name: String) -> void:
	var path := dir.path_join(name + ".png")
	root.get_texture().get_image().save_png(path if not path.begins_with("res://") else ProjectSettings.globalize_path(path))
	print("saved ", path)
