extends SceneTree

## The field drawn as other species (debug switch, F3 in a debug build): plants in every stage
## and a remains, redrawn as each species. Set ONE_BEAM_SPECIES_CAPTURE to save PNGs (needs a window).

var game: Node


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	var dir := OS.get_environment("ONE_BEAM_SPECIES_CAPTURE")
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	game.call("JumpToDayForTest", 5)
	# seed, seedling, normal, mother, wilted normal; remains on C3
	for p in [[0, 0, 0.0, 0.0, false, 0], [1, 1, 3.0, 0.0, false, 0], [2, 2, 10.0, 0.0, false, 0], [6, 3, 5.0, 0.0, false, 0], [7, 2, 10.0, 70.0, true, 0]]:
		game.call("SetPlantForTest", p[0], p[1], p[2], p[3], p[4], p[5])
	game.call("SetRemainsForTest", 12, 2)
	for id in ["lantern", "sunbloom", "bamboo", "fern"]:
		game.call("SetSpeciesForTest", id)
		await create_timer(0.8).timeout
		if not dir.is_empty():
			await RenderingServer.frame_post_draw
			root.get_texture().get_image().save_png(dir.path_join("field-%s.png" % id))
	print("PASS field species")
	quit(0)


func _frames(n: int) -> void:
	for i in n:
		await process_frame
