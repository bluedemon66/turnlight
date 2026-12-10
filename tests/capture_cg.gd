extends SceneTree

## 12-08 三段 CG 的实测和截图（ChamberGame.Cutscenes.cs、CutscenePlayer.cs）。带窗口跑（不要 --headless、不要 --fixed-fps）：
##   godot --path . -s res://tests/capture_cg.gd
## 依次：CG1（跳天进第 6 天，按键跳过，另拍 1920×1080 / 1024×768 窗口）、CG3（机器人玩第 8 天破第一块玻璃，自然播完，
## 回到游戏到点结算；再重来破一次）、CG4（第 12 天结尾，量帧率和画面在不在动，按键跳过）。每项打印 「CG: 过/不过 …」。
## 图存到 docs/ui-mockup/iterate/final2/CG/（总览图由 docs 里的说明另拼）。开着引导（EnableGuideForTest，不写盘）。
var directory := "res://docs/ui-mockup/iterate/final2/CG/"
var game: Node
var hud: Control
var bot: Node
var cut: Node
var video: VideoStreamPlayer
var failures := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	cut = game.get_node("Cutscene")
	video = cut.find_child("Video", true, false) as VideoStreamPlayer
	game.call("SetAutoQualityForTest", false)
	game.call("EnableGuideForTest")   # hints and codex cards as in normal play (nothing is saved)
	game.call("SetCutscenesForTest", true)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	DisplayServer.window_set_size(Vector2i(1280, 720))
	await _wait(0.5)
	await _cg1()
	await _cg3()
	await _cg4()
	print("CG: 结束，不过 %d 项" % failures)
	quit(1 if failures > 0 else 0)

# ---- CG1 -------------------------------------------------------------------------------------------

func _cg1() -> void:
	game.call("JumpToDayForTest", 6)
	await process_frame
	_check(game.call("CutsceneForTest") == "res://art/cg/cg1.ogv", "CG1 跳天进第 6 天就开播")
	hud.get_node("Pause").pressed.emit()   # 「开始」 under the CG: time must still stand
	await _wait(2.0)
	var pos_a := video.stream_position
	await _shot("cg1-a-2秒")
	_check(cut.get_node("Root").visible and video.is_playing() and pos_a > 0.5, "CG1 播放层可见、在播（%.2f 秒）" % pos_a)
	_check(not hud.get_node("Opening").visible, "CG1 播放时开局那行字没出")
	_check(not hud.find_child("FirstHint", true, false).visible, "CG1 播放时首次提示没出")
	_check(game.call("ElapsedSeconds") == 0.0, "CG1 播放时游戏时间没走（%.2f）" % game.call("ElapsedSeconds"))
	_check(_score_db() < -60, "CG1 播放时配乐总线压下去（Score %.1f dB）" % _score_db())
	var peak := await _peak(1.0)
	print("CG: CG1 Music 总线峰值 %.1f dB" % peak)
	await _wait_video(15.0)
	_check(video.stream_position > pos_a + 10, "CG1 画面时间在走（%.2f 秒）" % video.stream_position)
	await _shot("cg1-b-15秒")
	for size in [Vector2i(1920, 1080), Vector2i(1024, 768)]:
		DisplayServer.window_set_size(size)
		await _wait(0.8)
		var got := DisplayServer.window_get_size()
		print("CG: 窗口要 %s，实际 %s" % [size, got])
		await _shot("cg1-窗口-%dx%d" % [got.x, got.y])
	DisplayServer.window_set_size(Vector2i(1280, 720))
	await _wait(0.8)
	await _press()
	await _wait(0.3)
	var hint := cut.find_child("SkipHint", true, false) as Label
	_check(hint.visible and game.call("CutscenePlayingForTest"), "CG1 按一次：出「%s」、没跳过" % hint.text)
	await _shot("cg1-c-长按E跳过")
	await _wait(2.4)
	_check(not hint.visible and game.call("CutscenePlayingForTest"), "CG1 提示约 2 秒后消失、仍在播")
	# 12-09（Xingtong 8）：连按不跳过，按住 E 约 1 秒才跳过；按住不到 1 秒松开不跳过。
	await _press()
	await _wait(0.3)
	await _press()
	await _wait(0.2)
	_check(game.call("CutscenePlayingForTest"), "CG1 连按两次不跳过")
	await _hold_e(0.5)
	_check(game.call("CutscenePlayingForTest"), "CG1 按住 E 半秒松开不跳过")
	await _hold_e(1.3)
	_check(not game.call("CutscenePlayingForTest") and not cut.get_node("Root").visible, "CG1 按住 E 约 1 秒跳过")
	await _wait(1.5)
	_check(_score_db() > -1, "CG1 播完配乐总线回来（Score %.1f dB）" % _score_db())
	_check(hud.get_node("Opening").visible, "CG1 播完开局那行字出来（%s）" % hud.get_node("Opening").text)
	_check(game.call("ElapsedSeconds") > 0.5, "CG1 播完时间开始走（%.2f）" % game.call("ElapsedSeconds"))
	await _shot("cg1-d-跳过后")
	hud.get_node("Restart").pressed.emit()
	await _wait(0.5)
	_check(not game.call("CutscenePlayingForTest"), "CG1 同一天重来不再播")

# ---- CG3 -------------------------------------------------------------------------------------------
# 12-08 破顶后继续到当天结束：机器人玩第 8 天 → 破第一块玻璃 → 破顶演出 → CG3（当场，时间停住）→ 回到游戏接着走 → 到点结算。

func _cg3() -> void:
	await _open(8)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	var until := Time.get_ticks_msec() + 30000
	while Time.get_ticks_msec() < until and not game.call("PaneBrokenForTest", 1) and game.call("StatusForTest") == "Playing":
		bot.call("Play", game, 0.5)
		await process_frame
	var broke_at: float = game.call("ElapsedSeconds")
	_check(game.call("PaneBrokenForTest", 1) and game.call("StatusForTest") == "Playing", "CG3 机器人破了第一块玻璃（%.1f 秒），当天没结束" % broke_at)
	var saw_show := false
	var early := false
	until = Time.get_ticks_msec() + 15000
	var break_ms := Time.get_ticks_msec()
	while Time.get_ticks_msec() < until and not game.call("CutscenePlayingForTest"):
		saw_show = saw_show or game.call("SeedShowRunningForTest")
		await process_frame
	_check(game.call("CutsceneForTest") == "res://art/cg/cg3.ogv", "CG3 破顶后 %.1f 秒开播（破顶演出%s）" % [(Time.get_ticks_msec() - break_ms) / 1000.0, "看到了，已结束" if saw_show else "没看到"])
	var held_at: float = game.call("ElapsedSeconds")
	var started_ms := Time.get_ticks_msec()
	var shots := 0
	var starts := 1
	var result_shown := false
	var time_moved := false
	until = Time.get_ticks_msec() + 45000
	while Time.get_ticks_msec() < until and game.call("CutscenePlayingForTest"):
		await process_frame
		result_shown = result_shown or hud.get_node("Result").visible
		time_moved = time_moved or absf(game.call("ElapsedSeconds") - held_at) > 0.001
		if shots == 0 and Time.get_ticks_msec() - started_ms > 3000:
			shots += 1
			await _shot("cg3-a-3秒")
		if shots == 1 and Time.get_ticks_msec() - started_ms > 15000:   # 12-09: CG3 is 18.6 s now (was 30)
			shots += 1
			await _shot("cg3-b-15秒")
	print("CG: CG3 自然播完，用时 %.1f 秒" % ((Time.get_ticks_msec() - started_ms) / 1000.0))
	_check(not time_moved and not result_shown, "CG3 播放时游戏时间停在 %.2f 秒、没有结算卡" % held_at)
	_check(game.call("StatusForTest") == "Playing" and absf(game.call("ElapsedSeconds") - held_at) < 0.2, "CG3 播完回到游戏，时间从 %.2f 秒接着走" % held_at)
	await _wait(1.5)
	var score := (hud.get_node("Score") as Label).text
	_check(game.call("ElapsedSeconds") > held_at + 1.0, "CG3 之后时间在走（%.2f 秒）" % game.call("ElapsedSeconds"))
	_check(score == "顶破啦！大家撑住，熬过今天！", "CG3 之后目标那一行换成「%s」" % score)
	await _shot("cg3-c-回到游戏")
	var seen_again := false
	until = Time.get_ticks_msec() + 30000
	while Time.get_ticks_msec() < until and game.call("StatusForTest") == "Playing":
		bot.call("Play", game, 2.0)
		await process_frame
		seen_again = seen_again or game.call("CutscenePlayingForTest")
	until = Time.get_ticks_msec() + 10000
	while Time.get_ticks_msec() < until and not hud.get_node("Result").visible:
		await process_frame
		seen_again = seen_again or game.call("CutscenePlayingForTest")
	_check(game.call("StatusForTest") == "Won" and hud.get_node("Result").visible and game.call("ClockTextForTest") == "24:00", "CG3 到点结算为过关（%s，%s）" % [game.call("StatusForTest"), game.call("ClockTextForTest")])
	_check(not seen_again, "CG3 这一天只播一次")
	await _wait(0.6)
	await _shot("cg3-d-到点结算")
	# 同一天重来、再破一次：这一天已经播过，不再播（_cgSeen 只在进入一天时清，重来不清）
	hud.find_child("Retry", true, false).pressed.emit()
	await _wait(0.5)
	hud.get_node("Pause").pressed.emit()
	bot.call("Begin")
	until = Time.get_ticks_msec() + 30000
	while Time.get_ticks_msec() < until and not game.call("PaneBrokenForTest", 1) and game.call("StatusForTest") == "Playing":
		bot.call("Play", game, 0.5)
		await process_frame
	var again := false
	until = Time.get_ticks_msec() + 6000
	while Time.get_ticks_msec() < until:
		await process_frame
		again = again or game.call("CutscenePlayingForTest")
	_check(game.call("PaneBrokenForTest", 1) and not again, "CG3 同一天重来再破顶不再播")

# ---- CG4 -------------------------------------------------------------------------------------------

func _cg4() -> void:
	await _open(12)
	hud.get_node("Pause").pressed.emit()
	var column: int = game.call("ColumnForTest")
	var cap: int = game.call("VineCapForTest", column)
	game.call("SetVineForTest", column, 2, cap - 1, 10.0)
	var base := await _fps(2.0)
	print("CG: 第 12 天游戏中帧率 平均 %.1f 最低 %.1f" % [base.x, base.y])
	game.call("SetVineForTest", column, 2, cap, 0.0)
	game.call("AdvanceForTest", 0.02)
	await _until_caption("藤蔓缠住了灯。")
	var seen := []
	var until := Time.get_ticks_msec() + 30000
	while Time.get_ticks_msec() < until and not game.call("CutscenePlayingForTest"):
		var caption: String = game.call("StoryCaptionForTest")
		if caption != "" and not caption in seen: seen.append(caption)
		game.call("SkipStoryForTest")
		await process_frame
	var step: int = game.call("StoryStepForTest")
	_check(game.call("CutsceneForTest") == "res://art/cg/cg4.ogv", "CG4 连点跳过结尾仍进 CG4")
	_check("这里再也没有黑暗。" in seen and not seen.any(func(c): return "灯不在原来的位置了" in c), "CG4 在退出穹顶之后、黑场两屏字之前（第 %d 段；之前的字 %s）" % [step, seen])
	await _wait(2.0)
	await RenderingServer.frame_post_draw
	var a := root.get_texture().get_image()
	_save(a, "cg4-a")
	await _wait(1.0)
	await RenderingServer.frame_post_draw
	var b := root.get_texture().get_image()
	_save(b, "cg4-b-1秒后")
	_check(a.get_data() != b.get_data(), "CG4 间隔 1 秒两张画面不同（画面在动）")
	var during := await _fps(5.0)
	print("CG: 播 CG4 时帧率 平均 %.1f 最低 %.1f" % [during.x, during.y])
	var peak := await _peak(1.5)
	print("CG: CG4 Music 总线峰值 %.1f dB" % peak)
	await _hold_e(1.3)
	_check(not game.call("CutscenePlayingForTest"), "CG4 按住 E 跳过")
	await _wait(0.5)
	_check("灯不在原来的位置了" in String(game.call("StoryCaptionForTest")), "CG4 之后第一屏字照常出")
	await _shot("cg4-c-跳过后第一屏字")
	until = Time.get_ticks_msec() + 20000
	while Time.get_ticks_msec() < until and game.call("StoryCaptionForTest") != "一束光线":
		await process_frame
	_check(game.call("StoryCaptionForTest") == "一束光线", "CG4 之后两屏字和游戏名照常出（自然播）")
	await _wait(0.5)
	await _shot("cg4-d-游戏名")

# ---- helpers ---------------------------------------------------------------------------------------

func _check(ok: bool, what: String) -> void:
	print("CG: %s %s" % ["过" if ok else "不过", what])
	if not ok: failures += 1

func _score_db() -> float:
	return AudioServer.get_bus_volume_db(AudioServer.get_bus_index("Score"))

func _peak(seconds: float) -> float:
	var bus := AudioServer.get_bus_index("Music")
	var best := -200.0
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until:
		await process_frame
		best = max(best, AudioServer.get_bus_peak_volume_left_db(bus, 0), AudioServer.get_bus_peak_volume_right_db(bus, 0))
	return best

func _fps(seconds: float) -> Vector2:
	var frames := 0
	var worst := 1000.0
	var start := Time.get_ticks_usec()
	var last := start
	var until := start + int(seconds * 1000000)
	while Time.get_ticks_usec() < until:
		await process_frame
		var t := Time.get_ticks_usec()
		worst = min(worst, 1000000.0 / max(1, t - last))
		last = t
		frames += 1
	return Vector2(frames / ((last - start) / 1000000.0), worst)

func _press() -> void:
	var down := InputEventKey.new()
	down.keycode = KEY_SPACE
	down.physical_keycode = KEY_SPACE
	down.pressed = true
	Input.parse_input_event(down)
	await process_frame
	var up := down.duplicate()
	up.pressed = false
	Input.parse_input_event(up)
	await process_frame

func _hold_e(seconds: float) -> void:
	var down := InputEventKey.new()
	down.keycode = KEY_E
	down.physical_keycode = KEY_E
	down.pressed = true
	Input.parse_input_event(down)
	await _wait(seconds)
	var up := down.duplicate()
	up.pressed = false
	Input.parse_input_event(up)
	await process_frame

func _wait_video(at: float) -> void:
	var until := Time.get_ticks_msec() + 40000
	while Time.get_ticks_msec() < until and video.is_playing() and video.stream_position < at:
		await process_frame

func _open(day: int) -> void:
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	await _wait(0.4)

func _until_caption(text: String) -> void:
	var until := Time.get_ticks_msec() + 60000
	while Time.get_ticks_msec() < until and game.call("StoryCaptionForTest") != text:
		await process_frame

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	await process_frame
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	_save(root.get_texture().get_image(), stem)

func _save(image: Image, stem: String) -> void:
	image.save_png(ProjectSettings.globalize_path(directory.path_join(stem + ".png")))
