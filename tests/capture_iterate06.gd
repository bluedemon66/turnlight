extends SceneTree

## 迭代 6 的前后对比图（决策时的预览）。带窗口跑，加 --fixed-fps 60，最后跟 `-- before` 或 `-- after`。
## 图存到 docs/ui-mockup/iterate/06/<before|after>/。
var directory := "res://docs/ui-mockup/iterate/06/"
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

	# 搬家：第 9 天开局，拿起一株，指着一个空格；再指着另一株（交换）。
	await _jump(9)
	hud.get_node("Pause").pressed.emit()
	await _frames(4)
	game.call("SetPointsForTest", 12)
	await _frames(10)
	var cells: int = game.call("GridForTest") * game.call("GridForTest")
	var plant := -1
	var empty := -1
	var other := -1
	for slot in cells:
		var species: String = game.call("SpeciesAtForTest", slot)
		if species == "pansy" and plant < 0 and game.call("LightAtForTest", slot) != "None":
			plant = slot
	for slot in cells:
		var species: String = game.call("SpeciesAtForTest", slot)
		if plant < 0 and species != "" and species != "bamboo" and species != "sun":
			plant = slot
	for slot in cells:
		var species: String = game.call("SpeciesAtForTest", slot)
		if game.call("IsPitEmptyForTest", slot) and empty < 0 and game.call("MarkerCellForTest") != slot:
			empty = slot
		if species != "" and species != "bamboo" and slot != plant and other < 0 and game.call("LightAtForTest", slot) != game.call("LightAtForTest", plant):
			other = slot
	print("move: plant %d empty %d other %d" % [plant, empty, other])
	hud.get_node("Shovel").pressed.emit()
	game.call("PressPitForTest", plant)
	await _hover(empty)
	await _shot("d09-move-empty")
	await _hover(other)
	await _shot("d09-move-swap")
	var marker: int = game.call("MarkerCellForTest")
	if marker >= 0:
		await _hover(marker)
		await _shot("d09-move-marker")
	game.call("PressPitForTest", plant)   # put it down again

	# 送花苞：第 9 天开局，给阳光花两个花苞，点「送出花苞」，指着一株。
	await _jump(9)
	hud.get_node("Pause").pressed.emit()
	await _frames(4)
	cells = game.call("GridForTest") * game.call("GridForTest")
	var sun := -1
	var target := -1
	for slot in cells:
		if game.call("SpeciesAtForTest", slot) == "sun" and sun < 0:
			sun = slot
	for slot in cells:
		var species: String = game.call("SpeciesAtForTest", slot)
		if species == "pansy" and target < 0:
			target = slot
	# 一株蔫的，看「救回来」；鼠标指着它。
	game.call("SetPlantForTest", target, 2, 0.0, 70.0, true, 0)
	print("bud: sun %d target %d" % [sun, target])
	game.call("SetBudsForTest", sun, 2)
	game.call("SelectForTest", sun)
	await _frames(6)
	var bud := hud.find_child("Bud", true, false) as Button
	if bud != null:
		bud.pressed.emit()
	else:
		push_error("no bud button")
	await _frames(2)
	game.call("SelectForTest", -1)   # close the card, keep giving
	await _hover(target)
	await _shot("d09-bud")
	print("bud preview: ", game.call("PreviewTextForTest") if game.has_method("PreviewTextForTest") else "")

	# 播种：第 3 天开局，拿着种子指着一个空格。
	await _jump(3)
	await _frames(4)
	cells = game.call("GridForTest") * game.call("GridForTest")
	game.call("PickSeedsForTest", "pansy")
	var lit := -1
	for slot in cells:
		if game.call("IsPitEmptyForTest", slot) and game.call("LightAtForTest", slot) == "Normal":
			lit = slot
			break
	if lit < 0:
		for slot in cells:
			if game.call("IsPitEmptyForTest", slot):
				lit = slot
				break
	await _hover(lit)
	await _shot("d03-sow")

	# 播种到标记格：第 8 天开局，拿着三色堇指着标记格。
	await _jump(8)
	await _frames(4)
	game.call("SetSeedCountForTest", "pansy", 3)
	game.call("PickSeedsForTest", "pansy")
	marker = game.call("MarkerCellForTest")
	if marker >= 0 and game.call("IsPitEmptyForTest", marker):
		await _hover(marker)
		await _shot("d08-sow-marker")

	print("iterate06 capture: %d PNG, %d failures" % [saved, failures])
	quit(0 if failures == 0 else 1)

## Move the mouse over the middle of a pit (found by scanning the screen with the game's own picking).
func _hover(slot: int) -> void:
	var size := root.get_visible_rect().size
	var sum := Vector2.ZERO
	var count := 0
	for y in range(0, int(size.y), 6):
		for x in range(0, int(size.x), 6):
			if game.call("SlotAtScreenForTest", Vector2(x, y)) == slot:
				sum += Vector2(x, y)
				count += 1
	if count == 0:
		push_error("pit %d not on screen" % slot)
		return
	var motion := InputEventMouseMotion.new()
	motion.position = sum / count
	motion.global_position = motion.position
	root.push_input(motion)
	await _frames(6)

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
