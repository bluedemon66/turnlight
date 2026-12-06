extends SceneTree

## 帧动画（12-06，Codex 画的发芽、开花成母体、三色堇换型）在植物陈列场景里的截图。带窗口运行：
##   godot --path . -s res://tests/capture_frames.gd
## 输出到 res://docs/ui-mockup/frames-1206/：每段动作按 0.1 秒一张。
const DIRECTORY := "res://docs/ui-mockup/frames-1206"
var gallery: Node
var saved := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY))
	change_scene_to_file("res://scenes/PlantGallery.tscn")
	await scene_changed
	gallery = current_scene
	gallery.call("SetGuides", false)
	for i in 3:
		await process_frame
	for step in [["sprout", 0, 1], ["bloom", 2, 3]]:
		gallery.call("SetAll", step[1], false)
		for i in 3:
			await process_frame
		gallery.call("SetAll", step[2], true)
		await _burst(step[0])
	for turn in 3:
		gallery.call("TurnPansies")
		await _burst("turn%d" % turn)
	print("frames capture: %d PNG" % saved)
	quit(0)

func _burst(stem: String) -> void:
	var start := Time.get_ticks_msec()
	for i in 9:
		while Time.get_ticks_msec() - start < i * 100:
			await process_frame
		await RenderingServer.frame_post_draw
		if root.get_texture().get_image().save_png(DIRECTORY.path_join("%s-%d.png" % [stem, i])) == OK:
			saved += 1
	await create_timer(0.8).timeout
