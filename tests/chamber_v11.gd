extends SceneTree

## Subsystem documents V1.1 in the camera-feed scene: day labels and the 24-hour clock,
## the stuck message, diagonal keys, the active info card and its rules, remains, the shovel,
## harvesting, the failed-day result and the sound events.
## Set ONE_BEAM_V11_CAPTURE to a folder to save PNGs (needs a window, not --headless).

var game: Node
var hud: Control
var capture_dir: String


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	capture_dir = OS.get_environment("ONE_BEAM_V11_CAPTURE")
	var scene: String = ProjectSettings.get_setting("application/run/main_scene")
	if not _check(change_scene_to_file(scene) == OK, "open main scene"):
		return
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	var clock := hud.get_node("Clock")
	var hint := hud.get_node("Hint") as Label
	if not _check((hud.get_node("Level") as Label).text == "第 1 天" and game.call("ClockTextForTest") == "00:00" and not hud.has_node("TimeBar") and not hud.has_node("Timer"), "day label, the clock at 00:00, no countdown or time bar"):
		return
	if not _check((hud.get_node("Journal").find_child("JournalText", true, false) as Label).text.contains("时限　12 小时"), "the journal gives the limit as 12 hours"):
		return

	# Move from A1 to the outside strip, then try to cross the scene boundary.
	_key(KEY_A)
	_key(KEY_A)
	await _frames(2)
	if not _check(hint.text == "到头啦，灯过不去了", "a refused move says 到头啦，灯过不去了 (迭代 7; 卡住了 is day 7's word)"):
		return
	await _wait(1.0)
	if not _check(hint.text == "到头啦，灯过不去了", "still shown after 1 s"):
		return
	await _wait(0.7)
	if not _check(hint.text != "到头啦，灯过不去了", "gone after 1.5 s"):
		return

	# WASD into the edge gets the same answer (音效修改 1.3): A from A1 goes nowhere.
	var b3_before: int = (game.call("SoundLog") as Array).count("B3")
	_key(KEY_A)
	await _frames(2)
	if not _check(hint.text == "到头啦，灯过不去了" and (game.call("SoundLog") as Array).count("B3") == b3_before + 1 and game.call("LampTargetSlot") == -1, "WASD into the edge says 到头啦，灯过不去了 and plays B3"):
		return
	await _wait(1.6)
	_key(KEY_D) # return to A1
	var mark: int = (game.call("SoundLog") as Array).size()

	# Hold S, then press D: one diagonal step on top of the S step.
	_hold(KEY_S, true)
	await _frames(2)
	if not _check(game.call("LampTargetSlot") == 3, "S alone moves the target down to A2"):
		return
	_key(KEY_D)
	await _frames(2)
	_hold(KEY_S, false)
	await _frames(1)
	if not _check(game.call("LampTargetSlot") == 7, "D with S held moves diagonally to B3"):
		return
	game.call("AdvanceForTest", 1.0)   # the light only travels while time runs
	await _frames(3)
	var moves: Array = (game.call("SoundLog") as Array).slice(mark)
	if not _check(moves.has("B1") and not moves.has("B3"), "moving normally plays only B1"):
		return
	if not _check(game.call("SoundsPlayingForTest", "B1") <= 1, "B1 never plays on two voices at once"):
		return
	_key(KEY_A)
	_key(KEY_W)
	_key(KEY_W)
	await _frames(2)

	# A plant about to wither on C3.
	game.call("SetPlantForTest", 8, 2, 0.0, 89.6, true, 0)
	_click_control(hud.get_node("Pause"))   # 开始
	await _frames(2)
	if not _check(game.call("ClockBeatForTest") == "Start", "starting the day gives the clock a start beat"):
		return
	game.call("AdvanceForTest", 30.0 / 4.0 - 0.2)   # dark plants lose some, C3 dies
	await _frames(3)
	if not _check(game.call("HasRemainsViewForTest", 8) and game.call("HasRemainsForTest", 8), "C3 withers to death and leaves remains"):
		return
	if not _check(game.call("ClockTextForTest").begins_with("01:") and game.call("ClockBeatForTest") == "Hour", "the clock runs with the day (1:xx after ~7 s) and beats on the hour"):
		return
	game.call("AdvanceForTest", 30.0 - game.call("ElapsedSeconds"))
	await _frames(2)
	if not _check(game.call("ClockTextForTest") == "06:00" and game.call("ClockBeatForTest") == "Milestone", "30 s of game time is 06:00, a milestone beat"):
		return
	# The field: lit A1 and a lit mother on B1, two plants in the dark.
	for p in [[0, 2, 20.0, 0.0, false, 0], [1, 3, 6.0, 10.0, false, 0], [7, 2, 20.0, 30.0, false, 0], [6, 1, 12.0, 20.0, false, 0]]:
		game.call("SetPlantForTest", p[0], p[1], p[2], p[3], p[4], p[5])
	await _frames(3)
	var open: Array = game.call("OpenCardSlots")
	if not _check(open.is_empty(), "lit plants do not show a card by themselves"):
		return
	_mouse_to(game.call("CellScreen", 1))
	await _frames(3)
	if not _check(game.call("OpenCardSlots").is_empty(), "hovering a plant does not show its card"):
		return
	_click(game.call("CellScreen", 8))
	await _frames(2)
	var remains_card := hud.get_node("Cards/Card8")
	if not _check((remains_card.find_child("CardTitle", true, false) as Label).text == "C3 · 苜蓿残骸", "the remains card says 残骸 (of the species)"):
		return
	_click(game.call("CellScreen", 1))
	_mouse_to(Vector2(640, 700))
	await _frames(3)
	if not _check(Array(game.call("OpenCardSlots")) == [1] and hud.get_node_or_null("Cards/Card8") == null, "the mother card replaces the remains card"):
		return
	var harvest := hud.get_node("Cards/Card1").find_child("Harvest", true, false) as Button
	if not _check(harvest.visible and not harvest.disabled and harvest.text.contains("2"), "the mother card has a harvest button"):
		return
	await _capture("v11-overview.png")

	# Sowing on remains is refused; the shovel clears them.
	_click_control(hud.get_node("Seeds"))
	_click(game.call("CellScreen", 8))
	await _frames(2)
	if not _check(game.call("HasRemainsForTest", 8) and hint.text.contains("格子被占"), "cannot sow on remains"):
		return
	# The shovel costs 1 reward point (关卡具体数值 4.3): give the test a few.
	game.call("SetPointsForTest", 5)
	await _frames(1)
	_click_control(hud.get_node("Shovel"))
	await _frames(1)
	if not _check((hud.get_node("Shovel") as Button).text == "已选  铲子", "the shovel button arms the shovel"):
		return
	_right_click(Vector2(640, 360))
	await _frames(2)
	if not _check(not game.call("SelectingForTest") and Array(game.call("OpenCardSlots")) == [8], "right click drops the shovel and leaves the current card"):
		return
	_click_control(hud.get_node("Shovel"))
	await _frames(2)
	var seeds_before: int = game.call("SeedsForTest")
	_click(game.call("CellScreen", 8))
	# 12-09（豪猪 5）：铲掉一株就放下铲子，第二铲要再拿一次。
	await _frames(2)
	if not _check(not game.call("SelectingForTest"), "one shovel puts the shovel down"):
		return
	_click_control(hud.get_node("Shovel"))
	_click(game.call("CellScreen", 7))
	await _frames(2)
	if not _check(game.call("IsPitEmptyForTest", 8) and game.call("IsPitEmptyForTest", 7) and not game.call("HasRemainsForTest", 7), "the shovel clears remains and a live plant, leaving no remains"):
		return
	if not _check(game.call("SeedsForTest") == seeds_before, "shovelling gives no seeds back"):
		return
	await _frames(1)

	_click(game.call("CellScreen", 1))
	await _frames(2)
	harvest = hud.get_node("Cards/Card1").find_child("Harvest", true, false) as Button
	_click_control(harvest)
	await _frames(2)
	if not _check(game.call("SeedsForTest") == seeds_before + 2 and game.call("IsPitEmptyForTest", 1), "harvest: +2 seeds, the mother is gone without remains"):
		return
	_click_control(hud.get_node("Cards/Card1").find_child("Close", true, false))
	_mouse_to(Vector2(640, 700))
	await _frames(2)
	if not _check(not game.call("OpenCardSlots").has(1), "the close button closes a card"):
		return

	_click(game.call("CellScreen", 6))
	await _frames(2)
	_right_click(Vector2(640, 360))
	await _frames(2)
	if not _check(game.call("OpenCardSlots").is_empty(), "right click with nothing selected closes the cards"):
		return

	# Speed change closes clicked cards except lit plants'; pause closes everything.
	_click(game.call("CellScreen", 6))
	await _frames(2)
	if not _check(Array(game.call("OpenCardSlots")) == [6], "the unlit plant's card opens before changing speed"):
		return
	_click_control(hud.get_node("Speed"))
	await _frames(2)
	if not _check(game.call("OpenCardSlots").is_empty(), "changing speed closes the unlit plant's card"):
		return
	_click(game.call("CellScreen", 0))
	_mouse_to(Vector2(640, 700))
	await _frames(2)
	_click_control(hud.get_node("Speed"))
	_mouse_to(Vector2(640, 700))
	await _frames(2)
	if not _check(Array(game.call("OpenCardSlots")) == [0], "changing speed keeps the lit plant's card"):
		return
	_click_control(hud.get_node("Pause"))
	_mouse_to(Vector2(640, 700))
	await _frames(2)
	if not _check(game.call("OpenCardSlots").is_empty(), "pausing closes every card"):
		return
	_click_control(hud.get_node("Pause"))
	await _frames(1)

	var log: Array = game.call("SoundLog")
	for id in ["B3", "E1", "C5", "F1", "D1", "D4", "E3", "E2", "pause", "resume", "D6"]:
		if not _check(log.has(id), "sound event %s was requested" % id):
			return
	if not _check(not log.has("loop+A1") and not log.has("loop+B4"), "no room hum or light hum (taken out as too noisy)"):
		return

	game.call("AdvanceForTest", 45.2 - game.call("ElapsedSeconds"))
	await _frames(2)
	if not _check(game.call("ClockTextForTest").begins_with("09:") and game.call("ClockBeatForTest") == "Late", "the last hours beat in warning colour"):
		return
	game.call("SetPlantForTest", 0, -1, 0, 0, false, 0) # remove the lit mother worth the full 30-point goal
	game.call("AdvanceForTest", 200.0)
	await _frames(3)
	if not _check(not (hud.get_node("Result") as Control).visible, "the result waits while 12:00 flashes"):
		return
	await _wait(0.8)
	if not _check(game.call("ClockBeatForTest") == "End" and game.call("ClockTextForTest") == "12:00", "the day ends at 12:00 with an end beat"):
		return
	var result := hud.get_node("Result") as Control
	if not _check(result.visible and (result.find_child("ResultTitle", true, false) as Label).text == "第 1 天　未达标", "the failed day says 第 1 天　未达标"):
		return
	# 迭代 2: a lost day keeps no points, so its card lists what happened instead of a seed exchange.
	var ledger := result.find_child("Ledger", true, false) as Control
	var rows := PackedStringArray()
	for child in ledger.get_children():
		rows.append((child as Label).text)
	if not _check(rows.size() >= 2 and not " ".join(rows).contains("剩下的种子"), "a lost day lists its record, not the seed exchange"):
		return
	if not _check((result.find_child("ResultNote", true, false) as Label).text == "重开会回到这一天开始时的样子" and (result.find_child("Retry", true, false) as Button).text == "重开这一天", "and offers to replay the day"):
		return
	if not _check(game.call("OpenCardSlots").is_empty(), "cards are hidden at the result"):
		return
	log = game.call("SoundLog")
	if not _check(log.has("E6") and log.has("settle"), "result sound and music ducks"):
		return
	await _capture("v11-result.png")
	_click_control(result.find_child("Retry", true, false))
	await _frames(2)
	if not _check(not result.visible and game.call("ClockTextForTest") == "00:00" and game.call("ClockBeatForTest") == "" and game.call("SoundLog").has("E7"), "replaying the day starts it again"):
		return
	print("PASS subsystem V1.1 interface")
	quit(0)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout


func _capture(name: String) -> void:
	if capture_dir.is_empty():
		return
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	assert(image.save_png(capture_dir.path_join(name)) == OK)


func _key(code: Key) -> void:
	var press := InputEventKey.new()
	press.physical_keycode = code
	press.pressed = true
	root.push_input(press, true)
	var release := InputEventKey.new()
	release.physical_keycode = code
	root.push_input(release, true)


## Press or release a key through Input, so Input.is_physical_key_pressed sees it held.
func _hold(code: Key, down: bool) -> void:
	var e := InputEventKey.new()
	e.physical_keycode = code
	e.pressed = down
	Input.parse_input_event(e)
	Input.flush_buffered_events()


func _mouse_to(point: Vector2) -> void:
	var motion := InputEventMouseMotion.new()
	motion.position = point
	motion.global_position = point
	root.push_input(motion, true)


func _right_click(point: Vector2) -> void:
	for down in [true, false]:
		var e := InputEventMouseButton.new()
		e.position = point
		e.global_position = point
		e.button_index = MOUSE_BUTTON_RIGHT
		e.pressed = down
		root.push_input(e, true)


func _click_control(control: Control) -> void:
	_click(control.get_global_rect().get_center())


func _click(point: Vector2) -> void:
	for down in [true, false]:
		var motion := InputEventMouseMotion.new()
		motion.position = point
		motion.global_position = point
		root.push_input(motion, true)
		var e := InputEventMouseButton.new()
		e.position = point
		e.global_position = point
		e.button_index = MOUSE_BUTTON_LEFT
		e.button_mask = MOUSE_BUTTON_MASK_LEFT if down else 0
		e.pressed = down
		root.push_input(e, true)


func _check(ok: bool, what: String) -> bool:
	if not ok:
		push_error("FAIL: " + what)
		quit(1)
	return ok
