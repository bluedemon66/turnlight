extends SceneTree

var game: Node
var hud: Control


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	var hint := hud.get_node("Hint") as Label
	_click_control(hud.get_node("Shop"))
	await _frames(2)
	if not _check(not hud.get_node("ShopRow/BuyLamp").visible, "day one hides the auxiliary lamp offer"):
		return
	var buy := hud.get_node("ShopRow/Buy_pansy") as Button
	_click_control(buy)
	await _frames(2)
	if not _check(hint.text == "奖励点不够啦，还差 2 点" and buy.modulate == Color.GRAY and game.call("SoundLog").has("D4"), "short shop entry explains the missing points"):
		return
	game.call("SetPointsForTest", 5)
	var count: int = game.call("SeedCountForTest", "pansy")
	_click_control(buy)
	await _frames(2)
	if not _check(game.call("PointsForTest") == 3 and game.call("SeedCountForTest", "pansy") == count + 1 and hint.text == "买到啦！三色堇种子 +1" and game.call("SoundLog").has("D6"), "shop delivers one paid seed"):
		return
	_click_control(hud.get_node("Seeds"))
	if not _check(not buy.is_visible_in_tree(), "sowing closes shop"):
		return
	_click_control(hud.get_node("Seeds"))
	game.call("SetPlantForTest", 0, 3, 0, 0, false, 0)
	_click_control(hud.get_node("Pause"))
	await _frames(2)
	if not _check(game.call("OpenCardSlots").is_empty(), "lit cards start off"):
		return
	_mouse_to(game.call("CellScreen", 0))
	await _frames(3)
	if not _check(game.call("OpenCardSlots").is_empty(), "hover does not open a card"):
		return
	_click(game.call("CellScreen", 0))
	await _frames(3)
	var title := hud.get_node("Cards/Card0").find_child("CardTitle", true, false) as Label
	_click_control(title)
	_mouse_to(Vector2(640, 700))
	await create_timer(0.7).timeout
	if not _check(Array(game.call("OpenCardSlots")) == [0], "a clicked card stays; its body does not pin an underlying pit"):
		return
	if not await _walk_to_action(0, "Harvest"):
		return
	if not _check(game.call("IsPitEmptyForTest", 0), "hover harvest removes the mother"):
		return
	game.call("SetPlantForTest", 0, 3, 0, 0, false, 0)
	_click_control(hud.get_node("Shop"))
	_click_control(hud.get_node("Pause"))
	if not _check(not buy.is_visible_in_tree(), "pausing closes shop"):
		return
	if not await _walk_to_action(0, "Harvest"):
		return
	# 12-09（Dagaz 2）：暂停时可以收割了（以前是「已暂停。点「继续」后可以收割。」）。
	if not _check(game.call("IsPitEmptyForTest", 0) and game.call("PausedForTest"), "paused harvest works and the clock stays paused"):
		return

	game.call("JumpToDayForTest", 3)
	_click_control(hud.get_node("Shop"))
	await _frames(2)
	var lamp_offer := hud.get_node("ShopRow/BuyLamp") as Button
	if not _check(lamp_offer.is_visible_in_tree() and lamp_offer.text.contains("6 点"), "day three offers the first auxiliary lamp"):
		return
	var before: int = game.call("PointsForTest")
	_click_control(lamp_offer)
	await _frames(2)
	if not _check(game.call("PointsForTest") == before - 6 and hud.get_node("LampControls/Lamp1").visible and not lamp_offer.visible, "purchase deducts six points and unlocks one lamp control"):
		return
	if not _check(game.call("SelectedLampForCapture") == 1 and game.call("FeedbackTierForTest") == 3, "purchase selects the auxiliary lamp and gives heavy feedback"):
		return
	game.call("JumpToDayForTest", 6)
	_key(KEY_E)
	await _frames(2)
	var half: Vector2 = game.call("BeamHalfForTest")
	if not _check(half.is_equal_approx(Vector2(sqrt(2), 0.5)), "diagonal shader uses the longer major axis"):
		return
	_click_control(hud.get_node("Seeds"))
	game.call("SetSeedCountForTest", "pansy", 8)
	game.call("SetSeedCountForTest", "sun", 0)
	await _frames(3)
	var picker := hud.get_node("SeedPicker")
	if not _check(picker.visible and picker.get_node("Pick_pansy").text.ends_with("×8") and not picker.has_node("Pick_sun"), "open picker tracks counts and kinds"):
		return
	game.call("PickSeedsForTest", "pansy")
	_click(game.call("CellScreen", 19))
	await _frames(2)
	if not _check(game.call("MarkerCellForTest") == -1 and game.call("SpeciesAtForTest", 19) == "pansy" and game.call("ShovelTextForTest").begins_with("铲子"), "before its day the marker is a plain cell; days 1 to 6 keep the shovel"):
		return

	# Day 8: the marker shows, takes only the bamboo, and the shovel has become moving.
	game.call("JumpToDayForTest", 8)
	await _frames(3)
	if not _check(game.call("MarkerCellForTest") == 19 and game.call("FeedbackTierForTest") == 3 and game.call("PointsForTest") == 1, "day eight shows the marker with heavy feedback and hands out one point"):
		return
	if not _check(game.call("ShovelTextForTest") == "搬家 · 1 点" and not hud.get_node("Shovel").disabled, "the shovel button reads as moving, one point"):
		return
	game.call("SetSeedCountForTest", "pansy", 1)
	game.call("PickSeedsForTest", "pansy")
	_click(game.call("CellScreen", 19))
	await _frames(2)
	if not _check(hint.text == "标记格：这里只能种窜天竹" and game.call("IsPitEmptyForTest", 19), "the marker refuses other seeds"):
		return
	game.call("SelectForTest", 19)
	await _frames(2)
	if not _check(_note(19) == "标记格：这里只能种窜天竹", "marker pit card"):
		return
	game.call("SelectForTest", -1)
	game.call("PickSeedsForTest", "bamboo")
	_click(game.call("CellScreen", 14))
	await _frames(2)
	if not _check(hint.text == "今天的窜天竹要种在标记格上" and game.call("IsPitEmptyForTest", 14), "the day's bamboo only goes on the marker"):
		return
	_right_click(game.call("CellScreen", 14))
	await _frames(2)
	_click_control(hud.get_node("Shovel"))
	await _frames(2)
	_click(game.call("CellScreen", 10))
	await _frames(2)
	if not _check(game.call("MovingFromForTest") == 10 and hint.text.begins_with("再点一个空格"), "the first click picks the plant up"):
		return
	_right_click(game.call("CellScreen", 24))
	await _frames(2)
	if not _check(game.call("MovingFromForTest") == -1 and not game.call("SelectingForTest") and game.call("SpeciesAtForTest", 10) == "pansy", "right click cancels the move"):
		return
	_click_control(hud.get_node("Shovel"))
	await _frames(2)
	_click(game.call("CellScreen", 10))
	await _frames(2)
	_click(game.call("CellScreen", 19))
	await _frames(2)
	if not _check(hint.text == "标记格只能种窜天竹。" and game.call("SpeciesAtForTest", 10) == "pansy", "a plant cannot be moved onto the marker"):
		return
	_click(game.call("CellScreen", 24))
	await _frames(2)
	if not _check(game.call("SpeciesAtForTest", 24) == "pansy" and game.call("IsPitEmptyForTest", 10) and game.call("PointsForTest") == 0 and game.call("EventLog").has("Moved"), "the second click moves it for one point"):
		return
	if not _check(hud.get_node("Shovel").disabled and game.call("ShovelTextForTest") == "搬家 · 2 点", "the next move costs two; greyed without points"):
		return
	game.call("PickSeedsForTest", "bamboo")
	_click(game.call("CellScreen", 19))
	await _frames(2)
	if not _check(game.call("SpeciesAtForTest", 19) == "bamboo", "the player sows the bamboo on the marker"):
		return
	# 交换 (12-07): the second click on another plant swaps the two.
	game.call("SetPointsForTest", 5)
	await _frames(2)
	_click_control(hud.get_node("Shovel"))
	await _frames(2)
	_click(game.call("CellScreen", 11))
	await _frames(2)
	if not _check(game.call("MovingFromForTest") == 11 and hint.text.contains("交换位置"), "the pick-up hint says a swap is possible"):
		return
	_click(game.call("CellScreen", 3))
	await _frames(2)
	if not _check(hint.text == "窜天竹和竹柱不能交换。" and game.call("SpeciesAtForTest", 11) == "pansy" and game.call("PointsForTest") == 5, "a bamboo takes no part in a swap"):
		return
	_click(game.call("CellScreen", 12))
	await _frames(2)
	if not _check(game.call("SpeciesAtForTest", 11) == "fern" and game.call("SpeciesAtForTest", 12) == "pansy" and game.call("PointsForTest") == 3 and game.call("MovingFromForTest") == -1 and hint.text.contains("换好位置啦"), "clicking another plant swaps the two for the price of one move"):
		return
	if not _check(game.call("ShovelTextForTest") == "搬家 · 3 点", "a swap counts as one move"):
		return

	game.call("JumpToDayForTest", 6)
	_click_control(hud.get_node("Pause"))
	_key(KEY_D)
	_key(KEY_D)
	_key(KEY_S)
	game.call("AdvanceForTest", 1.0)
	await _frames(2)
	if not _check(not game.call("IsSlotLit", 3) and game.call("IsSlotLit", 8) and game.call("OpenCardSlots").is_empty(), "light opens no card by itself"):
		return
	_key(KEY_W)
	game.call("AdvanceForTest", 1.0)
	await _frames(2)
	game.call("SelectForTest", 3)
	_click_control(hud.get_node("Speed"))
	if not _check(game.call("OpenCardSlots").has(3), "speed retains partly lit bamboo"):
		return

	game.call("JumpToDayForTest", 6)
	game.call("PickSeedsForTest", "sun")
	_click(game.call("CellScreen", 1))
	game.call("SetBudsForTest", 1, 1)
	if not await _walk_to_action(1, "Bud"):
		return
	_click_control(hud.get_node("Pause"))
	if not await _walk_to_action(1, "Bud"):
		return
	await _frames(2)
	if not _check(hint.text == "已暂停。点「继续」后可以送出花苞。", "paused bud refuses"):
		return
	_click_control(hud.get_node("Pause"))
	_click(game.call("CellScreen", 20))
	if not _check(not game.call("EventLog").has("BudGiven"), "pause cancels pending bud"):
		return

	game.call("JumpToDayForTest", 7)
	# 迭代 14: wait on real time, not 660 frames (same fix as campaign_days in 迭代 12). The day-seven turning runs
	# on real seconds (10 s unless a plant dies first); headless draws about 140 frames a second here, so 660 frames
	# were only 4.7 s, the scene had not started, and the later bud walk ran against an unturned lamp.
	var started := Time.get_ticks_msec()
	while not game.call("StoryRunningForTest") and Time.get_ticks_msec() - started < 15000:
		await process_frame
	if not _check(game.call("StoryRunningForTest"), "day seven turning reaches its scene within 15 s"):
		return
	# 追加版: a jump into day 7 plays the show from the lamp stopping (no false day): skip each of its steps.
	for step in 12:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	game.call("SetSeedCountForTest", "pansy", 0)
	for i in 3:
		var lamp := hud.get_node("LampControls/Lamp%d" % i) as Button
		if not _check(lamp.disabled and lamp.visible == (i == 0), "fresh day-seven jump shows only the locked main lamp"):
			return
	if not _check(hud.get_node("Shop").visible, "shop available on day seven"):
		return
	game.call("SelectForTest", 14)
	await _frames(2)
	if not _check(_note(14) == "手里没有种子了", "no sowable seeds on day seven"):
		return
	game.call("SelectForTest", -1)
	await _frames(2)
	game.call("AdvanceForTest", 5.1)
	await _frames(2)
	if not await _walk_to_action(6, "Bud"):
		return
	_click(game.call("CellScreen", 20))
	await _frames(2)
	if not _check(game.call("EventLog").has("BudGiven"), "day seven hover bud reaches its recipient"):
		return
	if not _check(game.call("OpenCardSlots").is_empty(), "sending the bud closes the source card"):
		return

	# Use the real fern card after growing a fern seed in the fixed main beam (day 9 hands out none since 12-06).
	game.call("JumpToDayForTest", 9)
	await _frames(3) # allow queued cards from the previous day to leave the GUI
	game.call("SetSeedCountForTest", "fern", 1)
	game.call("PickSeedsForTest", "fern")
	_click(game.call("CellScreen", 8))
	if not _check(game.call("SpeciesAtForTest", 8) == "fern" and game.call("IsSlotLit", 8), "C2 contains a fern in the fixed beam"):
		return
	_click(game.call("CellScreen", 8))
	await _frames(2)
	var fern_card := hud.get_node_or_null("Cards/Card8")
	if not _check(fern_card != null, "clicking the fern opens its own card"):
		return
	var fern_button := fern_card.find_child("East", true, false) as Button
	if not _check(not fern_button.is_visible_in_tree(), "seed fern has no direction controls"):
		return
	for second in 50:
		if game.call("StageAtForTest", 8) >= 2:
			break
		game.call("AdvanceForTest", 1.0)
	await _frames(2)
	if not _check(game.call("StageAtForTest", 8) >= 2, "fern reached normal stage in the fixed beam"):
		return
	for direction in ["North", "East", "South", "West"]:
		var arrow := fern_card.find_child(direction, true, false) as Button
		if not _check(arrow != null and arrow.is_visible_in_tree() and not arrow.disabled, "normal fern shows " + direction + " control"):
			return
	_click_control(fern_button)
	await _frames(2)
	if not _check(game.call("FernDirectionForTest", 8) == "East", "fern card sets direction"):
		return
	game.call("JumpToDayForTest", 11)
	await _frames(3)
	var sun_card_slot := 9 # C2, the light mother
	game.call("SelectForTest", sun_card_slot)
	await _frames(2)
	if not _check(hud.get_node("Cards/Card9").find_child("GrowRoot", true, false) == null and game.call("MarkerCellForTest") == 42, "no root network; day eleven shows the last marker"):
		return
	game.call("JumpToDayForTest", 12)
	game.call("SetPlantForTest", 14, -1, 0, 0, false, 0)
	game.call("SelectForTest", 14)
	await _frames(2)
	if not _check(_note(14) == "菩提藤只能种在竹柱脚下", "only vine seeds available"):
		return
	game.call("SelectForTest", -1)
	await _frames(2)
	game.call("PickSeedsForTest", "bodhi")
	_click(game.call("CellScreen", 42))
	await _frames(2)
	var bar_position: Vector2 = game.call("BarPositionForTest", 42)
	var vine := game.get_node("Field/Overlay/Plants/Vine42") as Node2D
	if not _check(game.call("VineBarVisibleForTest", 42) and bar_position.y < vine.position.y, "vine bar is above the vine"):
		return
	for day in [1, 3, 5, 9, 11]:
		game.call("JumpToDayForTest", day)
		await _frames(2)
		var side: int = {1: 3, 3: 4, 5: 5, 9: 6, 11: 7}[day]
		for cell in range(side * side):
			if not _check(game.call("SlotAtScreenForTest", game.call("CellScreen", cell)) == cell, "day %d projects cell %d back to itself" % [day, cell]):
				return
		if day >= 3 and not _check(hud.get_node("Day").text == "DAY %03d" % day and game.call("ClockTextForTest") == "00:00", "camera stamp has only a day number and the clock starts at midnight"):
			return
	print("PASS chamber UI 2.0")
	quit(0)


func _note(slot: int) -> String:
	return hud.get_node("Cards/Card%d" % slot).find_child("CardNote", true, false).text


func _walk_to_action(slot: int, action: String) -> bool:
	var start: Vector2 = game.call("CellScreen", slot)
	if not game.call("OpenCardSlots").has(slot):
		_click(start)
	await _frames(3)
	var card := hud.get_node_or_null("Cards/Card%d" % slot) as Control
	if not _check(card != null, "click opens card %d" % slot):
		return false
	var button := card.find_child(action, true, false) as Button
	var target := button.get_global_rect().get_center()
	var position := card.position
	for i in range(1, 13):
		_mouse_to(start.lerp(target, i / 12.0))
		await _frames(2)
		if not _check(is_instance_valid(card) and card.position.is_equal_approx(position), "card stays open and still on the way to " + action):
			return false
	await create_timer(0.7).timeout
	if not _check(is_instance_valid(card) and card.position.is_equal_approx(position), "card stays still while hovering over " + action):
		return false
	if not _check(button.is_visible_in_tree() and not button.disabled and button.size.y >= 28, action + " is reachable"):
		return false
	_click(target)
	await _frames(2)
	return true


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _key(code: Key) -> void:
	var press := InputEventKey.new()
	press.physical_keycode = code
	press.pressed = true
	root.push_input(press, true)
	var release := InputEventKey.new()
	release.physical_keycode = code
	root.push_input(release, true)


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
