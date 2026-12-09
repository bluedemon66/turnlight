extends SceneTree

## 12-09 落雪把《测试问题收集》里没人认领的问题交给 Claude：这 12 项改动的截图和几行逻辑检查。
## 带窗口跑（不要 --headless、不要 --fixed-fps），1280×720：
##   godot --path . -s res://tests/capture_1209.gd                     # 全部
##   godot --path . -s res://tests/capture_1209.gd -- ending sky       # 只跑几段
## 段：logic（第 1、2、3、9、12 项的逻辑）、sky（4）、ending（5）、bud（6）、cg（7）、codex（8）、move（11）。
## 图存到 docs/ui-mockup/iterate/final2/1209问题/。不读写 user://（脚本运行不存档）。
var directory := "res://docs/ui-mockup/iterate/final2/1209问题/"
var game: Node
var hud: Control
var bot: Node
var failures := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	root.size = Vector2i(1280, 720)
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	var parts := OS.get_cmdline_user_args()
	if parts.is_empty(): parts = ["logic", "sky", "ending", "bud", "cg", "codex", "move"]
	for part in parts:
		print("== ", part)
		await call("_" + part)
	game.call("SetLookForTest", "default")
	print("capture_1209 done, failures: ", failures)
	quit(1 if failures > 0 else 0)

func _check(ok: bool, what: String) -> bool:
	print(("PASS " if ok else "FAIL ") + what)
	if not ok: failures += 1
	return ok

# ---- 逻辑：1 空格暂停、2 暂停时能做的事、3 第 1 天的奖励、12 铲一次就放下 ----------------------------------

func _start_day(day: int) -> void:
	if day >= 7:
		bot.call("LoadLateOpening", game, day)
	else:
		game.call("JumpToDayForTest", day)
	for i in 600:
		if not game.call("StoryRunningForTest"): break
		game.call("SkipStoryForTest")
		await process_frame
	await _wait(0.3)

func _empty_slot(skip: int = -1) -> int:
	var n: int = game.call("GridForTest")
	for slot in n * n:
		if slot != skip and slot != game.call("MarkerCellForTest") and game.call("IsPitEmptyForTest", slot):
			return slot
	return -1

func _logic() -> void:
	var hint := hud.get_node("Hint") as Label
	var pause := hud.get_node("Pause") as Button
	# 1. 第 2 天：空格 = 开始 / 暂停 / 继续。
	await _start_day(2)
	_check(pause.text == "开始", "day 2 opens on 「开始」")
	game.call("PressKeyForTest", "Space")
	await _wait(0.4)
	_check(pause.text == "暂停" and game.call("ElapsedSeconds") > 0.05, "Space starts the day (%.2f s)" % game.call("ElapsedSeconds"))
	_check(hint.text.contains("空格 暂停"), "the keys line says 空格 暂停 (%s)" % hint.text)
	game.call("PressKeyForTest", "Space")
	await _wait(0.1)
	var held_at: float = game.call("ElapsedSeconds")
	await _wait(0.5)
	_check(game.call("PausedForTest") and pause.text == "继续" and absf(game.call("ElapsedSeconds") - held_at) < 0.001, "Space pauses: the clock stands")
	# 2. 暂停时：选种子、播种、铲、收割都能做，规则层马上算；移光不行。
	var lamp_before: int = game.call("LampTargetSlot")
	game.call("PressKeyForTest", "D")
	await _wait(0.1)
	_check(game.call("LampTargetSlot") == lamp_before, "paused: WASD does not move the light")
	var seeds: int = game.call("SeedsForTest")
	_check(not (hud.get_node("Seeds") as Button).disabled, "paused: the seed button is not greyed")
	var pit := _empty_slot()
	game.call("PickSeedsForTest", "pansy")
	game.call("PressPitForTest", pit)
	await _wait(0.1)
	_check(game.call("SpeciesAtForTest", pit) == "pansy" and game.call("SeedsForTest") == seeds - 1 and game.call("PausedForTest"), "paused: sowing works at once and the day stays paused")
	await _shot("2暂停时播种")
	game.call("SetPointsForTest", 5)
	await _wait(0.1)
	(hud.get_node("Shovel") as Button).pressed.emit()
	await _wait(0.1)
	_check(game.call("SelectingForTest"), "paused: the shovel can be taken")
	var empty := _empty_slot(pit)
	game.call("PressPitForTest", empty)
	await _wait(0.1)
	_check(game.call("SelectingForTest"), "12: a click on an empty pit keeps the shovel")
	game.call("PressPitForTest", pit)
	await _wait(0.1)
	_check(game.call("IsPitEmptyForTest", pit) and game.call("PointsForTest") == 4, "paused: shovelling works at once")
	_check(not game.call("SelectingForTest"), "12: one shovel puts the shovel down")
	var mother := _empty_slot()
	game.call("SetPlantForTest", mother, 3, 0, 0, false, 0)
	game.call("SelectForTest", mother)
	await _wait(0.2)
	var harvest := hud.get_node("Cards").find_child("Harvest", true, false) as Button
	var before: int = game.call("SeedsForTest")
	if harvest != null: harvest.pressed.emit()
	await _wait(0.1)
	_check(harvest != null and game.call("IsPitEmptyForTest", mother) and game.call("SeedsForTest") > before, "paused: harvest works and opens with a card")
	_check(absf(game.call("ElapsedSeconds") - held_at) < 0.001, "paused the whole time: %.3f s" % game.call("ElapsedSeconds"))
	game.call("PressKeyForTest", "Space")
	await _wait(0.5)
	_check(not game.call("PausedForTest") and game.call("ElapsedSeconds") > held_at + 0.2, "Space again: the clock goes on from where it stood")
	# 1. 第 8 天起不能暂停：空格只回一句。
	await _start_day(8)
	pause.pressed.emit()   # 开始
	await _wait(0.3)
	game.call("PressKeyForTest", "Space")
	await _wait(0.1)
	_check(not game.call("PausedForTest") and hint.text == "没有人会来按下暂停，时间照常在走。", "day 8: Space does not pause (%s)" % hint.text)
	await _wait(4.0)
	_check(not hint.text.contains("空格"), "day 8: no 空格 暂停 on the keys line (%s)" % hint.text)
	# 12. 第 8 天搬家：搬一次就放下。
	game.call("SetPointsForTest", 9)
	await _wait(0.1)
	var plant := -1
	var n: int = game.call("GridForTest")
	for slot in n * n:
		if game.call("SpeciesAtForTest", slot) == "pansy":
			plant = slot
			break
	(hud.get_node("Shovel") as Button).pressed.emit()
	game.call("PressPitForTest", plant)
	game.call("PressPitForTest", _empty_slot())
	await _wait(0.1)
	_check(not game.call("SelectingForTest"), "12: a move puts the moving tool down too")
	# 3. 第 1 天的奖励。
	await _start_day(1)
	game.call("SelectForTest", -1)
	hud.get_node("JournalTab").pressed.emit()
	await _wait(0.3)
	var log := hud.get_node("Journal").find_child("JournalText", true, false) as Label
	_check(log.text.contains("奖励　一天结束时没有蔫着的植株　+1 点") and not log.text.contains("母体　+1"), "day 1: the reward is 「一天结束时没有蔫着的植株」")
	hud.get_node("JournalTab").pressed.emit()

# ---- 4 破口的天光 -----------------------------------------------------------------------------------

const MARKERS := {1: Vector2(4, 3), 2: Vector2(5, 0), 3: Vector2(0, 6)}

func _sky_matches(panes: Array, what: String) -> void:
	var entries: PackedVector3Array = game.get_node("Chamber").call("SkyEntriesForTest")
	var n: int = game.call("GridForTest")
	var half := (n - 1) * 0.5
	var ok := entries.size() == panes.size()
	var text := ""
	for i in min(entries.size(), panes.size()):
		var m: Vector2 = MARKERS[panes[i]]
		var e := entries[i]
		text += "pane %d hole (%.2f, %.2f) cell %s; " % [panes[i], e.x, e.z, m]
		ok = ok and absf(e.x - (m.x - half)) < 0.01 and absf(e.z - (m.y - half)) < 0.01 and e.y > 1.0
	_check(ok, "%s: every sunlight shaft starts at its own pane's hole (%s)" % [what, text])

func _sky() -> void:
	# 第 8 天破顶当下（机器人玩到第一块玻璃碎）。
	await _start_day(8)
	(hud.get_node("Pause") as Button).pressed.emit()
	bot.call("Begin")
	var until := Time.get_ticks_msec() + 40000
	while Time.get_ticks_msec() < until and not game.call("PaneBrokenForTest", 1) and game.call("StatusForTest") == "Playing":
		bot.call("Play", game, 0.5)
		await process_frame
	await _wait(1.6)
	_sky_matches([1], "day 8, the pane just broke")
	await _shot("4天光-第8天破顶当下")
	for day in [9, 11, 12]:
		await _start_day(day)
		await _wait(0.8)
		_sky_matches([1] if day <= 10 else ([1, 2] if day == 11 else [1, 2, 3]), "day %d opening" % day)
		await _shot("4天光-第%d天开局" % day)

# ---- 6 送花苞选目标 --------------------------------------------------------------------------------

func _bud() -> void:
	await _start_day(9)
	var n: int = game.call("GridForTest")
	var sun := -1
	var target := -1
	for slot in n * n:
		if game.call("SpeciesAtForTest", slot) == "sun": sun = slot
	for slot in n * n:
		if slot != sun and game.call("SpeciesAtForTest", slot) == "pansy": target = slot
	game.call("SetBudsForTest", sun, 2)
	(hud.get_node("Pause") as Button).pressed.emit()
	await _wait(0.2)
	game.call("SelectForTest", sun)
	await _wait(0.2)
	var bud := hud.get_node("Cards").find_child("Bud", true, false) as Button
	bud.pressed.emit()
	await _wait(0.2)
	var motion := InputEventMouseMotion.new()
	motion.position = game.call("CellScreen", target)
	motion.global_position = motion.position
	Input.parse_input_event(motion)
	await _wait(0.4)
	var plates: String = game.call("PreviewTextForTest")
	_check(plates != "" and not plates.contains(" / "), "giving a bud: one plate, for the plant under the mouse (%s)" % plates)
	_check((hud.get_node("Hint") as Label).text.begins_with("点一株植物，把花苞送给它"), "giving a bud: one line at the bottom says where to click")
	await _shot("6送花苞-悬停一株")
	motion.position = game.call("CellScreen", _empty_slot())
	motion.global_position = motion.position
	Input.parse_input_event(motion)
	await _wait(0.4)
	_check(game.call("PreviewTextForTest") == "", "giving a bud: an empty pit under the mouse shows nothing")
	await _shot("6送花苞-悬停空格")
	game.call("SelectForTest", -1)

# ---- 7 CG 长按 E 跳过 -------------------------------------------------------------------------------

func _key(code: Key, down: bool) -> void:
	var e := InputEventKey.new()
	e.keycode = code
	e.physical_keycode = code
	e.pressed = down
	Input.parse_input_event(e)

func _cg() -> void:
	game.call("SetCutscenesForTest", true)
	game.call("JumpToDayForTest", 6)
	await _wait(2.0)
	var cut := game.get_node("Cutscene")
	_check(game.call("CutscenePlayingForTest"), "CG1 plays on entering day 6")
	for code in [KEY_SPACE, KEY_ESCAPE, KEY_VOLUMEUP]:
		_key(code, true)
		await process_frame
		_key(code, false)
		await _wait(0.2)
	var click := InputEventMouseButton.new()
	click.button_index = MOUSE_BUTTON_LEFT
	click.pressed = true
	click.position = Vector2(640, 360)
	Input.parse_input_event(click)
	await process_frame
	click.pressed = false
	Input.parse_input_event(click)
	await _wait(0.2)
	var hint := cut.find_child("SkipHint", true, false) as Label
	_check(game.call("CutscenePlayingForTest") and hint.visible and hint.text == "长按 E 跳过", "Space, Esc, a volume key and a click only show 「%s」" % hint.text)
	await _shot("7CG-按键出提示")
	_key(KEY_E, true)
	await _wait(0.5)
	var half: float = cut.call("HoldProgressForTest")
	await _shot("7CG-按住E一半")
	_key(KEY_E, false)
	await _wait(0.2)
	_check(game.call("CutscenePlayingForTest") and half > 0.3 and half < 0.8 and cut.call("HoldProgressForTest") == 0.0, "holding E half a second fills half the ring (%.2f); letting go empties it, no skip" % half)
	_key(KEY_E, true)
	await _wait(1.3)
	_key(KEY_E, false)
	await _wait(0.2)
	_check(not game.call("CutscenePlayingForTest"), "holding E about a second skips")
	game.call("SetCutscenesForTest", false)

# ---- 11 光的缓动 -----------------------------------------------------------------------------------

func _move() -> void:
	await _start_day(3)
	(hud.get_node("Pause") as Button).pressed.emit()
	await _wait(0.8)
	var from: Vector2 = game.call("BeamShownForTest")
	Engine.time_scale = 0.08   # slowed, so frames inside the 0.18 s glide can be taken
	var images := []
	var trace := []
	var lamp_before: int = game.call("LampTargetSlot")
	game.call("PressKeyForTest", "D")
	var sign := 1.0
	if game.call("LampTargetSlot") == lamp_before:
		game.call("PressKeyForTest", "A")
		sign = -1.0
	var t0 := Time.get_ticks_msec()
	var marks := [0.55, 1.1, 1.65]   # real seconds at 0.08× ≈ 0.044, 0.088, 0.132 s of the glide
	while Time.get_ticks_msec() - t0 < 4000:
		await process_frame
		var p: Vector2 = game.call("BeamShownForTest")
		trace.append((p.x - from.x) * sign)
		if not marks.is_empty() and (Time.get_ticks_msec() - t0) / 1000.0 >= marks[0]:
			marks.pop_front()
			await RenderingServer.frame_post_draw
			images.append([root.get_texture().get_image(), (p.x - from.x) * sign])
	Engine.time_scale = 1.0
	var to: Vector2 = game.call("BeamShownForTest")
	var step := (to.x - from.x) * sign
	var most := 0.0
	var backwards := false
	for i in trace.size():
		most = max(most, trace[i])
		if i > 0 and trace[i] < trace[i - 1] - 0.0005 and trace[i - 1] < step * 0.98: backwards = true
	print("glide trace (x past start): ", ", ".join(trace.map(func(v): return "%.3f" % v)))
	_check(absf(step - 1.0) < 0.01, "one step is one cell (%.3f)" % step)
	_check(most - step <= 0.04 and most - step > 0.0, "a light overshoot, under 4 %% of a cell (%.3f)" % (most - step))
	_check(not backwards, "no going back before the end")
	var k := 0
	for pair in images:
		k += 1
		pair[0].save_png(ProjectSettings.globalize_path(directory.path_join("11光的缓动-%d-走了%.2f格.png" % [k, pair[1]])))

# ---- 5 结尾的暖光 -------------------------------------------------------------------------------------

func _ending() -> void:
	for look in ["default", "dawn"]:
		for warm in [false, true]:
			await _ending_once(look, warm)

func _ending_once(look: String, warm: bool) -> void:
	var tag := "5结尾-%s-%s" % [look, "改后" if warm else "改前"]
	game.call("SetEndingWarmOffForTest", not warm)
	bot.call("LoadLateOpening", game, 12)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	await _wait(0.4)
	hud.get_node("Pause").pressed.emit()
	game.call("SetLookForTest", look)
	var column: int = game.call("ColumnForTest")
	var cap: int = game.call("VineCapForTest", column)
	# A few plants wilted before the lamp comes down, so the ending has some to stand up.
	var wilted := 0
	for slot in range(49):
		if wilted >= 3: break
		if slot != column and game.call("StageAtForTest", slot) >= 1 and game.call("SpeciesAtForTest", slot) == "pansy":
			game.call("SetPlantForTest", slot, game.call("StageAtForTest", slot), 0, 99, true, 0)
			wilted += 1
	game.call("SetVineForTest", column, 2, cap - 1, 10.0)
	await _wait(1.5)
	game.call("SetVineForTest", column, 2, cap, 0.0)
	game.call("AdvanceForTest", 0.02)
	var until := Time.get_ticks_msec() + 60000
	while Time.get_ticks_msec() < until and game.call("StoryCaptionForTest") != "藤蔓缠住了灯。":
		await process_frame
	for t in [12.9, 16.0, 26.0, 33.0]:
		while game.call("EndingTimeForTest") < t and game.call("EndingTimeForTest") >= 0 and game.call("StoryStepForTest") <= 7:
			await process_frame
		await _shot("%s-%d秒" % [tag, int(t)])
	if warm:
		_check(game.call("EndingWarmthForTest") > 0.95, "%s: the warm light is fully on in the resting picture" % look)
	game.call("SetEndingWarmOffForTest", false)

# ---- 8 图鉴里的重点上色 -----------------------------------------------------------------------------

func _codex() -> void:
	game.call("JumpToDayForTest", 9)
	await _wait(0.6)
	for id in ["pansy", "lantern", "bud", "light"]:
		game.call("OpenCodexForTest", id)
		await _wait(0.4)
		var body := hud.get_node("Journal").find_child("Body_" + id, true, false)
		var rich := body.find_children("*", "RichTextLabel", true, false) if body != null else []
		var plain := ""
		for r in rich:
			plain += (r as RichTextLabel).get_parsed_text()
		_check(rich.size() > 0 and not plain.contains("[k]") and not plain.contains("[/k]"), "codex %s: marked words shown in colour, no marks left in the text" % id)
		await _shot("8图鉴-%s" % id)
	hud.get_node("JournalTab").pressed.emit()

# ---- helpers ---------------------------------------------------------------------------------------

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	await process_frame
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path(directory.path_join(stem + ".png")))
	print("shot ", stem)
