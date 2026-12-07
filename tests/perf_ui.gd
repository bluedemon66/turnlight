extends SceneTree

## 最终版（12-07）：设置和图鉴界面的帧率，用来比 UI 质感开和关。带窗口跑（不要 --fixed-fps）：
##   UI_FINISH=1 godot --path . -s res://tests/perf_ui.gd -- medium
##   UI_FINISH=0 godot --path . -s res://tests/perf_ui.gd -- medium
## 标题上开设置量 3 次；第 6 天打开图鉴一条量 3 次。不读写 user://。
var game: Node
const SECONDS := 2.5

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var quality := "medium"
	for a in OS.get_cmdline_user_args():
		if a in ["high", "medium", "low"]: quality = a
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	Engine.max_fps = 0
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	game.call("SetQualityForTest", quality)
	game.call("SetAutoQualityForTest", false)
	var finish := OS.get_environment("UI_FINISH")
	game.call("ShowTitleForTest")
	await _wait(1.5)
	game.call("OpenSettingsForTest")
	await _wait(0.8)
	for i in 3:
		print("PERFUI finish=%s 设置 %.1f fps" % [finish, await _measure()])
	game.call("PressEscapeForTest")
	game.call("JumpToDayForTest", 6)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	game.call("OpenCodexForTest", "sun")
	await _wait(1.0)
	for i in 3:
		print("PERFUI finish=%s 图鉴 %.1f fps" % [finish, await _measure()])
	quit(0)

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame

func _measure() -> float:
	for i in 10:
		await process_frame
	var start := Time.get_ticks_usec()
	var frames := 0
	while Time.get_ticks_usec() - start < SECONDS * 1000000.0:
		await process_frame
		frames += 1
	return frames / ((Time.get_ticks_usec() - start) / 1000000.0)
