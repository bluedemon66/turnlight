extends SceneTree

## 温室清晨做深（12-07）：同一个场面里 default、dawn（水珠 / 反光 / 落叶全开）、dawn-sky（只留天色和斜影）轮流量帧率，各量 5 轮取中位。
## 带窗口跑（不要 --fixed-fps）：
##   godot --path . -s res://tests/perf_dawn.gd -- medium
## 环境变量 PERF_DAYS=9,12（默认 12）。不再拍图（dawn2_dNN-<方案>.png 是上一版拍的）。
## 不读写 user://。
var game: Node
var bot: Node
var quality := "medium"
const SECONDS := 2.5
const ROUNDS := 5
const LOOKS := ["default", "dawn", "dawn-sky", "dawn-nodrops", "dawn-noglint", "dawn-noleaves"]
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
		var runs := {}
		for look in LOOKS: runs[look] = []
		for round in ROUNDS:
			for look in LOOKS:
				_set_look(look)
				var fps: float = await _measure()
				runs[look].append(fps)
				print("PERF d%02d 第%d轮 %-13s %6.1f fps" % [day, round + 1, look, fps])
		for look in LOOKS:
			runs[look].sort()
		print("PERF d%02d 中位 " % day, ", ".join(LOOKS.map(func(l): return "%s %.1f" % [l, runs[l][ROUNDS / 2]])))
	game.call("SetLookForTest", "default")
	quit(0)

## dawn-sky：dawn 只留天色和斜影——水珠、反光关掉，落叶藏起（顶栏暗带留着）。
func _set_look(look: String) -> void:
	game.call("SetLookForTest", "default" if look == "default" else "dawn")
	if look == "default" or look == "dawn":
		return
	var view: Node = game.find_child("Chamber", true, false)
	var glass: ShaderMaterial = (view.get_node("Glass") as MeshInstance3D).material_override
	if look in ["dawn-sky", "dawn-nodrops"]: glass.set_shader_parameter("drops", 0.0)
	if look in ["dawn-sky", "dawn-noglint"]: glass.set_shader_parameter("glint", 0.0)
	var leaves := game.get_node_or_null("Hud/Root/DawnLeaves") as CanvasItem
	if leaves != null and look in ["dawn-sky", "dawn-noleaves"]:
		leaves.visible = false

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
