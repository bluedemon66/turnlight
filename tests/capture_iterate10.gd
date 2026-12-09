extends SceneTree

## 迭代 10 的画面方案对比：第 2、6、9、12 天默认镜头，同一局面、同一时刻依次切 default / paper / dawn / feed 各拍一张。
## 带窗口跑（不要 --fixed-fps）：godot --path . -s res://tests/capture_iterate10.gd -- <输出目录> [title] [perf] [only=paper,feed] [days=6]
## title：再拍标题和设置（每个方案一张）。perf：拍完以后在第 12 天对每个方案开着跑 6 秒量帧率（关垂直同步、关自动降档），打 PERF 行。
## 文件名 dNN-<方案>.png。脚本跑的不读写 user://（迭代 9）。
var game: Node
var bot: Node
var view: Node

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var dir: String = args[0] if args.size() > 0 else "res://docs/ui-mockup/iterate/10/shots"
	var looks := ["default", "paper", "dawn", "feed"]
	var days := [2, 6, 9, 12]
	for a in args:
		if a.begins_with("only="):
			looks = Array(a.substr(5).split(","))
		if a.begins_with("days="):
			days = []
			for d in a.substr(5).split(","):
				days.append(int(d))
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(dir) if dir.begins_with("res://") else dir)
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	view = game.find_child("Chamber", true, false)
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	for day in days:
		await _open(day)
		# 同一时刻：时间放慢到 2%，四个方案的局面几乎一样。
		Engine.time_scale = 0.02
		for look in looks:
			game.call("SetLookForTest", look)
			await _wait(0.6)
			_save(dir, "d%02d-%s" % [day, look])
		Engine.time_scale = 1.0
		game.call("SetLookForTest", "default")
	if "title" in args:
		# 标题和设置（设置里多了「画面方案」一行）。
		game.call("ShowTitleForTest")
		await _wait(2.5)
		for look in looks:
			game.call("SetLookForTest", look)
			await _wait(0.5)
			_save(dir, "title-%s" % look)
		game.call("OpenSettingsForTest")
		for look in looks:
			game.call("SetLookForTest", look)
			await _wait(0.5)
			_save(dir, "settings-%s" % look)
		game.call("PressEscapeForTest")
		game.call("SetLookForTest", "default")
	if "perf" in args:
		DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
		Engine.max_fps = 0
		await _open(12)
		for look in looks:
			game.call("SetLookForTest", look)
			await _wait(1.5)
			var frames := Engine.get_frames_drawn()
			var t0 := Time.get_ticks_usec()
			await _wait(6.0)
			var secs := (Time.get_ticks_usec() - t0) / 1000000.0
			print("PERF d12 %-8s %5.1f fps" % [look, (Engine.get_frames_drawn() - frames) / secs])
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
	if day < 7:
		game.get_node("Hud/Root/Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 40.0 if day >= 9 else 20.0)
	await _wait(3.0)

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _save(dir: String, name: String) -> void:
	var path := dir.path_join(name + ".png")
	root.get_texture().get_image().save_png(path if not path.begins_with("res://") else ProjectSettings.globalize_path(path))
	print("saved ", path)
