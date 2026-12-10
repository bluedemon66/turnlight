extends SceneTree

## 12-10 受控引导（飞书《关卡引导》第三章）：第 1 天从问询到收尾环节走一遍，并且在每一类步骤里乱按乱点，确认只有被点名的那一个操作有效。
##   godot --headless --path . --script res://tests/guide_controlled.gd
var game: Node
var hud: Control
var failed := false
var capture := false
var saved := 0
const SHOTS := "res://docs/ui-mockup/guide-1210"


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	capture = DisplayServer.get_name() != "headless"
	if capture:
		DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(SHOTS))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	Engine.time_scale = 4.0
	game.call("EnableGuideForTest")
	await _frames(4)
	_expect(await _at("G01"), "day 1 opens with the question")
	var lamp0: Vector2 = game.call("LampPositionForTest")
	game.call("PressKeyForTest", "S")
	await _frames(3)
	_expect(game.call("LampPositionForTest") == lamp0, "the question takes no lamp key")
	game.call("TutorialChooseForTest", 0)
	_expect(await _at("G02"), "「带我走一遍流程」 goes on to the goal")
	_expect(game.call("GuidedDayForTest") and game.call("GuideClockTextForTest") == "引导中", "the guided day shows 「引导中」 for the clock")
	_expect(game.call("DayForTest") == 1 and not game.call("FogActiveForTest"), "day 1, no fog yet")
	game.call("TutorialClickForTest")
	_expect(await _at("G03"), "the seeds")
	game.call("PressPitForTest", 1)
	await _frames(2)
	_expect(game.call("IsPitEmptyForTest", 1), "a step that asks for the seed bar does not take a cell")
	hud.get_node("Seeds").pressed.emit()
	_expect(await _at("G04"), "picking the seed up goes on")
	game.call("PressPitForTest", 0)
	await _frames(3)
	_expect(game.call("IsPitEmptyForTest", 0) and game.call("TutorialStepForTest") == "G04", "G04 takes B1 only, not A1")
	# 真点击（走视口的输入，经过引导层）：A1 点不进去，B1 点得进去。
	await _click_slot(0)
	await _click_at(Vector2(30, 200))
	_expect(game.call("IsPitEmptyForTest", 0) and game.call("TutorialStepForTest") == "G04", "a real click on A1 or on nothing does nothing at G04")
	await _click_slot(1)
	_expect(await _at("G05"), "B1 sown by a real click, then A1")
	var el: float = game.call("ElapsedSeconds")
	await _frames(30)
	_expect(is_equal_approx(game.call("ElapsedSeconds"), el), "G05 holds the day's time")
	game.call("PressPitForTest", 4)
	await _frames(2)
	_expect(game.call("IsPitEmptyForTest", 4), "G05 takes A1 only")
	await _click_slot(4)
	_expect(game.call("IsPitEmptyForTest", 4), "a real click on the wrong cell does nothing at G05")
	await _click_slot(0)
	_expect(await _at("G06"), "both seeds down")
	_expect(game.call("TutorialKindForTest") == "Read" and game.call("TutorialFootForTest") == "按任意键继续", "a reading step says 按任意键继续")
	game.call("PressKeyForTest", "Shift")
	await _frames(40)
	_expect(game.call("TutorialStepForTest") == "G06", "a bare Shift does not continue; the step waits as long as the player reads")
	game.call("TutorialIdleForTest", 500.0)
	await _frames(4)
	_expect(not game.call("TutorialAskingForTest"), "a reading step never asks 'continue the tutorial?'")
	var lamp_g06: Vector2 = game.call("LampPositionForTest")
	await _frames(60)
	await _click_at(Vector2(30, 200))
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G07", "a mouse click continues a reading step")
	_expect(game.call("LampPositionForTest") == lamp_g06, "the click that continued did nothing else")
	_expect(game.call("TutorialBlockingForTest") and game.call("TutorialShownForTest") and game.call("TutorialKindForTest") == "Watch" and game.call("TutorialFootForTest") == "观察中", "the wait shows a caption and says 观察中")
	game.call("PressKeyForTest", "D")
	game.call("PressPitForTest", 4)
	hud.get_node("Seeds").pressed.emit()
	await _frames(3)
	_expect(game.call("LampPositionForTest") == lamp0 and game.call("IsPitEmptyForTest", 4), "nothing else works while the bars fill")
	_expect(await _at("G08", 15.0), "both plants grown one stage")
	_expect(game.call("StageAtForTest", 0) >= 1 and game.call("StageAtForTest", 1) >= 1, "the script grew them")
	await _frames(60)
	game.call("PressKeyForTest", "Z")
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G09", "any key continues a reading step (G08)")
	_expect(await _at("G09"), "the lamp")
	game.call("PressKeyForTest", "D")
	game.call("PressKeyForTest", "A")
	game.call("PressKeyForTest", "W")
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G09", "G09 takes S only")
	game.call("PressKeyForTest", "S")
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G10a", "S moves the light and goes on")
	_expect(not game.call("TutorialHoldingForTest"), "the time runs while the light travels, before the caption is read")
	_expect(await _at("G10a", 5.0), "G10a shows once the light has moved")
	_expect(game.call("LightAtForTest", 0) == "None" and game.call("LightAtForTest", 1) == "None", "the light is off both plants when the captions come")
	_expect(game.call("TutorialKindForTest") == "Read" and game.call("TutorialHoldingForTest"), "G10a is read at the reader's pace: time holds")
	game.call("TutorialContinueForTest")
	_expect(await _at("G10b", 5.0), "the second caption")
	game.call("TutorialContinueForTest")
	_expect(await _at("G10c", 5.0), "the dark builds while the player watches")
	_expect(await _at("G11a", 15.0), "the red frame step")
	_expect(game.call("TutorialHoldingForTest"), "G11a holds the time")
	_expect(game.call("StatusForTest") == "Playing", "nobody withered")
	game.call("TutorialContinueForTest")
	_expect(await _at("G11b", 5.0), "now the player is told to bring the light back")
	_expect(game.call("TutorialKindForTest") == "Act" and game.call("TutorialActionForTest").begins_with("▶") and game.call("TutorialBreathingForTest"), "an act step has a gold action line and a breathing highlight")
	game.call("PressKeyForTest", "S")
	game.call("PressKeyForTest", "D")
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G11b", "G11b takes W only")
	game.call("PressKeyForTest", "W")
	_expect(await _at("G12a", 5.0), "the card")
	game.call("PressPitForTest", 0)
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G12a", "G12a takes B1 only")
	await _click_slot(0)
	_expect(game.call("TutorialStepForTest") == "G12a", "a real click on A1 does nothing at G12a")
	await _click_slot(1)
	_expect(await _at("G12b", 5.0), "B1's card is open")
	game.call("TutorialClickForTest")
	_expect(await _at("G13", 5.0), "the speed")
	game.call("PressKeyForTest", "Space")
	await _frames(3)
	_expect(not game.call("PausedForTest"), "Space does nothing at G13")
	await _click_at(Vector2(30, 200))
	_expect(game.call("TutorialStepForTest") == "G13", "a real click elsewhere does nothing at G13")
	await _click_control(hud.get_node("Speed"))
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G14" and (hud.get_node("Speed") as Button).text == "2×", "2× goes on to the quick growth")
	_expect(await _at("G15", 25.0), "both plants mothers")
	_expect((hud.get_node("Speed") as Button).text == "1×", "G15 puts the speed back to 1×")
	_expect(game.call("StageAtForTest", 0) == 3 and game.call("StageAtForTest", 1) == 3, "both are mothers")
	game.call("TutorialClickForTest")
	_expect(await _at("G16", 5.0), "the fog warning")
	_expect(game.call("FogActiveForTest"), "the scripted fog is warning")
	game.call("TutorialClickForTest")
	_expect(await _at("G17", 15.0), "B1 turned yellow before the fog")
	_expect(game.call("FormAtForTest", 1) == "Yellow", "B1 is yellow")
	game.call("TutorialClickForTest")
	_expect(await _at("G18", 5.0), "the traits")
	game.call("TutorialClickForTest")
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G19", "back to the silent wait while the fog comes and goes")
	_expect(await _at("G20", 30.0), "the fog is over")
	game.call("PressKeyForTest", "W")
	game.call("PressKeyForTest", "A")
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G20", "G20 takes D only")
	game.call("PressKeyForTest", "D")
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G21", "D moves the light right; A1 borrows")
	_expect(await _at("G22", 20.0), "A1 turned yellow")
	_expect(game.call("FormAtForTest", 0) == "Yellow", "A1 is yellow")
	game.call("PressKeyForTest", "A")
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G23", "A brings the light back")
	_expect(await _at("G24", 20.0), "B1 turned green")
	_expect(game.call("FormAtForTest", 1) == "Green", "B1 is green (%s, A1 %s, step %s)" % [game.call("FormAtForTest", 1), game.call("FormAtForTest", 0), game.call("TutorialStepForTest")])
	var harvest := hud.get_node("Cards").find_child("Harvest", true, false) as Button
	_expect(harvest != null and harvest.is_visible_in_tree(), "the card is open on its harvest button")
	harvest.pressed.emit()
	_expect(await _at("G25a", 5.0), "harvested, now pick a seed up")
	_expect(game.call("PointsForTest") >= 0, "points are kept")
	hud.get_node("Seeds").pressed.emit()
	_expect(await _at("G25b", 5.0), "the seed is in hand, now sow it")
	game.call("PressPitForTest", 3)
	await _frames(2)
	_expect(game.call("IsPitEmptyForTest", 3), "G25b sows into B1 only")
	game.call("PressPitForTest", 1)
	_expect(await _at("G26", 5.0), "the hand-back")
	game.call("TutorialClickForTest")
	await _frames(4)
	_expect(game.call("TutorialStepForTest") == "" and not game.call("TutorialBlockingForTest"), "the tutorial lets go")
	_expect(game.call("GuideClockTextForTest") == "", "the clock is back")
	_expect(absf(game.call("RemainingForTest") - 30.0) < 1.0, "30 seconds left (%.1f)" % game.call("RemainingForTest"))
	_expect(game.call("WrapNextForTest") >= 0, "the wrap-up waits")
	_expect(game.call("TutorialSettingForTest"), "the settings switch is still on until the wrap-up ends")

	# 自由阶段：把剩下的种子种下，到点过关，收尾环节出场。
	hud.get_node("Seeds").pressed.emit()
	for cell in [3, 4, 5, 6]:
		if game.call("IsPitEmptyForTest", cell):
			game.call("PressPitForTest", cell)
			break
	hud.get_node("Seeds").pressed.emit()
	for cell in [7, 8, 5, 6]:
		if game.call("IsPitEmptyForTest", cell):
			game.call("PressPitForTest", cell)
			break
	game.call("AdvanceForTest", 31.0)
	_expect(await _at("G27", 8.0), "the result card: the bill")
	var next_button := hud.get_node("Result").find_child("Next", true, false) as Button
	next_button.pressed.emit()
	await _frames(3)
	_expect(game.call("TutorialStepForTest") == "G27" and game.call("DayForTest") == 1, "the card's button is shut until its step")
	game.call("TutorialClickForTest")
	_expect(await _at("G28", 3.0), "the points")
	game.call("TutorialClickForTest")
	_expect(await _at("G29", 3.0), "the next-day button")
	next_button.pressed.emit()
	await _frames(3)
	var wait := 0.0
	while game.call("TutorialStepForTest") != "G30" and wait < 6.0:
		if game.call("UnlockCardForTest") != "":
			game.call("PressKeyForTest", "Space")
		await process_frame
		wait += game.get_process_delta_time()
	print("after next: day %s wrapNext %s unlock %s status %s step %s" % [game.call("DayForTest"), game.call("WrapNextForTest"), game.call("UnlockCardForTest"), game.call("StatusForTest"), game.call("TutorialStepForTest")])
	_expect(game.call("DayForTest") == 2 and await _at("G30", 4.0), "day 2: the seeds")
	game.call("TutorialClickForTest")
	_expect(await _at("G31", 3.0), "the shop")
	hud.get_node("Seeds").pressed.emit()
	await _frames(2)
	_expect(game.call("TutorialStepForTest") == "G31", "G31 takes the shop button only")
	hud.get_node("Shop").pressed.emit()
	_expect(await _at("G32", 3.0), "the shelf is open")
	var points: int = game.call("PointsForTest")
	var seeds_before: int = game.call("SeedsForTest")
	hud.get_node("ShopRow/Buy_fern").emit_signal("pressed")
	await _frames(2)
	_expect(game.call("PointsForTest") == points, "G32 buys the pansy only")
	hud.get_node("ShopRow/Buy_pansy").pressed.emit()
	_expect(await _at("G33", 3.0), "the lamp is mentioned")
	_expect(game.call("PointsForTest") == points and game.call("SeedsForTest") == seeds_before + 1, "a real purchase: a seed, and the points are given back")
	_expect(game.call("TutorialTextForTest").contains("副光"), "the last step mentions the extra lamp (text only)")
	game.call("TutorialClickForTest")
	await _frames(4)
	_expect(game.call("TutorialStepForTest") == "" and game.call("WrapNextForTest") < 0, "the wrap-up ends")
	_expect(not game.call("TutorialSettingForTest"), "now the settings switch is off")
	print("guide_controlled: ", "FAILED" if failed else "ok")
	Engine.time_scale = 1.0
	quit(1 if failed else 0)


func _click_at(point: Vector2) -> void:
	var motion := InputEventMouseMotion.new()
	motion.position = point
	motion.global_position = point
	root.push_input(motion, true)
	for down in [true, false]:
		var e := InputEventMouseButton.new()
		e.position = point
		e.global_position = point
		e.button_index = MOUSE_BUTTON_LEFT
		e.button_mask = MOUSE_BUTTON_MASK_LEFT if down else 0
		e.pressed = down
		root.push_input(e, true)
		await _frames(2)


func _click_slot(slot: int) -> void:
	var size := root.get_visible_rect().size
	var sum := Vector2.ZERO
	var n := 0
	for y in range(80, int(size.y) - 90, 8):
		for x in range(60, int(size.x) - 60, 8):
			if game.call("SlotAtScreenForTest", Vector2(x, y)) == slot:
				sum += Vector2(x, y)
				n += 1
	if n > 0:
		await _click_at(sum / n)
	else:
		print("no screen point for cell ", slot)


func _click_control(node: Node) -> void:
	var c := node as Control
	await _click_at(c.get_global_rect().get_center())


func _at(id: String, seconds := 4.0) -> bool:
	var waited := 0.0
	while waited <= seconds:
		if game.call("TutorialStepForTest") == id and game.call("TutorialShownForTest") or (game.call("TutorialStepForTest") == id and id in ["G01"]):
			await _frames(2)
			if capture:
				await _frames(40)
				_shot(id)
			return true
		await process_frame
		waited += game.get_process_delta_time()
	print("not reached: %s (at %s)" % [id, game.call("TutorialStepForTest")])
	return false


func _expect(ok: bool, what: String) -> void:
	if not ok:
		failed = true
		print("FAIL: ", what)
		Engine.time_scale = 1.0
		quit(1)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _shot(stem: String) -> void:
	var image := root.get_texture().get_image()
	image.save_png(ProjectSettings.globalize_path("%s/%s.png" % [SHOTS, stem]))
	saved += 1
