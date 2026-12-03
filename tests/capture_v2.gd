extends SceneTree

## Screenshots of the 2.0 fixes (needs a window): set ONE_BEAM_V2_CAPTURE to a folder.
## 1 day 6 with reserved markers and a hover card held on its harvest button, 2 the shop row,
## 3 a diagonal 4-cell beam, 4 day 9 looking up at the lamp.

var game: Node
var hud: Control
var dir: String


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	dir = OS.get_environment("ONE_BEAM_V2_CAPTURE")
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")

	# 1. Day 6: reserved cells; hover a mother and walk to its harvest button.
	game.call("JumpToDayForTest", 6)
	await _frames(3)
	var mother := 10
	var from: Vector2 = game.call("CellScreen", mother)
	_mouse(from)
	await _wait(.3)
	var card: Control = hud.get_node_or_null("Cards/Card%d" % mother)
	if card != null:
		var to: Vector2 = (card.find_child("Harvest", true, false) as Control).get_global_rect().get_center()
		for k in range(1, 9):
			_mouse(from.lerp(to, k / 8.0))
			await _frames(2)
	await _wait(.3)
	await _shot("v2-1-reserved-and-card.png")

	# 2. The shop row.
	_mouse(Vector2(640, 700))
	await _wait(.8)
	game.call("SetPointsForTest", 5)
	await _frames(2)
	_click(hud.get_node("Shop").get_global_rect().get_center())
	await _wait(.3)
	await _shot("v2-2-shop.png")
	_click(hud.get_node("Shop").get_global_rect().get_center())

	# 3. Day 5, a south-east beam of 4 cells from A1.
	game.call("JumpToDayForTest", 5)
	await _frames(3)
	_key(KEY_E)
	await _wait(.6)
	await _shot("v2-3-diagonal-beam.png")

	# 4. Day 9 won by breaking the last pane: the camera looks up.
	var bot: Node = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	game.call("JumpToDayForTest", 9)
	await _frames(2)
	bot.call("Begin")
	bot.call("Play", game, 300.0)
	await _wait(2.2)
	await _shot("v2-4-day9-look-up.png")
	print("PASS capture v2")
	quit(0)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _wait(s: float) -> void:
	await create_timer(s).timeout


func _shot(name: String) -> void:
	if dir.is_empty():
		return
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(dir.path_join(name))


func _mouse(p: Vector2) -> void:
	var m := InputEventMouseMotion.new()
	m.position = p
	m.global_position = p
	root.push_input(m, true)


func _click(p: Vector2) -> void:
	for down in [true, false]:
		var e := InputEventMouseButton.new()
		e.position = p
		e.global_position = p
		e.button_index = MOUSE_BUTTON_LEFT
		e.pressed = down
		root.push_input(e, true)


func _key(code: Key) -> void:
	for down in [true, false]:
		var e := InputEventKey.new()
		e.physical_keycode = code
		e.pressed = down
		root.push_input(e, true)
