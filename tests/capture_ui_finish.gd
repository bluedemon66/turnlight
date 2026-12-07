extends SceneTree

## UI 质感（12-07）的前后对比图。带窗口跑（不要 --fixed-fps）：
##   UI_FINISH=0 godot --path . -s res://tests/capture_ui_finish.gd -- before
##   UI_FINISH=1 godot --path . -s res://tests/capture_ui_finish.gd -- after
## 图存到 docs/ui-mockup/iterate/ui-质感/，文件名 <before|after>_<场面>-<方案>.png。
## 第 4 天游玩中：底栏、右上角、展开的日志、悬停一个按钮、打开一张信息卡；结算卡；default 和 dawn 两套。
## 不读写 user://。
var directory := "res://docs/ui-mockup/iterate/ui-质感/"
var prefix := "after"
var game: Node
var hud: Control
var bot: Node
var saved := 0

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

	game.call("JumpToDayForTest", 4)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 30.0)
	await _wait(0.8)
	await _looks("d04-play")
	# 展开日志，鼠标停在「商店」上，再开一张信息卡。
	hud.get_node("JournalTab").pressed.emit()
	var shop := hud.get_node_or_null("Shop") as Control
	if shop != null:
		var at := shop.global_position + shop.size * 0.5
		var move := InputEventMouseMotion.new()
		move.position = at
		move.global_position = at
		Input.parse_input_event(move)
		root.warp_mouse(at)
		shop.emit_signal("mouse_entered")
	var grid: int = game.call("GridForTest")
	for slot in grid * grid:
		if game.call("StageAtForTest", slot) >= 2:
			game.call("SelectForTest", slot)
			break
	await _wait(0.6)
	await _looks("d04-journal-hover-card")
	# 按下的样子：给「1×」发按下信号（只触发质感层，不触发按钮本身）。
	var speed := hud.get_node_or_null("Speed") as Control
	if speed != null:
		speed.emit_signal("button_down")
		await _wait(0.3)
		await _shot("d04-pressed-default")
		speed.emit_signal("button_up")
	hud.get_node("JournalTab").pressed.emit()
	game.call("SelectForTest", -1)
	# 结算卡。
	for second in 200:
		if game.call("StatusForTest") != "Playing":
			break
		bot.call("Play", game, 1.0)
		await process_frame
	var card := hud.get_node("Result") as Control
	for frame in 1200:
		if card.visible:
			break
		await process_frame
	await _wait(1.0)
	await _looks("d04-result")
	print("ui finish capture: %d PNG" % saved)
	quit(0)

func _looks(stem: String) -> void:
	Engine.time_scale = 0.02
	for look in ["default", "dawn"]:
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
