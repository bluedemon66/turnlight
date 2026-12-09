extends SceneTree

## Run with a window and --fixed-fps 60. Each jump loads the configured opening field.
const DIRECTORY := "res://docs/ui-mockup/12day"
var game: Node
var hud: Control
var bot: Node
var saved := 0
var failures := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	if DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY)) != OK:
		push_error("Cannot create " + DIRECTORY)
		quit(1)
		return
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	for day in range(1, 13):
		await _jump(day)
		if day == 7:
			for frame in 900:
				if game.call("StoryRunningForTest"):
					break
				await process_frame
			while game.call("StoryRunningForTest"):
				game.call("SkipStoryForTest")
				await process_frame
		await _shot("d%02d-setup" % day, hud.get_node("Pause").text == "开始")
		hud.get_node("Pause").pressed.emit()
		bot.call("Begin")
		bot.call("Play", game, 14.0)
		await _frames(8)
		await _shot("d%02d-play" % day, game.call("StatusForTest") == "Playing" and hud.get_node("Pause").text != "开始")
		if day == 6:
			bot.call("Play", game, 130.0)
			if game.call("StatusForTest") != "Won":
				push_error("Day six did not settle with the bot's parked lights")
				quit(1)
				return
		if day == 12:
			for step in 160:
				if _climbing() or game.call("StatusForTest") != "Playing":
					break
				bot.call("Play", game, 1.0)
			await _frames(6)
			print("day 12 after wait: ", game.call("StatusForTest"), " climbing ", _climbing())
			await _shot("bodhi-climbing", _climbing() and game.call("StatusForTest") == "Playing")

	await _jump(3)
	hud.get_node("Shop").pressed.emit()
	await _frames(3)
	var offer := hud.get_node("ShopRow/BuyLamp") as Button
	await _shot("shop-aux", offer.is_visible_in_tree() and not offer.disabled)
	offer.pressed.emit()
	if hud.get_node("ShopRow").visible:
		hud.get_node("Shop").pressed.emit()
	await _frames(5)
	await _shot("aux-selected", hud.get_node("LampControls/Lamp1").is_visible_in_tree() and game.call("SelectedLampForCapture") == 1)

	await _jump(9)
	game.call("SetSeedCountForTest", "fern", 1)
	game.call("PickSeedsForTest", "fern")
	game.call("PressPitForTest", 8)
	for second in 50:
		if game.call("StageAtForTest", 8) >= 2:
			break
		game.call("AdvanceForTest", 1.0)
	game.call("SelectForTest", 8)
	await _frames(4)
	var fern_card := hud.get_node_or_null("Cards/Card8")
	var east := fern_card.find_child("East", true, false) as Button if fern_card else null
	await _shot("fern-direction", east != null and east.is_visible_in_tree())

	# 搬家 (第 7 天起): a plant picked up, the pointer over an empty cell.
	await _jump(7)
	for frame in 900:
		if game.call("StoryRunningForTest"):
			break
		await process_frame
	while game.call("StoryRunningForTest"):
		game.call("SkipStoryForTest")
		await process_frame
	game.call("SetPointsForTest", 1)
	await _frames(3)
	_press(hud.get_node("Shovel").get_global_rect().get_center())
	await _frames(2)
	_press(game.call("CellScreen", 21))
	await _frames(2)
	var motion := InputEventMouseMotion.new()
	motion.position = game.call("CellScreen", 13)
	motion.global_position = motion.position
	root.push_input(motion, true)
	await _frames(3)
	await _shot("d07-move", game.call("MovingFromForTest") == 21 and game.call("ShovelTextForTest") == "已选  搬家")

	# 标记格 on the day its pane breaks, and the 7×7 field of day 11.
	await _jump(8)
	await _shot("d08-marker", game.call("MarkerCellForTest") == 19 and game.call("ShovelTextForTest") == "搬家 · 1 点")
	await _jump(11)
	await _shot("d11-field", game.call("MarkerCellForTest") == 42)
	print("12day capture: %d/31 PNG, %d failures" % [saved, failures])
	quit(0 if saved == 31 and failures == 0 else 1)

func _press(point: Vector2) -> void:
	for down in [true, false]:
		var move := InputEventMouseMotion.new()
		move.position = point
		move.global_position = point
		root.push_input(move, true)
		var e := InputEventMouseButton.new()
		e.position = point
		e.global_position = point
		e.button_index = MOUSE_BUTTON_LEFT
		e.button_mask = MOUSE_BUTTON_MASK_LEFT if down else 0
		e.pressed = down
		root.push_input(e, true)

func _jump(day: int) -> void:
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	await _frames(4)

func _climbing() -> bool:
	for slot in 49:
		if game.call("VineNodesForTest", slot) > 0:
			return true
	return false

func _frames(count: int) -> void:
	for frame in count:
		await process_frame

func _field_clear() -> bool:
	var corners: PackedVector2Array = game.call("FieldBoundaryForCapture")
	var bounds := Rect2(corners[0], Vector2.ZERO)
	for corner in corners:
		bounds = bounds.expand(corner)
	bounds = bounds.grow(18) # include the lettering at the edges
	if not root.get_visible_rect().encloses(bounds):
		return false
	for path in ["Seeds", "Shovel", "Shop", "LampControls", "JournalTab", "Score", "Pause", "Speed", "Restart", "SeedPicker", "ShopRow"]:
		var control := hud.get_node(path) as Control
		if control.is_visible_in_tree() and bounds.intersects(control.get_global_rect()):
			push_error("Field overlaps " + path)
			return false
	return true

func _shot(stem: String, ready: bool) -> void:
	if ready and _field_clear():
		var old_hours := hud.get_node("Clock/OldHours") as Label
		while old_hours.visible:
			await process_frame
		await RenderingServer.frame_post_draw
		if root.get_texture().get_image().save_png(DIRECTORY.path_join(stem + ".png")) == OK:
			saved += 1
			return
	failures += 1
	push_error("Capture failed at " + stem)
