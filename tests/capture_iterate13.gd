extends SceneTree

## 迭代 13 的前后对比图：当天的可选任务在画面上怎么显示。
## 带窗口跑（不要 --fixed-fps）：godot --path . -s res://tests/capture_iterate13.gd -- <before|after>
## 图存到 docs/ui-mockup/iterate/13/，文件名 <before|after>_dNN-<场面>-<方案>.png。
## 第 4、11 天：任务还在、任务已丢（让一株三色堇死掉）、监控记录 / 实验日志打开；结算卡：任务没达成、达成。
## 脚本跑的不读写 user://（迭代 9）。
var directory := "res://docs/ui-mockup/iterate/13/"
var prefix := "after"
var game: Node
var hud: Control
var bot: Node
var saved := 0
var failures := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	prefix = args[0] if args.size() > 0 else "after"
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	for day in [4, 11]:
		# 任务还在：机器人玩一会儿，没死人。
		await _open(day, 10.0)
		await _wait(0.8)
		await _both("d%02d-live" % day)
		# 任务已丢：一株三色堇死掉，看变化的那一下和之后。
		Engine.time_scale = 1.0
		_kill_one()
		await _wait(0.25)
		await _shot("d%02d-losing-default" % day)
		await _wait(2.0)
		await _both("d%02d-lost" % day, ["default", "paper", "dawn", "feed"])
		# 实验日志 / 监控记录里的任务行。
		hud.get_node("JournalTab").pressed.emit()
		await _wait(0.5)
		await _shot("d%02d-journal-default" % day)
		hud.get_node("JournalTab").pressed.emit()
		Engine.time_scale = 1.0

	# 结算卡：第 11 天任务没达成（死了一株）、达成（每秒把黑暗清零，没人死）。
	await _open(11, 2.0)
	_kill_one()
	await _play_out()
	await _shot("d11-result-missed")
	if game.has_method("KeepAliveForTest"):
		await _open(11, 0.5)
		await _play_out(true)
		await _shot("d11-result-met")
	# 第 4 天的结算卡（两个任务，常常一个有一个没有）。
	await _open(4, 0.5)
	await _play_out()
	await _shot("d04-result")
	game.call("SetLookForTest", "paper")
	await _wait(0.4)
	await _shot("d04-result-paper")
	game.call("SetLookForTest", "default")

	print("iterate13 capture: %d PNG, %d failures" % [saved, failures])
	quit(0 if failures == 0 else 1)

func _open(day: int, play: float) -> void:
	Engine.time_scale = 1.0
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
		hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, play)
	await _wait(0.5)

func _kill_one() -> void:
	var grid: int = game.call("GridForTest")
	for slot in grid * grid:
		if game.call("SpeciesAtForTest", slot) == "pansy":
			game.call("SetPlantForTest", slot, 3, 0.0, 5000.0, true, 0)
			game.call("SetSpeciesAtForTest", slot, "pansy")
			game.call("AdvanceForTest", 0.1)
			return
	push_error("no pansy to kill")

func _play_out(keep_alive := false) -> void:
	Engine.time_scale = 1.0
	for second in 200:
		if game.call("StatusForTest") != "Playing":
			break
		if keep_alive:
			game.call("KeepAliveForTest")
		bot.call("Play", game, 1.0)
		await process_frame
	var card := hud.get_node("Result") as Control
	for frame in 1200:
		if card.visible:
			break
		await process_frame
	await _wait(1.0)

func _both(stem: String, looks := ["default", "paper"]) -> void:
	Engine.time_scale = 0.02
	for look in looks:
		game.call("SetLookForTest", look)
		await _wait(0.5)
		await _shot("%s-%s" % [stem, look])
	game.call("SetLookForTest", "default")
	Engine.time_scale = 1.0

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path(directory.path_join(prefix + "_" + stem + ".png"))
	if root.get_texture().get_image().save_png(path) == OK:
		saved += 1
		print("saved ", stem)
	else:
		failures += 1
		push_error("Capture failed at " + stem)
