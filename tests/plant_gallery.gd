extends SceneTree

## Every species from art/plants in the preview scene: each state at rest, then the growth and
## wilting motions caught part way, then death. Set ONE_BEAM_GALLERY_CAPTURE to a folder to save
## PNGs (needs a window, not --headless).

var capture_dir: String
var gallery: Node


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	capture_dir = OS.get_environment("ONE_BEAM_GALLERY_CAPTURE")
	if not _check(change_scene_to_file("res://scenes/PlantGallery.tscn") == OK, "open the gallery"):
		return
	await scene_changed
	await _frames(3)
	gallery = current_scene
	if not _check(gallery.get("Count") == 14, "all 14 species are shown"):
		return
	var names := ["0-seed", "1-seedling", "2-normal", "3-mother", "4-wilted", "5-remains"]
	for state in 6:
		gallery.call("SetAll", state, false)
		await _frames(2)
		await _capture("gallery-%s.png" % names[state])
	gallery.call("SetAll", 1, false)
	await _frames(2)
	gallery.call("SetAll", 2, true)
	await create_timer(0.22).timeout
	await _capture("motion-grow.png")
	await create_timer(0.6).timeout
	gallery.call("SetAll", 4, true)
	await create_timer(0.35).timeout
	await _capture("motion-wilt.png")
	await create_timer(0.6).timeout
	gallery.call("SetAll", 5, true)
	await create_timer(0.3).timeout
	await _capture("motion-settle.png")
	await create_timer(0.5).timeout
	print("PASS plant gallery")
	quit(0)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _capture(file: String) -> void:
	if capture_dir.is_empty():
		return
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(capture_dir.path_join(file))


func _check(ok: bool, what: String) -> bool:
	if not ok:
		push_error("FAIL: " + what)
		quit(1)
	return ok
