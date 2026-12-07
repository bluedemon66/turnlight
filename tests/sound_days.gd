extends SceneTree

## 【过时，不用跑】迭代 14 注：这是 11-29 按 10 天版写的（第 9 天最后一块玻璃、第 10 天爬藤，第 7 天一开局就有 K1）。
## 现在是 12 天版：第 7 天开局先演「灯慢慢停住了」，破顶是第 8、10、11 天，藤在第 12 天；飞书《音效》1.4 里的天数也还是
## 10 天版。要用得先定 12 天版每天该出哪些音，再重写；不是改几行等待能修好的。
## Sounds of days 6-10 (代码会话指令_音效修改, 第二部分): K1 and the A3 room from day 7, A2 only in
## the experiment, K3 before K4, the silent black screen of the turning point, one K4 on day 9,
## one L3 on day 10, and the wind (E7b) when restarting from day 7.

var game: Node
var hud: Control
var bot: Node


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	# Day 7 opens: K1 with the target pane, the A3 room loop, no experiment-only A2.
	game.call("ClearSoundLogForTest")
	game.call("JumpToDayForTest", 7)
	await _frames(2)
	var log: Array = game.call("SoundLog")
	if not _check(log.has("K1") and log.has("loop+A3") and not game.call("SoundExperimentForTest"), "day 7: K1, the A3 loop, and A2 is off"):
		return
	# The fixed lamp: WASD and Q/E give the heavier stuck sound.
	game.call("ClearSoundLogForTest")
	_click_control(hud.get_node("Pause"))
	_key(KEY_E)
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.has("B3h") and not log.has("B3"), "day 7: a stuck lamp plays B3h"):
		return
	# Restart from day 7 blows the field back: E7b, not E7.
	game.call("ClearSoundLogForTest")
	_click_control(hud.get_node("Restart"))
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.has("E7b") and not log.has("E7"), "restart on day 7 plays E7b"):
		return
	# The pane breaks: K3 first, K4 0.6 s later.
	game.call("ClearSoundLogForTest")
	bot.call("Begin")
	bot.call("Play", game, 200.0)
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.has("K3") and not log.has("K4"), "the glass (K3) comes first"):
		return
	await _wait(0.8)
	log = game.call("SoundLog")
	if not _check(log.find("K3") < log.find("K4") and log.count("K4") == 1, "then the sunlight (K4)"):
		return

	# Day 6's turning point: silence on the black screen; stage two's music only on day 7.
	game.call("JumpToDayForTest", 6)
	await _frames(2)
	bot.call("Begin")
	bot.call("Play", game, 200.0)
	await _frames(2)
	for i in 3:
		game.call("SkipStoryForTest")
		await _frames(2)
	log = game.call("SoundLog")
	if not _check(game.call("StoryCaptionForTest") == "现在，轮到你了" and log.has("music off") and log.rfind("music off") > log.rfind("music 1"), "the black screen silences the music"):
		return
	game.call("ClearSoundLogForTest")
	game.call("SkipStoryForTest")
	await _frames(3)
	log = game.call("SoundLog")
	if not _check(game.call("DayForTest") == 7 and log.has("music 2"), "stage two's music comes in with day 7"):
		return

	# Day 9's last pane: K4 once (not again in the scene).
	game.call("JumpToDayForTest", 9)
	await _frames(2)
	game.call("ClearSoundLogForTest")
	bot.call("Begin")
	bot.call("Play", game, 200.0)
	await _wait(0.8)
	game.call("SkipStoryForTest")
	await _frames(2)
	game.call("SkipStoryForTest")
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.count("K4") == 1, "day 9: K4 once (got %d)" % log.count("K4")):
		return

	# Day 10: L2 once the vine grows past its column, L3 once, A3 stops for L5.
	game.call("JumpToDayForTest", 10)
	await _frames(2)
	game.call("ClearSoundLogForTest")
	bot.call("Begin")
	bot.call("Play", game, 200.0)
	await _frames(2)
	for i in 4:
		game.call("SkipStoryForTest")
		await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.count("L3") == 1 and log.has("L2") and log.has("L1"), "day 10: L1 then L2 while climbing, L3 once"):
		return
	if not _check(log.find("loop-A3") >= 0 and log.find("loop-A3") < log.find("loop+L5"), "A3 stops when L5 begins"):
		return
	print("PASS sound days")
	quit(0)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout


func _key(code: Key) -> void:
	var press := InputEventKey.new()
	press.physical_keycode = code
	press.pressed = true
	root.push_input(press, true)
	var release := InputEventKey.new()
	release.physical_keycode = code
	root.push_input(release, true)


func _click_control(control: Control) -> void:
	var point := control.get_global_rect().get_center()
	for down in [true, false]:
		var e := InputEventMouseButton.new()
		e.position = point
		e.global_position = point
		e.button_index = MOUSE_BUTTON_LEFT
		e.pressed = down
		root.push_input(e, true)


func _check(ok: bool, what: String) -> bool:
	if not ok:
		push_error("FAIL: " + what)
		quit(1)
	return ok
