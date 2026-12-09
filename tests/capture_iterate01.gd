extends SceneTree

## 迭代 1 的前后对比图。带窗口跑，加 --fixed-fps 60，最后跟 `-- before` 或 `-- after`。
## 图存到 docs/ui-mockup/iterate/01/<before|after>/。
var directory := "res://docs/ui-mockup/iterate/01/"
var game: Node
var hud: Control
var bot: Node
var saved := 0
var failures := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	directory += args[0] if args.size() > 0 else "after"
	if DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory)) != OK:
		push_error("Cannot create " + directory)
		quit(1)
		return
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	# 场上植株多的时候：头顶状态条、行号。
	for day in [4, 9, 11]:
		await _jump(day)
		hud.get_node("Pause").pressed.emit()
		bot.call("Begin")
		bot.call("Play", game, 14.0)
		await _frames(8)
		await _shot("d%02d-play" % day)

	# 失败结算：第 4 天什么都不做；第 8 天不种竹子。
	for day in [4, 8]:
		await _jump(day)
		hud.get_node("Pause").pressed.emit()
		for second in 130:
			if game.call("StatusForTest") != "Playing":
				break
			game.call("AdvanceForTest", 1.0)
			await process_frame
		var card := hud.get_node("Result") as Control
		for frame in 600:
			if card.visible:
				break
			await process_frame
		await _frames(10)
		await _shot("d%02d-fail" % day)

	print("iterate01 capture: %d PNG, %d failures" % [saved, failures])
	quit(0 if failures == 0 else 1)

func _jump(day: int) -> void:
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	await _frames(4)

func _frames(count: int) -> void:
	for frame in count:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	if root.get_texture().get_image().save_png(directory.path_join(stem + ".png")) == OK:
		saved += 1
	else:
		failures += 1
		push_error("Capture failed at " + stem)
