extends SceneTree

## 追加版（12-07）拟人化的截图。带窗口跑（不要 --fixed-fps）：
##   PLANT_FACES=0 godot --path . -s res://tests/capture_faces.gd -- before
##   PLANT_FACES=1 godot --path . -s res://tests/capture_faces.gd -- after
##   PLANT_FACES=1 PLANT_FACES_FORCE=happy godot --path . -s res://tests/capture_faces.gd -- happy
## 第 9 天实景：default 原尺寸、推近两档，dawn 原尺寸。环境变量 FACE_DAY 可换天（默认 9）。
## 图存到 docs/ui-mockup/iterate/final2/拟人化/<前缀>_*.png。不读写 user://。
var directory := "res://docs/ui-mockup/iterate/final2/拟人化/"
var prefix := "after"
var game: Node
var view: Node
var bot: Node

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() > 0: prefix = args[0]
	var day := int(OS.get_environment("FACE_DAY")) if OS.get_environment("FACE_DAY") != "" else 9
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	view = game.find_child("Chamber", true, false)
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	if prefix == "cold7":
		# 冷启动直接进第 7 天演出（之前没画过任何植物）：前三段不该露脸，第 4 段之后才有。
		game.call("StartDay7ShowForTest", 3, 3)
		await _wait(3.3)
		await _shot("1-看似正常-不该有脸")
		for i in 3000:
			if game.call("Day7ShowPartForTest") == "wither": break
			await process_frame
		await _wait(2.0)
		await _shot("2-枯-不该有脸")
		for i in 3000:
			if game.call("Day7ShowPartForTest") == "": break
			await process_frame
		await _wait(1.5)
		await _shot("3-演出结束-该有脸")
		print("asleep calls ", game.call("AsleepCallsForTest"), " awaken calls ", game.call("AwakenCallsForTest"))
		quit(0)
		return
	bot.call("LoadLateOpening", game, day)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	bot.call("Begin")
	bot.call("Play", game, 20.0)
	await _wait(2.5)
	if prefix == "final":
		# FACE_VINE=节数：在最靠前的竹柱上摆一株菩提藤（只为拍藤梢的脸）。
		if OS.get_environment("FACE_VINE") != "":
			var column: int = game.call("ColumnForTest")
			if column >= 0:
				game.call("SetVineForTest", column, 2, int(OS.get_environment("FACE_VINE")), 5.0)
				await _wait(2.5)
		# 铺开后的交付图：默认镜头原尺寸 default / dawn（不强制状态，实际是什么样就是什么样）。
		for look in ["default", "dawn"]:
			game.call("SetLookForTest", look)
			await _wait(1.5)
			await _shot("d%02d-%s" % [day, look])
		game.call("SetLookForTest", "default")
		# 推近：FACE_FOCUS="x,y;x,y" 每个点推近 FACE_ZOOM 档各拍一张。
		var steps := int(OS.get_environment("FACE_ZOOM")) if OS.get_environment("FACE_ZOOM") != "" else 6
		var n := 0
		for pair in OS.get_environment("FACE_FOCUS").split(";", false):
			var xy := pair.split(",")
			view.call("ResetCamera")
			for i in steps:
				view.call("ZoomCamera", 1.0, Vector2(float(xy[0]), float(xy[1])))
			await _wait(1.5)
			n += 1
			await _shot("d%02d-near%d" % [day, n])
		quit(0)
		return
	if prefix == "gesture":
		# 偏头低头 / 被照到舒展 / 说话点头：全场同时触发后连拍（要 PLANT_FACES_WATCH=1）。
		for i in 5:
			view.call("ZoomCamera", 1.0, Vector2(560, 300))
		OS.set_environment("PLANT_FACES_FORCE", "normal")
		await _wait(1.5)
		for test in [["mourn", 10, 0.22], ["unfurl", 7, 0.0], ["speak", 8, 0.0]]:
			await _shot("d%02d-%s-0" % [day, test[0]])
			OS.set_environment("PLANT_FACES_TEST", test[0])
			for i in test[1]:
				if test[2] > 0: await _wait(test[2])
				await _shot("d%02d-%s-%d" % [day, test[0], i + 1])
			await _wait(3.0)
		quit(0)
		return
	if prefix == "hop":
		# 收到花苞的那一下：强制「高兴」后连拍 8 帧（要 PLANT_FACES_WATCH=1）。
		for i in 5:
			view.call("ZoomCamera", 1.0, Vector2(560, 300))
		OS.set_environment("PLANT_FACES_FORCE", "normal")
		await _wait(1.5)
		OS.set_environment("PLANT_FACES_FORCE", "happy")
		for i in 8:
			await _shot("d%02d-%d" % [day, i])
		quit(0)
		return
	if prefix == "states":
		# 同一局面、同一时刻依次强制三个状态（要 PLANT_FACES_WATCH=1）。
		for i in 6:
			view.call("ZoomCamera", 1.0, Vector2(560, 300))
		for state in ["normal", "dark", "happy", "shut"]:
			OS.set_environment("PLANT_FACES_FORCE", state)
			await _wait(1.6)
			await _shot("d%02d-%s-nearer" % [day, state])
		view.call("ResetCamera")
		for state in ["normal", "dark", "happy", "shut"]:
			OS.set_environment("PLANT_FACES_FORCE", state)
			await _wait(1.6)
			await _shot("d%02d-%s" % [day, state])
		quit(0)
		return
	await _shot("d%02d-default" % day)
	for i in 3:
		view.call("ZoomCamera", 1.0, Vector2(560, 300))
	await _wait(1.2)
	await _shot("d%02d-default-near" % day)
	for i in 3:
		view.call("ZoomCamera", 1.0, Vector2(560, 300))
	await _wait(1.2)
	await _shot("d%02d-default-nearer" % day)
	view.call("ResetCamera")
	game.call("SetLookForTest", "dawn")
	await _wait(1.0)
	await _shot("d%02d-dawn" % day)
	game.call("SetLookForTest", "default")
	quit(0)

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path(directory.path_join(prefix + "_" + stem + ".png")))
