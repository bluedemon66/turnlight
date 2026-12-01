extends SceneTree

## Windowed capture. Set ONE_BEAM_CYANO_CAPTURE to the destination folder.
var game: Node
var bot: Node
var dir: String
var failed := false


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	dir = OS.get_environment("ONE_BEAM_CYANO_CAPTURE")
	if dir.is_empty() or DirAccess.make_dir_recursive_absolute(dir) != OK:
		push_error("Set ONE_BEAM_CYANO_CAPTURE to a writable output folder.")
		quit(1)
		return
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	if not game.has_method("SetCyano"):
		push_error("The chamber C# script did not load.")
		quit(1)
		return
	var campaign_bot := load("res://tests/godot/CampaignBot.cs") as Script
	bot = campaign_bot.new()
	if not is_instance_valid(bot):
		push_error("The C# campaign bot did not load.")
		quit(1)
		return
	root.add_child(bot)
	await _look(true)

	for day in range(1, 11):
		await _jump(day)
		if day <= 2:
			bot.call("Begin")
			bot.call("Play", game, 0.05)
		game.call("AdvanceForTest", 10.0)
		await _wait(3.0)
		await _shot("cyano-d%02d-play.png" % day)

	await _jump(5)
	_day_five_details()
	await _wait(3.0)
	await _shot("cyano-d05-wilt-remains.png")
	await _jump(5)
	if await _seek_fog(1):
		await _shot("cyano-d05-fog-warning.png")
	if await _seek_fog(2):
		await _wait(1.5)
		await _shot("cyano-d05-fog-wash.png")

	await _story(6, 2, 2.0, "cyano-d06-waterline.png", 3, "cyano-d06-turn.png")
	await _story(10, 2, 1.65, "cyano-d10-bleach.png", 4, "cyano-d10-end.png")

	await _look(false)
	await _jump(5)
	_day_five_details()
	await _wait(3.0)
	await _shot("cyano-d05-camera.png")
	quit(1 if failed else 0)


func _look(on: bool) -> void:
	game.call("SetCyano", on)
	await _frames(4)
	game = current_scene


func _jump(day: int) -> void:
	game.call("JumpToDayForTest", day)
	await _frames(3)


func _day_five_details() -> void:
	game.call("SetPlantForTest", 13, 2, 5.0, 70.0, true, 0)
	game.call("SetRemainsForTest", 15, 2)
	game.call("AdvanceForTest", 11.0)


func _seek_fog(state: int) -> bool:
	for i in 400:
		if game.call("FogStateForTest") == state:
			await _frames(2)
			return true
		if game.call("StatusForTest") != "Playing":
			break
		game.call("AdvanceForTest", 0.5)
		await process_frame
	push_error("Day 5 did not reach fog state %d." % state)
	failed = true
	return false


func _story(day: int, middle: int, delay: float, middle_name: String, last: int, last_name: String) -> void:
	await _jump(day)
	bot.call("Begin")
	bot.call("Play", game, 400.0)
	await _frames(2)
	if game.call("StoryStepForTest") != 0:
		push_error("Day %d did not start its story." % day)
		failed = true
		return
	for i in range(middle):
		game.call("SkipStoryForTest")
	await _wait(delay)
	if game.call("StoryStepForTest") != middle:
		push_error("Day %d did not reach the requested middle story step." % day)
		failed = true
		return
	await _shot(middle_name)
	for i in range(last - middle):
		game.call("SkipStoryForTest")
	await _frames(2)
	await _shot(last_name)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _wait(s: float) -> void:
	await create_timer(s).timeout


func _shot(name: String) -> void:
	await RenderingServer.frame_post_draw
	var error := root.get_texture().get_image().save_png(dir.path_join(name))
	if error != OK:
		push_error("Could not save %s (%s)." % [name, error_string(error)])
		failed = true
