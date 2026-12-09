extends SceneTree

## 迭代 4 的帧率：第 2 天（3×3）、第 6 天（5×5）、第 12 天（7×7 满场）默认镜头下量帧率，再逐项关掉东西看谁是大头。
## 带窗口跑，不要 --fixed-fps：
##   godot --path . -s res://tests/perf_iterate04.gd                 # 全部
##   godot --path . -s res://tests/perf_iterate04.gd -- quick         # 只量三天的总帧率（不逐项关）
##   godot --path . -s res://tests/perf_iterate04.gd -- quick low     # 指定画质档位（high / medium / low，默认按配置）
## 输出一行一项：天、项目、帧/秒、每帧毫秒、脚本毫秒（_Process）。
var game: Node
var bot: Node
var view: Node
var overlay: Node
var quick := false
var quality := ""
const SECONDS := 2.5

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	for a in OS.get_cmdline_user_args():
		if a == "quick": quick = true
		elif a in ["high", "medium", "low", "auto"]: quality = a
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	Engine.max_fps = 0
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	view = game.find_child("Chamber", true, false)
	overlay = game.find_child("Overlay", true, false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	if quality != "" and game.has_method("SetQualityForTest"):
		game.call("SetQualityForTest", quality)
	print("window ", DisplayServer.window_get_size(), " renderer ", RenderingServer.get_video_adapter_name())
	RenderingServer.viewport_set_measure_render_time(root.get_viewport_rid(), true)
	var days := [2, 6, 12]
	if OS.get_environment("PERF_DAYS") != "":
		days = Array(OS.get_environment("PERF_DAYS").split(",")).map(func(x): return int(x))
	for day in days:
		await _setup(day)
		await _measure(day, "全部")
		await _measure(day, "全部(再量)")
		if quick:
			continue
		await _toggle(day, "关后期", func(on): overlay.get_node("Post").visible = on)
		await _toggle(day, "后期去材质", func(on):
			var post: ColorRect = overlay.get_node("Post")
			if on:
				post.material = post.get_meta("m")
				post.color = Color.WHITE
			else:
				post.set_meta("m", post.material)
				post.material = null
				post.color = Color(1, 1, 1, 0))
		for variant in [["后期空乘", "shader_type canvas_item; render_mode blend_mul; void fragment(){ COLOR = vec4(1.0); }"],
				["后期UV无TIME", "shader_type canvas_item; render_mode blend_mul; void fragment(){ vec2 c = UV - 0.5; COLOR = vec4(vec3(1.0 - 0.45 * smoothstep(0.22, 0.7, dot(c, c) * 1.35)), 1.0); }"],
				["后期有uniform", "shader_type canvas_item; render_mode blend_mul; uniform float live = 0.0; void fragment(){ vec2 c = SCREEN_UV - 0.5; COLOR = vec4(vec3(1.0 - 0.45 * live - 0.45 * smoothstep(0.22, 0.7, dot(c, c) * 1.35)), 1.0); }"],
				["后期文件lite", "FILE"],
				["后期SCREENUV", "shader_type canvas_item; render_mode blend_mul; void fragment(){ vec2 c = SCREEN_UV - 0.5; COLOR = vec4(vec3(1.0 - 0.45 * smoothstep(0.22, 0.7, dot(c, c) * 1.35)), 1.0); }"]]:
			await _toggle(day, variant[0], func(on):
				var post: ColorRect = overlay.get_node("Post")
				if on:
					post.material = post.get_meta("m")
				else:
					post.set_meta("m", post.material)
					var sh: Shader
					if variant[1] == "FILE":
						sh = load("res://shaders/chamber_post_lite.gdshader")
					else:
						sh = Shader.new()
						sh.code = variant[1]
					var m := ShaderMaterial.new()
					m.shader = sh
					post.material = m)
		await _toggle(day, "后期缩小", func(on):
			var post: ColorRect = overlay.get_node("Post")
			if on:
				post.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
			else:
				post.set_anchors_preset(Control.PRESET_TOP_LEFT)
				post.size = Vector2(20, 20))
		await _toggle(day, "关光柱体积", func(on): view.get_node("BeamVolume").visible = on)
		await _toggle(day, "关浮尘", func(on):
			for p in view.find_children("*", "CPUParticles3D", true, false): p.visible = on)
		await _toggle(day, "关泛光", func(on):
			var env: Environment = view.find_children("*", "WorldEnvironment", true, false)[0].environment
			env.glow_enabled = on)
		await _toggle(day, "关地面", func(on): view.get_node("Floor").visible = on)
		await _toggle(day, "关玻璃+骨架", func(on):
			for n in ["Glass", "Struts", "GlassGlow", "BaseRing"]:
				if view.has_node(n): view.get_node(n).visible = on)
		await _toggle(day, "关整个3D", func(on):
			for c in view.get_children():
				if c is VisualInstance3D: c.visible = on)
		await _toggle(day, "关植物影子", func(on): overlay.get_node("Shadows").visible = on)
		await _toggle(day, "关接触阴影", func(on): overlay.get_node("Contact").visible = on)
		await _toggle(day, "关状态条", func(on): overlay.get_node("Bars").visible = on)
		await _toggle(day, "关植物光晕层", func(on): overlay.get_node("Glow").visible = on)
		await _toggle(day, "关竹藤", func(on):
			for r in overlay.find_children("Rig", "", true, false):
				r.visible = on
				r.process_mode = Node.PROCESS_MODE_INHERIT if on else Node.PROCESS_MODE_DISABLED)
		await _toggle(day, "关全部植物", func(on): overlay.get_node("Plants").visible = on)
		await _toggle(day, "3D半分辨率", func(on): root.scaling_3d_scale = 1.0 if on else 0.5)
		await _toggle(day, "3D 0.75", func(on): root.scaling_3d_scale = 1.0 if on else 0.75)
		await _toggle(day, "关场地层2D", func(on): overlay.visible = on)
		await _toggle(day, "关界面HUD", func(on): game.get_node("Hud").visible = on)
		await _toggle(day, "关3D+2D", func(on):
			overlay.visible = on
			game.get_node("Hud").visible = on
			for c in view.get_children():
				if c is VisualInstance3D: c.visible = on)
	quit(0)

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
	# The camera pulls back to the whole field over ~1.4 s.
	var until := Time.get_ticks_msec() + 2500
	while Time.get_ticks_msec() < until:
		await process_frame

func _toggle(day: int, label: String, set_on: Callable) -> void:
	if OS.get_environment("PERF_ONLY") != "" and not label in OS.get_environment("PERF_ONLY").split(","):
		return
	set_on.call(false)
	await _measure(day, label)
	set_on.call(true)

func _measure(day: int, label: String) -> void:
	for i in 10:
		await process_frame
	if game.has_method("PerfResetForTest"): game.call("PerfResetForTest")
	var start := Time.get_ticks_usec()
	var frames := 0
	var script_ms := 0.0
	var gpu_ms := 0.0
	var cpu_ms := 0.0
	while Time.get_ticks_usec() - start < SECONDS * 1000000.0:
		await process_frame
		frames += 1
		script_ms += Performance.get_monitor(Performance.TIME_PROCESS) * 1000.0
		gpu_ms += RenderingServer.viewport_get_measured_render_time_gpu(root.get_viewport_rid())
		cpu_ms += RenderingServer.viewport_get_measured_render_time_cpu(root.get_viewport_rid())
	var secs := (Time.get_ticks_usec() - start) / 1000000.0
	var calls := RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_DRAW_CALLS_IN_FRAME)
	var objs := RenderingServer.get_rendering_info(RenderingServer.RENDERING_INFO_TOTAL_OBJECTS_IN_FRAME)
	var report: String = game.call("PerfReportForTest") if game.has_method("PerfReportForTest") else ""
	print("PERF d%02d %-10s %6.1f fps  %6.1f ms/帧  process %5.1f ms  渲染CPU %5.1f  GPU %5.1f  draw calls %d  3D物体 %d" % [day, label, frames / secs, secs * 1000.0 / frames, script_ms / frames, cpu_ms / frames, gpu_ms / frames, calls, objs])
	if label == "全部" and report != "":
		print(report)
