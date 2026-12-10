extends SceneTree

## 第 1 天新手引导、首次提示、图鉴的最小自动检查（12-07）。
##   godot --headless --fixed-fps 60 --path . -s tests/tutorial.gd
## 迭代 14：等待按引擎时间算（每帧的 delta 累加），不按帧数，所以不加 --fixed-fps 60 也能跑。
## 带窗口运行（去掉 --headless）时，每一步另存一张图到 docs/ui-mockup/tutorial-1207/。
## 环境变量 TUTORIAL_DIR 可以改输出目录（迭代 6 重拍用）。
var DIRECTORY := OS.get_environment("TUTORIAL_DIR") if OS.get_environment("TUTORIAL_DIR") != "" else "res://docs/ui-mockup/tutorial-1207"
var game: Node
var hud: Control
var capture := false
var saved := 0


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	capture = DisplayServer.get_name() != "headless"
	if capture:
		DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	if not _check(game.call("TutorialStepForTest") == "" and not (hud.get_node("Tutorial") as Control).visible, "a scripted run starts without the tutorial"):
		return
	if not _check(game.call("CodexUnlockedForTest", "bodhi"), "without guidance the codex hides nothing"):
		return

	game.call("EnableGuideForTest")
	await _frames(4)
	if not await _at("G01", "day 1 opens with the question"):
		return
	if not _check(not game.call("CodexUnlockedForTest", "fern") and game.call("CodexUnlockedForTest", "pansy"), "the codex starts with the basics only"):
		return
	# 12-10 受控引导：「带我走一遍流程」的整条流程在 tests/guide_controlled.gd；这里选「直接开始」，接着查日志、图鉴、首次提示。
	game.call("TutorialChooseForTest", 1)
	await _frames(3)
	if not _check(game.call("TutorialStepForTest") == "" and not game.call("TutorialBlockingForTest") and not (hud.get_node("Tutorial") as Control).visible, "「直接开始」 ends the tutorial"):
		return
	hud.get_node("Seeds").pressed.emit()
	await _frames(2)
	var lit := _lit_empty()
	game.call("PressPitForTest", lit[0])
	await _frames(2)
	game.call("PressPitForTest", lit[1])
	await _frames(2)
	for i in 6:
		game.call("PressKeyForTest", "A")
		await _frames(2)
	if not _check((hud.get_node("Hint") as Label).text == "灯已到达边缘", "the light at the edge says so (%s)" % (hud.get_node("Hint") as Label).text):
		return

	# 日志和图鉴。
	hud.get_node("JournalTab").pressed.emit()
	await _frames(3)
	var log := hud.get_node("Journal").find_child("JournalText", true, false) as Label
	if not _check(log.text.contains("预实验结束后清空试验田") and not log.text.contains("样本：") and log.text.contains("奖励　种下自己收获的第一颗种子"), "the journal has the day's lines and its tasks"):
		return
	await _shot("journal")
	game.call("OpenCodexForTest", "pansy")
	await _frames(3)
	var entries := hud.get_node("Journal").find_child("Entries", true, false)
	if not _check(entries.get_node("Entry_fern").text.contains("未记录") and entries.get_node_or_null("Body_pansy") != null, "the codex shows what is known and hides the rest"):
		return
	var body := ""
	# 12-09: a point with marked words ([k]…[/k]) is a RichTextLabel.
	for label in entries.get_node("Body_pansy").find_children("Point", "", true, false):
		body += (label as RichTextLabel).get_parsed_text() if label is RichTextLabel else (label as Label).text
	if not _check(body.contains("青形借光") and not body.contains("花苞") and not body.contains("挡雾"), "an entry does not tell of what comes on later days"):
		return
	await _shot("codex")
	hud.get_node("JournalTab").pressed.emit()

	# 重来：不再出引导，只留一行目标。
	hud.get_node("Restart").pressed.emit()
	await _frames(4)
	if not _check(game.call("TutorialStepForTest") == "" and game.call("OpeningLineForTest") == "目标：生机到 30", "a restart of day 1 leaves only the goal line"):
		return
	await _shot("retry-goal-line")

	# 首次提示和图鉴卡：第 4 天拿到折光蕨。
	game.call("JumpToDayForTest", 4)
	await _frames(40)
	if not _check(game.call("CodexUnlockedForTest", "fern") and game.call("CodexCardForTest") == "fern", "a new kind of seed unlocks its entry and shows it once"):
		return
	if not _check(game.call("OpeningLineForTest") == "新种子：折光蕨。观察其光线传递情况。", "each day opens with its line"):
		return
	await _shot("day4-codex-card")
	if not await _hint("商店里增加了一盏副光。", "an affordable lamp is pointed out"):
		return
	game.call("JumpToDayForTest", 2)
	if not await _hint("今天的田和昨天一样大", "a first-time hint shows at the bottom, after the one before it"):
		return
	await _shot("day2-first-hint")
	var shown: int = game.call("FirstHintsShownForTest")
	game.call("JumpToDayForTest", 2)
	await _seconds(400 / 60.0)
	if not _check(game.call("FirstHintsShownForTest") == shown and game.call("FirstHintForTest") == "", "each hint shows only once and goes by itself"):
		return

	# 卡死兜底：布置阶段就触发（不用点「开始」）。
	game.call("JumpToDayForTest", 8)
	await _frames(4)
	var marker: int = game.call("MarkerCellForTest")
	for cell in 25:
		if game.call("IsPitEmptyForTest", cell):
			game.call("SetPlantForTest", cell, 2, 0.0, 0.0, false, 0)
	for cell in 25:
		if game.call("StageAtForTest", cell) == 3 and game.call("SpeciesAtForTest", cell) != "sun":
			game.call("SetPlantForTest", cell, 2, 0.0, 0.0, false, 0)
	await _frames(6)
	var empty := 0
	for cell in 25:
		if game.call("IsPitEmptyForTest", cell):
			empty += 1
	if not _check(marker >= 0 and empty == 1 and game.call("ElapsedSeconds") == 0.0 and game.call("EventLog").has("Unblocked"), "a deadlocked field is freed while the day is set up"):
		return
	if not await _hint("田种满了，标记格也被占着。", "the unblock line names what was taken"):
		return
	await _shot("day8-unblock")
	print("tutorial: ok%s" % (", %d PNG" % saved if capture else ""))
	quit(0)


func _lit_empty() -> Array:
	var cells := []
	for i in 9:
		if game.call("IsSlotLit", i) and game.call("IsPitEmptyForTest", i):
			cells.append(i)
	return cells


## Wait until the tutorial shows the step, then (with a window) take its picture.
## 迭代 14: the limit is engine seconds (240 frames at 60 → 4 s), not frames — headless without --fixed-fps
## draws ~140 frames a second, and 1500 frames were only ~11 s, too few for a seed to grow one stage.
func _at(id: String, text: String, seconds := 4.0) -> bool:
	var waited := 0.0
	while waited <= seconds:
		if game.call("TutorialStepForTest") == id and game.call("TutorialShownForTest"):
			await _frames(18 if capture else 2)
			await _shot(id)
			return true
		await process_frame
		waited += game.get_process_delta_time()
	return _check(false, "%s (step %s, at %s)" % [text, id, game.call("TutorialStepForTest")])


func _hint(start: String, text: String) -> bool:
	var waited := 0.0
	while waited <= 15.0: # 迭代 14: was 900 frames (15 s at 60)
		if game.call("FirstHintForTest").begins_with(start):
			await _frames(20)
			return true
		await process_frame
		waited += game.get_process_delta_time()
	return _check(false, "%s (showing 「%s」)" % [text, game.call("FirstHintForTest")])


func _shot(stem: String) -> void:
	if not capture:
		return
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("%s/%s.png" % [DIRECTORY, stem])
	saved += 1


## Engine seconds (sum of frame deltas): game time with --fixed-fps 60, real time without.
func _seconds(limit: float) -> void:
	var waited := 0.0
	while waited < limit:
		await process_frame
		waited += game.get_process_delta_time()


func _lit_all() -> Array:
	var cells := []
	for i in 9:
		if game.call("IsSlotLit", i):
			cells.append(i)
	return cells


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _check(ok: bool, text: String) -> bool:
	if not ok:
		push_error("FAILED: " + text)
		print("FAILED: " + text)
		quit(1)
	return ok
