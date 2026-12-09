extends SceneTree
## godot --path . --fixed-fps 60 -s res://lookdev/capture.gd -- --name=v1
var out := "res://docs/ui-mockup/lookdev-1206"
var shot := "v1"

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--name="):
			shot = arg.substr(7)
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(out))
	var scene: Node = load("res://lookdev/lookdev.gd").new()
	root.add_child(scene)
	for i in 90:
		await process_frame
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	for i in 10:
		await process_frame
	var t0 := Time.get_ticks_usec()
	for i in 120:
		await process_frame
	print("FPS %.1f" % (120.0 / ((Time.get_ticks_usec() - t0) / 1e6)))
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path("%s/%s.png" % [out, shot]))
	quit()
