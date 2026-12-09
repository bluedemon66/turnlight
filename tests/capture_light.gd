extends SceneTree

## 光的改前改后对比（12-06 画面提升）。带窗口、--fixed-fps 60 运行：
##   godot --path . --fixed-fps 60 -s res://tests/capture_light.gd -- --out=before
## 输出到 res://docs/ui-mockup/light-1206/<out>/：
##   d05-play、d05-move-0..5（主光右移一格的连续帧）、d05-aux（选中副光 1）、
##   d09-play、d09-fern（折光蕨朝东传光）。
var DIRECTORY := "res://docs/ui-mockup/light-1206/before"
var game: Node
var hud: Control
var bot: Node
var saved := 0

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--out="):
			DIRECTORY = "res://docs/ui-mockup/light-1206/" + arg.substr(6)
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	# 第 5 天：主光 + 两束副光。
	game.call("JumpToDayForTest", 5)
	await _frames(4)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 14.0)
	await _frames(30)
	await _shot("d05-play")
	# 主光往右一格：0.4 秒滑过去，每 0.08 秒一帧。
	_key(KEY_D)
	for i in 6:
		await _shot("d05-move-%d" % i)
		await _frames(5)
	await _frames(30)
	var lamp := hud.get_node_or_null("LampControls/Lamp1") as Button
	if lamp:
		lamp.pressed.emit()
	await _frames(10)
	await _shot("d05-aux")
	# 迷雾：先预告，再罩住（第 5 天 5 点左边通风口）。
	bot.call("Play", game, 6.0)
	await _frames(20)
	await _shot("d05-fog-warn")
	bot.call("Play", game, 6.0)
	await _frames(40)
	await _shot("d05-fog")
	# 12-06 三色堇（规则还没做，这里直接指定）：A3 是黄形挡雾，C3 是青形从 C2 借光。
	var overlay := game.get_node("Field/Overlay")
	overlay.call("PreviewPansyEffects", PackedInt32Array([10]), PackedInt32Array([7, 12]))
	await _frames(40)
	await _shot("d05-pansy-effects")
	overlay.call("PreviewPansyEffects", PackedInt32Array(), PackedInt32Array())

	# 第 9 天：固定光、破口直射光、折光蕨。
	bot.call("LoadLateOpening", game, 9)
	await _frames(4)
	for frame in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 14.0)
	await _frames(30)
	await _shot("d09-play")
	game.call("PickSeedsForTest", "fern")
	game.call("PressPitForTest", 8)
	for second in 60:
		if game.call("StageAtForTest", 8) >= 2:
			break
		game.call("AdvanceForTest", 1.0)
	game.call("SelectForTest", 8)
	await _frames(4)
	var card := hud.get_node_or_null("Cards/Card8")
	var east := card.find_child("East", true, false) as Button if card else null
	if east:
		east.pressed.emit()
	game.call("SelectForTest", -1)
	await _frames(30)
	await _shot("d09-fern")
	# 第 11 天：7×7。
	bot.call("LoadLateOpening", game, 11)
	await _frames(4)
	for frame in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 14.0)
	await _frames(30)
	await _shot("d11-play")
	print("light capture: %d PNG" % saved)
	quit(0)

func _key(code: Key) -> void:
	for down in [true, false]:
		var e := InputEventKey.new()
		e.keycode = code
		e.physical_keycode = code
		e.pressed = down
		root.push_input(e, true)

func _frames(count: int) -> void:
	for frame in count:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	if root.get_texture().get_image().save_png(DIRECTORY.path_join(stem + ".png")) == OK:
		saved += 1
