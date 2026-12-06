extends SceneTree

## 迭代 2 的前后对比图。带窗口跑，加 --fixed-fps 60，最后跟 `-- before` 或 `-- after`。
## 图存到 docs/ui-mockup/iterate/02/<before|after>/。
var directory := "res://docs/ui-mockup/iterate/02/"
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

	# 迷雾预告：第 4 天 06:00 左边出雾，提前 5 秒倒数（一小时 5 秒）。
	await _jump(4)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 27.0)
	await _frames(8)
	await _shot("d04-fog")

	# 操作的回应：同一处场面，回应播到一半时拍。
	if game.has_method("FeedbackShowcaseForTest"):
		game.call("FeedbackShowcaseForTest")
		await _frames(7)
		await _shot("d04-feedback-a")
		await _frames(14)
		await _shot("d04-feedback-b")
	else:
		await _shot("d04-feedback-a")

	# 输的结算：第 4 天什么都不做。
	await _jump(4)
	hud.get_node("Pause").pressed.emit()
	await _to_result()
	await _shot("d04-fail")

	# 赢的结算：第 3 天、第 8 天让机器人打。
	for day in [3, 8]:
		await _jump(day)
		hud.get_node("Pause").pressed.emit()
		bot.call("Begin")
		for second in 140:
			if game.call("StatusForTest") != "Playing":
				break
			bot.call("Play", game, 1.0)
			await process_frame
		var card := hud.get_node("Result") as Control
		for frame in 900:
			if card.visible:
				break
			await process_frame
		await _frames(10)
		await _shot("d%02d-result" % day)

	print("iterate02 capture: %d PNG, %d failures" % [saved, failures])
	quit(0 if failures == 0 else 1)

func _to_result() -> void:
	for second in 150:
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
