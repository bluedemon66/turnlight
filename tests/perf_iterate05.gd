extends SceneTree

## 迭代 5 的帧率：在 perf_iterate04 的基础上，把每帧拆成三段（带窗口跑，不要 --fixed-fps）：
##   处理 = 本帧开始到 RenderingServer.frame_pre_draw（_Process、_Draw 回调、延迟调用都在这里）
##   渲染 = frame_pre_draw 到 frame_post_draw（渲染器在主线程上提交命令，等显卡也算在这里）
##   其余 = frame_post_draw 到下一帧开始（交换缓冲、输入、物理）
## 另外打出画布的 draw call 和图元数。
##   godot --path . -s res://tests/perf_iterate05.gd                 # 三天总帧率 + 第 12 天逐项关
##   godot --path . -s res://tests/perf_iterate05.gd -- quick        # 只量三天的总帧率
##   godot --path . -s res://tests/perf_iterate05.gd -- quick high   # 指定画质档位
## 环境变量：PERF_DAYS=2,6,12；PERF_ONLY=项目名,项目名；PERF_DETAIL_DAY=逐项关的那一天（默认 12）；ONEBEAM_PERF=1 时打 C# 分段计时。
## 参数 3d：场地 2D 层关着逐项关 3D；post：比较后期的几种写法（读屏幕 / 不读）。
var game: Node
var bot: Node
var view: Node
var overlay: Node
var quick := false
var quality := ""
const SECONDS := 2.5

var _t0 := 0
var _pre := 0
var _post := 0
var _acc := [0.0, 0.0, 0.0]
var _n := 0
var _counting := false

func _initialize() -> void:
	RenderingServer.frame_pre_draw.connect(func(): _pre = Time.get_ticks_usec())
	RenderingServer.frame_post_draw.connect(func(): _post = Time.get_ticks_usec())
	_run.call_deferred()

func _process(_delta: float) -> bool:
	var now := Time.get_ticks_usec()
	if _counting and _t0 > 0 and _pre > _t0 and _post >= _pre:
		_acc[0] += (_pre - _t0) / 1000.0
		_acc[1] += (_post - _pre) / 1000.0
		_acc[2] += (now - _post) / 1000.0
		_n += 1
	_t0 = now
	return false

func _run() -> void:
	for a in OS.get_cmdline_user_args():
		if a == "quick": quick = true
		elif a in ["high", "medium", "low"]: quality = a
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
	if game.has_method("SetAutoQualityForTest"):
		game.call("SetAutoQualityForTest", false)
	print("window ", DisplayServer.window_get_size(), " renderer ", RenderingServer.get_video_adapter_name(), " quality ", quality)
	var days := [2, 6, 12]
	if OS.get_environment("PERF_DAYS") != "":
		days = Array(OS.get_environment("PERF_DAYS").split(",")).map(func(x): return int(x))
	for day in days:
		await _setup(day)
		await _measure(day, "全部")
		await _measure(day, "全部(再量)")
		if day >= 7 and not "3d" in OS.get_cmdline_user_args() and not "post" in OS.get_cmdline_user_args():
			# 第 7 天起读开局后停在「点开始」；再按开始让时间走起来（藤在爬、植物在长）量一次。
			game.get_node("Hud/Root/Pause").pressed.emit()
			var until := Time.get_ticks_msec() + 3000
			while Time.get_ticks_msec() < until:
				await process_frame
			await _measure(day, "开着跑")
		var detail_day := int(OS.get_environment("PERF_DETAIL_DAY")) if OS.get_environment("PERF_DETAIL_DAY") != "" else 12
		if quick or day != detail_day:
			continue
		if "post" in OS.get_cmdline_user_args():
			# 后期：读屏幕（chamber_post，触发一次整屏拷贝）和不读屏幕的几种写法比较。
			var post: ColorRect = overlay.get_node("Post")
			var keep: Material = post.material
			for v in [["post读屏", "res://shaders/chamber_post.gdshader"], ["post_lite", "res://shaders/chamber_post_lite.gdshader"],
					["post_grade", "res://shaders/chamber_post_grade.gdshader"], ["空读屏", "READ"], ["无后期", ""]]:
				if v[1] == "":
					post.visible = false
				elif v[1] == "READ":
					var sh := Shader.new()
					sh.code = "shader_type canvas_item; uniform sampler2D s : hint_screen_texture; void fragment(){ COLOR = texture(s, SCREEN_UV); }"
					var m0 := ShaderMaterial.new()
					m0.shader = sh
					post.material = m0
				elif ResourceLoader.exists(v[1]):
					var m := ShaderMaterial.new()
					m.shader = load(v[1])
					post.material = m
				else:
					continue
				await _measure(day, v[0])
				post.visible = true
			post.material = keep
			continue
		if "3d" in OS.get_cmdline_user_args():
			# 场地 2D 层关着，只看 3D 各部分（这时显卡是瓶颈，省下的毫秒就是显卡的）。
			overlay.visible = false
			await _measure(day, "只有3D")
			for dv in [[1, "地面无骨架影"], [2, "地面无远雾"], [3, "地面无迷雾"], [4, "地面无石土"], [5, "地面常数"]]:
				if OS.get_environment("PERF_DBG") == "": break
				await _toggle(day, dv[1], func(on):
					var mesh: Mesh = view.get_node("Floor").mesh
					for si in mesh.get_surface_count(): mesh.surface_get_material(si).set_shader_parameter("dbg", 0 if on else dv[0]))
			await _toggle(day, "关光柱体积", func(on): view.get_node("BeamVolume").visible = on)
			await _toggle(day, "关地面", func(on): view.get_node("Floor").visible = on)
			await _toggle(day, "关泛光", func(on):
				var env: Environment = view.find_children("*", "WorldEnvironment", true, false)[0].environment
				env.glow_enabled = on)
			await _toggle(day, "关浮尘", func(on):
				for p in view.find_children("*", "CPUParticles3D", true, false): p.visible = on)
			await _toggle(day, "关玻璃骨架", func(on):
				for nm in ["Glass", "Struts", "GlassGlow", "BaseRing"]:
					if view.has_node(nm): view.get_node(nm).visible = on)
			await _toggle(day, "3D 0.5", func(on): root.scaling_3d_scale = 1.0 if on else 0.5)
			for c in view.get_children():
				if c is VisualInstance3D: print("  3D: ", c.name, " ", c.get_class())
			overlay.visible = true
			continue
		await _toggle(day, "关后期", func(on): overlay.get_node("Post").visible = on)
		await _toggle(day, "关植物影子", func(on): overlay.get_node("Shadows").visible = on)
		await _toggle(day, "关接触阴影", func(on): overlay.get_node("Contact").visible = on)
		await _toggle(day, "关状态条", func(on): overlay.get_node("Bars").visible = on)
		await _toggle(day, "关光晕层", func(on): overlay.get_node("Glow").visible = on)
		await _toggle(day, "关竹藤", func(on):
			for r in overlay.find_children("Rig", "", true, false):
				r.visible = on
				r.process_mode = Node.PROCESS_MODE_INHERIT if on else Node.PROCESS_MODE_DISABLED)
		await _toggle(day, "关全部植物", func(on): overlay.get_node("Plants").visible = on)
		await _toggle(day, "关场地层2D", func(on): overlay.visible = on)
		await _toggle(day, "关界面HUD", func(on): game.get_node("Hud").visible = on)
		await _toggle(day, "关整个3D", func(on):
			for c in view.get_children():
				if c is VisualInstance3D: c.visible = on)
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
	_acc = [0.0, 0.0, 0.0]
	_n = 0
	_counting = true
	var start := Time.get_ticks_usec()
	var frames := 0
	var calls := 0.0
	var prims := 0.0
	while Time.get_ticks_usec() - start < SECONDS * 1000000.0:
		await process_frame
		frames += 1
		calls += Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)
		prims += Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME)
	_counting = false
	var secs := (Time.get_ticks_usec() - start) / 1000000.0
	var n: float = max(_n, 1)
	var report: String = game.call("PerfReportForTest") if game.has_method("PerfReportForTest") else ""
	print("PERF d%02d %-10s %6.1f fps %6.1f ms/帧 | 处理 %5.1f 渲染 %5.1f 其余 %5.1f | draw calls %4d 图元 %6d" % [day, label, frames / secs, secs * 1000.0 / frames, _acc[0] / n, _acc[1] / n, _acc[2] / n, int(calls / frames), int(prims / frames)])
	if label in ["全部", "开着跑"] and report != "":
		print(report)
