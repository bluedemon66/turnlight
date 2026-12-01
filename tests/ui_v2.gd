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
	var buy := hud.get_node("ShopRow/Buy_alfalfa") as Button
	_click_control(buy)
	await _frames(2)
	if not _check(hint.text == "奖励点不够，还差 2 点" and buy.modulate == Color.GRAY and game.call("SoundLog").has("D4"), "short shop entry explains the missing points"):
		return
	game.call("SetPointsForTest", 5)
	var count: int = game.call("SeedCountForTest", "alfalfa")
	_click_control(buy)
	await _frames(2)
	if not _check(game.call("PointsForTest") == 3 and game.call("SeedCountForTest", "alfalfa") == count + 1 and hint.text == "买到 1 颗苜蓿种子" and game.call("SoundLog").has("D6"), "shop delivers one paid seed"):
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
	var title := hud.get_node("Cards/Card0").find_child("CardTitle", true, false) as Label
	_click_control(title)
	_mouse_to(Vector2(640, 700))
	await create_timer(0.7).timeout
	if not _check(game.call("OpenCardSlots").is_empty(), "card body does not pin an underlying pit"):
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
	if not _check(hint.text == "已暂停。点「继续」后可以收割。" and not game.call("IsPitEmptyForTest", 0), "paused harvest refuses"):
		return

	game.call("JumpToDayForTest", 6)
	_key(KEY_E)
	await _frames(2)
	var half: Vector2 = game.call("BeamHalfForTest")
	if not _check(half.is_equal_approx(Vector2(2 * sqrt(2), 0.5)), "diagonal shader uses the longer major axis"):
		return
	_click_control(hud.get_node("Seeds"))
	game.call("SetSeedCountForTest", "alfalfa", 8)
	game.call("SetSeedCountForTest", "sun", 0)
	await _frames(3)
	var picker := hud.get_node("SeedPicker")
	if not _check(picker.visible and picker.get_node("Pick_alfalfa").text.ends_with("×8") and not picker.has_node("Pick_sun"), "open picker tracks counts and kinds"):
		return
	game.call("PickSeedsForTest", "alfalfa")
	_click(game.call("CellScreen", 0))
	await _frames(2)
	if not _check(hint.text == "保留格：这里不能播种" and game.call("IsPitEmptyForTest", 0), "reserved sowing refuses"):
		return
	game.call("SelectForTest", 0)
	await _frames(2)
	if not _check(_note(0) == "保留格：这里不能播种", "reserved pit card"):
		return
	for slot in [0, -1]:
		game.call("DisplacedForTest", slot, "alfalfa")
		if not _check(hint.text == ("标记格上的苜蓿被挤走了" if slot == 0 else "标记格被占住，今天的窜天竹种不下"), "displacement message"):
			return

	game.call("JumpToDayForTest", 6)
	_click_control(hud.get_node("Pause"))
	_key(KEY_Q)
	_key(KEY_S)
	game.call("AdvanceForTest", 1.0)
	game.call("SetAutoCardsForTest", true)
	await _frames(2)
	if not _check(not game.call("IsSlotLit", 3) and game.call("IsSlotLit", 8) and game.call("OpenCardSlots").has(3), "bamboo auto card uses its lower cell"):
		return
	_click_control(hud.get_node("Cards/Card3").find_child("Close", true, false))
	_mouse_to(Vector2(640, 700))
	await _frames(3)
	if not _check(not game.call("OpenCardSlots").has(3), "manually closed bamboo stays closed while its lower cell is lit"):
		return
	game.call("SetAutoCardsForTest", false)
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
	if not _check(not hud.get_node("Shop").visible, "shop hidden from day seven"):
		return
	game.call("SelectForTest", 14)
	await _frames(2)
	if not _check(_note(14) == "这几天没有种子", "no sowable seeds on day seven"):
		return
	game.call("SelectForTest", -1)
	await _frames(2)
	if not await _walk_to_action(6, "Bud"):
		return
	_click(game.call("CellScreen", 20))
	await _frames(2)
	if not _check(game.call("EventLog").has("BudGiven"), "day seven hover bud reaches its recipient"):
		return

	game.call("JumpToDayForTest", 10)
	game.call("SetPlantForTest", 14, -1, 0, 0, false, 0)
	game.call("SelectForTest", 14)
	await _frames(2)
	if not _check(_note(14) == "菩提藤只能种在竹柱根部", "only vine seeds available"):
		return
	game.call("SelectForTest", -1)
	await _frames(2)
	game.call("PickSeedsForTest", "bodhi")
	_click(game.call("CellScreen", 0))
	await _frames(2)
	var bar_position: Vector2 = game.call("BarPositionForTest", 0)
	var vine := game.get_node("Field/Overlay/Plants/Vine0") as Node2D
	if not _check(game.call("VineBarVisibleForTest", 0) and bar_position.y < vine.position.y, "vine bar is above the vine"):
		return
	print("PASS chamber UI 2.0")
	quit(0)


func _note(slot: int) -> String:
	return hud.get_node("Cards/Card%d" % slot).find_child("CardNote", true, false).text


func _walk_to_action(slot: int, action: String) -> bool:
	var start: Vector2 = game.call("CellScreen", slot)
	_mouse_to(start)
	await _frames(3)
	var card := hud.get_node_or_null("Cards/Card%d" % slot) as Control
	if not _check(card != null, "hover opens card %d" % slot):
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
