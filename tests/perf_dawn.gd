extends SceneTree

## 温室清晨做深（12-07）：同一个场面里 default、dawn、dawn-old（做深之前的 dawn）轮流量帧率，各量 3 轮。
## 带窗口跑（不要 --fixed-fps）：
##   godot --path . -s res://tests/perf_dawn.gd -- medium
## 环境变量 PERF_DAYS=9,12（默认 12）。不再拍图（dawn2_dNN-<方案>.png 是上一版拍的）。
## 不读写 user://。
var game: Node
var bot: Node
var quality := "medium"
const SECONDS := 2.5
const ROUNDS := 3
const LOOKS := ["default", "dawn", "dawn-old"]
var directory := "res://docs/ui-mockup/iterate/dawn/"

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	for a in OS.get_cmdline_user_args():
		if a in ["high", "medium", "low"]: quality = a
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	Engine.max_fps = 0
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	game.call("SetQualityForTest", quality)
	game.call("SetAutoQualityForTest", false)
	print("window ", DisplayServer.window_get_size(), " renderer ", RenderingServer.get_video_adapter_name(), " quality ", quality)
	var days := [12]
	if OS.get_environment("PERF_DAYS") != "":
		days = Array(OS.get_environment("PERF_DAYS").split(",")).map(func(x): return int(x))
	for day in days:
		await _setup(day)
		var sums := {"default": 0.0, "dawn": 0.0, "dawn-old": 0.0}
		for round in ROUNDS:
			for look in LOOKS:
				_set_look(look)
				var fps: float = await _measure()
				sums[look] += fps
				print("PERF d%02d 第%d轮 %-8s %6.1f fps" % [day, round + 1, look, fps])
		print("PERF d%02d 平均 default %.1f fps，dawn %.1f fps，dawn-old %.1f fps" % [day, sums["default"] / ROUNDS, sums["dawn"] / ROUNDS, sums["dawn-old"] / ROUNDS])
	game.call("SetLookForTest", "default")
	quit(0)

## dawn-old：切到 dawn 后把玻璃的 sun_amount、地面两个材质的 dawn 设回 0，并藏起顶部暗色带（等于 12-07 做深之前的 dawn）。
func _set_look(look: String) -> void:
	game.call("SetLookForTest", "dawn" if look == "dawn-old" else look)
	if look != "dawn-old":
		return
	var view: Node = game.find_child("Chamber", true, false)
	(view.get_node("Glass") as MeshInstance3D).material_override.set_shader_parameter("sun_amount", 0.0)
	var mesh: Mesh = view.get_node("Floor").mesh
	for si in mesh.get_surface_count():
		mesh.surface_get_material(si).set_shader_parameter("dawn", 0.0)
	var veil := game.get_node_or_null("Hud/Root/DawnVeil") as CanvasItem
	if veil != null:
		veil.visible = false

func _setup(day: int) -> void:
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	if day < 7:
		game.get_node("Hud/Root/Pause").pressed.emit()
	bot.call("Begin")
	bot.call("Play", game, 40.0 if day == 12 else 20.0)
	await _wait(2.5)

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
