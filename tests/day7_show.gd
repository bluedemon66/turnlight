extends SceneTree

## 追加版：第 7 天开局的演出（ChamberGame.Day7Show.cs）。按真实时间等，不按帧数。
## 看起来和前六天一样 → 点「开始」→ 按键失效（光斑最后回到原处）、按钮没反应、REC 变 AUTO → 枯（显示的生机掉下去，
## 规则层一点没动）→ 醒（日志、名字翻过来，PlantAwakening.Awaken 一次）→ 阳光花四句 → 规则层的第 7 天和跳天进来的一模一样。
## 再测：跳天只播第 4、5 段；连点两下跳过；重来不重播。
## 用法：godot --headless --path . --script res://tests/day7_show.gd

var game: Node
var hud: Control
var failures := 0


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")

	# ---- 跳天进第 7 天：不播第 1～3 段，只从灯停住起 --------------------------------------------------
	game.call("JumpToDayForTest", 7)
	# The day's opening before the rules' opening turn (it runs as the jump's show starts, or in the full show's darkest second).
	var opening: String = game.call("RuleStateForTest")
	await _frames(3)
	_check(game.call("Day7ShowPartForTest") == "wake" and not game.call("Day7MaskedForTest"), "a jump to day 7 starts from the lamp stopping (no false day)")
	_check(game.call("JournalTitleForTest").begins_with("植物日记") and game.call("PlantNameForTest", "sun") == "阳光花", "a jump is day 7's picture from the start")
	_check(game.call("StoryRunningForTest") and game.call("StoryCaptionForTest") == "灯慢慢停住了。", "the jump's show opens on 「灯慢慢停住了。」")
	var awaken_before: int = game.call("AwakenCallsForTest")
	await _until(func(): return game.call("Day7ShowPartForTest") == "", 25.0)
	_check(game.call("Day7ShowPartForTest") == "" and not game.call("StoryRunningForTest"), "the jump's show ends by itself")
	_check(game.call("ClockTextForTest") == "00:00" and hud.get_node("Pause").text == "开始", "day 7 waits for 「开始」 after the show")
	var reference: String = game.call("RuleStateForTest")
	var reference_score: String = game.call("ScoreTextForTest")
	print("[day7] 跳天进来的规则层（开局转灯死了 %d 株）：\n%s" % [game.call("OpeningDeathsForTest"), reference])

	# ---- 整段：第 1 段 ------------------------------------------------------------------------------------
	game.call("StartDay7ShowForTest", 3, 3)
	await _frames(3)
	_check(game.call("Day7ShowPartForTest") == "normal" and game.call("Day7MaskedForTest"), "the whole show starts looking like days 1–6")
	_check(game.call("JournalTitleForTest") == "实验日志 · 第 7 天　复测", "the false log: %s" % game.call("JournalTitleForTest"))
	_check(game.call("JournalTabForTest") == "实验日志", "the journal tab still reads 实验日志 (%s)" % game.call("JournalTabForTest"))
	_check(game.call("PlantNameForTest", "sun") == "光源母体", "the sun flower is still 光源母体 on day 7")
	_check(game.call("RecTextForTest") == "● REC", "REC in the corner")
	_check(game.call("OpeningLineForTest") == "第 7 天。和昨天一样，先摆好光再开始。", "the opening line: %s" % game.call("OpeningLineForTest"))
	_check(str(game.call("ScoreTextForTest")).ends_with("/ 300"), "the goal reads as usual (%s)" % game.call("ScoreTextForTest"))
	_check(hud.get_node("Pause").text == "开始" and not hud.get_node("Pause").disabled and not hud.get_node("Shop").disabled, "开始 and 商店 look usable")
	_check(game.call("AsleepCallsForTest") >= 2, "the plants are put to sleep for the show")
	_check(game.call("RuleStateForTest") == opening, "parts 1–3: the rules' day 7 is the day's opening, before the opening turn")
	_check(game.call("OpeningDeathsForTest") == 0 or opening != reference, "the debug opening loses a plant in the opening turn (so this test sees it move)")
	var lamp_rules: Vector2 = game.call("LampPositionForTest")
	game.call("PressKeyForTest", "A")
	await _frames(2)
	_check(game.call("ShowLampForTest") == Vector2(2, 3), "the false lamp moves with A (%s)" % game.call("ShowLampForTest"))
	_check(game.call("LampPositionForTest") == lamp_rules, "the rules' lamp stays over the sun flower")
	game.call("PressKeyForTest", "D")
	await _frames(2)

	# ---- 第 2 段 ------------------------------------------------------------------------------------------
	hud.get_node("Pause").pressed.emit()
	await _frames(2)
	_check(game.call("Day7ShowPartForTest") == "failing", "开始 starts the second part")
	await _until(func(): return game.call("Day7FailStageForTest") >= 1, 3.0)
	_check(game.call("Day7FailStageForTest") >= 1, "the controls start failing about 2 s in")
	_check(game.call("ClockTextForTest") != "00:00", "the clock runs as usual (%s)" % game.call("ClockTextForTest"))
	await _wait(0.4)
	var beam_before: Vector2 = game.call("BeamCenterForTest")
	var lamp_before: Vector2 = game.call("ShowLampForTest")
	for key in ["D", "D", "W", "Q", "D", "D", "D"]:
		game.call("PressKeyForTest", key)
		await _wait(0.12)
	await _wait(0.8)
	var beam_after: Vector2 = game.call("BeamCenterForTest")
	_check(beam_after.distance_to(beam_before) < 0.03 and game.call("ShowLampForTest") == lamp_before, "dead keys leave the light where it was (%s → %s)" % [beam_before, beam_after])
	var heard: Array = game.call("SoundLog")
	_check(heard.has("N1"), "a dead key makes the dull click N1")
	hud.get_node("Shop").pressed.emit()
	_check(game.call("ButtonOffsetForTest", "Shop") == 1.0 and not hud.get_node("ShopRow").visible, "商店 only shakes")
	hud.get_node("Shovel").pressed.emit()
	_check(not game.call("SelectingForTest"), "搬家 only shakes")
	await _until(func(): return game.call("RecTextForTest") == "● AUTO", 6.0)
	_check(game.call("RecTextForTest") == "● AUTO" and game.call("SoundLog").has("N2"), "REC flashes and turns AUTO (N2)")
	_check(game.call("OpeningLineForTest") == "操作无响应。", "the cold line: %s" % game.call("OpeningLineForTest"))
	_check(game.call("RuleStateForTest") == opening, "nothing pressed reached the rules")

	# ---- 第 3 段 ------------------------------------------------------------------------------------------
	await _until(func(): return game.call("Day7ShowPartForTest") == "wither", 6.0)
	_check(game.call("Day7ShowPartForTest") == "wither", "the withering starts by itself")
	var score_start := _score()
	await _wait(3.0)
	game.call("PressKeyForTest", "Q")
	game.call("SkipStoryForTest")
	await _frames(2)
	_check(game.call("Day7ShowPartForTest") == "wither", "keys and the scene skip do nothing while the plants wither")
	game.call("PressEscapeForTest")
	await _frames(2)
	_check(game.call("MenuShownForTest") and game.call("MenuStateForTest").contains("已暂停"), "Esc still opens the menu, with the days 1–6 line (%s)" % game.call("MenuStateForTest"))
	await _wait(1.5)
	_check(game.call("Day7ShowPartForTest") == "wither", "the show waits under the menu")
	game.call("PressEscapeForTest")
	await _frames(2)
	_check(game.call("RuleStateForTest") == opening, "the withering is only a picture: the rules did not move")
	await _until(func(): return game.call("Day7ShowPartForTest") == "wake", 8.0)
	var wilted := 0
	for slot in 25:
		if game.call("PretendWiltForTest", slot) > 0.5:
			wilted += 1
	var score_low := _score()
	print("[day7] 枯：生机显示 %d → %d，蔫了 %d 株" % [score_start, score_low, wilted])
	_check(score_low < score_start and score_low <= 40, "the vitality shown falls low (%d → %d)" % [score_start, score_low])
	_check(wilted >= 5, "plants droop one after another (%d)" % wilted)
	_check(game.call("PlantNameForTest", "sun") == "光源母体" and game.call("JournalTitleForTest").begins_with("实验日志"), "still 实验日志 / 光源母体 while they wither")

	# ---- 第 4 段 ------------------------------------------------------------------------------------------
	var awaken_full: int = game.call("AwakenCallsForTest")
	await _until(func(): return game.call("StoryCaptionForTest") == "灯慢慢停住了。", 10.0)
	_check(game.call("StoryCaptionForTest") == "灯慢慢停住了。", "the lamp stops over the sun flower with 「灯慢慢停住了。」")
	await _frames(2)
	_check(game.call("JournalTitleForTest").begins_with("植物日记 · 第 7 天　恐慌") and game.call("JournalTabForTest") == "植物日记", "the log turns into 植物日记")
	_check(game.call("PlantNameForTest", "sun") == "阳光花", "光源母体 is 阳光花 now")
	_check(game.call("AwakenCallsForTest") == awaken_full + 1, "PlantAwakening.Awaken once")
	_check(game.call("RecTextForTest") == "● AUTO", "AUTO stays")
	_check(game.call("RuleStateForTest") == reference, "the opening turn ran in the darkest second: by the lamp stopping the rules are a jump's opening")

	# ---- 第 5 段 ------------------------------------------------------------------------------------------
	var said: Array[String] = []
	var speaker_ok := true
	var started := Time.get_ticks_msec()
	while game.call("Day7ShowPartForTest") != "" and Time.get_ticks_msec() - started < 20000:
		var caption: String = game.call("StoryCaptionForTest")
		if game.call("Day7ShowPartForTest") == "speak" and caption != "" and (said.is_empty() or said[-1] != caption):
			said.append(caption)
			speaker_ok = speaker_ok and game.call("StorySpeakerForTest") == "阳光花"
		await process_frame
	print("[day7] 阳光花：%s" % " / ".join(said))
	_check(said == ["……没有人来了。", "没关系，光还在我这里。", "得不到外面的帮助，就轮到我们自己了。", "我会把光分给大家。"], "the sun flower's four lines in order")
	_check(speaker_ok, "each line under the name 阳光花")
	_check(game.call("SpeakCallsForTest") >= 4, "PlantAwakening.Speak for each line")
	_check(game.call("Day7ShowPartForTest") == "" and not game.call("Day7MaskedForTest"), "the show is over")
	var after: String = game.call("RuleStateForTest")
	_check(after == reference, "after the show the rules' day 7 is exactly a jump's opening")
	if after != reference:
		print("[day7] 演出后：\n" + after)
	_check(game.call("ClockTextForTest") == "00:00" and hud.get_node("Pause").text == "开始" and game.call("ScoreTextForTest") == reference_score, "day 7 opens as before (clock, 开始, %s)" % game.call("ScoreTextForTest"))
	hud.get_node("Pause").pressed.emit()
	await _wait(0.6)
	_check(game.call("ClockRunsForTest") and hud.get_node("Pause").disabled, "开始 starts the real day 7 (pause greyed as before)")

	# ---- 跳过 ---------------------------------------------------------------------------------------------
	game.call("StartDay7ShowForTest", 3, 3)
	await _frames(3)
	hud.get_node("Pause").pressed.emit()
	await _until(func(): return game.call("Day7ShowPartForTest") == "wither", 9.0)
	_check(game.call("Day7ShowPartForTest") == "wither", "the second run reaches the withering")
	var awaken_skip: int = game.call("AwakenCallsForTest")
	_click()
	await _wait(0.15)
	_click()
	await _frames(3)
	_check(game.call("Day7ShowPartForTest") == "" and not game.call("StoryRunningForTest"), "two clicks skip to the end of the show")
	_check(game.call("RuleStateForTest") == reference and game.call("JournalTitleForTest").begins_with("植物日记"), "skipping leaves the same day 7")
	_check(game.call("AwakenCallsForTest") == awaken_skip + 1, "skipping still wakes the plants")

	# ---- 重来：不重播 --------------------------------------------------------------------------------------
	hud.get_node("Restart").pressed.emit()
	await _frames(3)
	_check(game.call("Day7ShowPartForTest") == "" and not game.call("StoryRunningForTest") and game.call("JournalTitleForTest").begins_with("植物日记"), "重来 on day 7 plays no show")
	game.call("StartDay7ShowForTest", 3, 3)
	await _frames(3)
	hud.get_node("Restart").pressed.emit()
	await _frames(3)
	_check(game.call("Day7ShowPartForTest") == "" and not game.call("Day7MaskedForTest") and game.call("PlantNameForTest", "sun") == "阳光花", "重来 during the first part ends the show for good")
	_check(game.call("RuleStateForTest") == reference, "重来 leaves the same day 7")

	if failures > 0:
		print("[day7] RESULT FAILED (%d)" % failures)
		quit(1)
		return
	print("PASS day7 show")
	quit(0)


func _score() -> int:
	var text: String = game.call("ScoreTextForTest")
	return int(text.replace("生机", "").strip_edges().split("/")[0].strip_edges())


func _click() -> void:
	var press := InputEventMouseButton.new()
	press.button_index = MOUSE_BUTTON_LEFT
	press.pressed = true
	press.position = Vector2(640, 360)
	game.call("_input", press)


func _until(condition: Callable, seconds: float) -> void:
	var started := Time.get_ticks_msec()
	while not condition.call() and Time.get_ticks_msec() - started < seconds * 1000.0:
		await process_frame


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout


func _check(ok: bool, what: String) -> bool:
	print(("[day7] ok   " if ok else "[day7] FAIL ") + what)
	if not ok:
		failures += 1
	return ok
