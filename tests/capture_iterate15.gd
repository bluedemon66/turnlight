extends SceneTree

## 迭代 15 的截图：第 1、4、7、12 天的日志（日志头在前、批注 / 日记在最后；放不下时再拍滚到底的一张），
## 第 12 天拿着菩提藤种子指着竹柱、指着普通窜天竹、点普通窜天竹后的提示。
## 带窗口跑：godot --path . -s res://tests/capture_iterate15.gd
## 图存到 docs/ui-mockup/iterate/15/。脚本跑的不读写 user://。
var directory := "res://docs/ui-mockup/iterate/15/"
var game: Node
var hud: Control
var bot: Node
var saved := 0
var failures := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)

	for day in [1, 4, 7, 12]:
		await _open(day)
		hud.get_node("JournalTab").pressed.emit()
		await _wait(0.6)
		await _shot("d%02d-journal" % day)
		var journal := hud.get_node("Journal")
		var log := journal.find_child("JournalText", true, false) as Label
		var scroll := journal.find_child("Scroll", true, false) as ScrollContainer
		var bar := scroll.get_v_scroll_bar()
		print("---- day %d journal ----\n%s" % [day, log.text])
		print("day %d: text height %.0f, scroll view %.0f, scroll max %.0f, text width %.0f / view %.0f" % [day, log.size.y, scroll.size.y, bar.max_value - bar.page, log.size.x, scroll.size.x])
		if bar.max_value - bar.page > 1:
			scroll.scroll_vertical = int(bar.max_value)
			await _wait(0.3)
			await _shot("d%02d-journal-bottom" % day)
		hud.get_node("JournalTab").pressed.emit()

	# 第 12 天：拿起菩提藤种子，指着竹柱（A7 = 42）、指着普通窜天竹（D1 = 3），再点 D1。
	await _open(12)
	var overlay := game.get_node("Field/Overlay")
	game.call("PickSeedsForTest", "bodhi")
	await _wait(0.3)
	for pair in [[42, "column"], [3, "bamboo"]]:
		await _hover(overlay, pair[0])
		await _wait(0.3)
		await _shot("d12-hover-%s" % pair[1])
	game.call("PressPitForTest", 3)
	await _wait(0.3)
	print("day 12 press D1: hint = %s, vine on D1 = %s" % [game.call("HintForTest"), game.call("IsPitEmptyForTest", 3)])
	await _shot("d12-press-bamboo")
	print("iterate15 capture: %d PNG, %d failures" % [saved, failures])
	quit(0 if failures == 0 else 1)

## Put the mouse over a pit: find a screen point the view maps to that slot, then move the mouse there.
func _hover(overlay: Node, slot: int) -> void:
	var size := root.get_visible_rect().size
	var found := Vector2(-1, -1)
	var y := 0.0
	while y < size.y and found.x < 0:
		var x := 0.0
		while x < size.x:
			if game.call("SlotAtScreenForTest", Vector2(x, y)) == slot:
				found = Vector2(x + 10, y + 10)
				break
			x += 12.0
		y += 12.0
	if found.x < 0:
		failures += 1
		push_error("no screen point for slot %d" % slot)
		return
	var motion := InputEventMouseMotion.new()
	motion.position = found
	motion.global_position = found
	Input.warp_mouse(found)
	root.push_input(motion)
	await process_frame
	print("hover slot %d at %s -> overlay hover %s" % [slot, found, overlay.get("Hover")])

func _open(day: int) -> void:
	Engine.time_scale = 1.0
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	await _wait(0.5)

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	var path := ProjectSettings.globalize_path(directory.path_join(stem + ".png"))
	if root.get_texture().get_image().save_png(path) == OK:
		saved += 1
		print("saved ", stem)
	else:
		failures += 1
		push_error("Capture failed at " + stem)
