extends SceneTree

## 最终版（12-07）：声音按 12 天版（docs/ui-mockup/iterate/final/声音12天版.md）。替换 11-29 的 10 天版。
## 实验期第 1～6 天、破顶期第 7～11 天、缠灯和结局第 12 天。查的是 SoundDirector.Log（请求，已过 0.1 秒同名限流），
## 不是听感——声音没有人听过。
## 用法：godot --headless --path . --script res://tests/sound_days.gd

var game: Node
var hud: Control
var shell: Control
var bot: Node


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	shell = game.get_node("Shell/Root")
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	var log: Array

	# ---- 实验期：第 1 天 ----
	game.call("JumpToDayForTest", 1)
	await _frames(2)
	if not _check(game.call("SoundExperimentForTest") and not game.call("SoundLog").has("loop+A3"), "day 1: experiment sounds (A2 on), no A3 room"):
		return
	# Esc 菜单翻页（F2），设置里点一项是按键（F1），返回 F3。
	game.call("ClearSoundLogForTest")
	game.call("PressKeyForTest", "Escape")
	await _frames(2)
	(shell.find_children("Settings", "Button", true, false)[0] as Button).pressed.emit()
	await _frames(2)
	(shell.find_child("Option_auto", true, false) as Button).pressed.emit()
	await _frames(2)
	(shell.find_children("Back", "Button", true, false)[0] as Button).pressed.emit()
	await _frames(2)
	game.call("PressKeyForTest", "Escape")
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.has("F2") and log.has("F1") and log.has("F3"), "menu: F2 opening, F1 on a settings key, F3 closing (%s)" % [log]):
		return
	# 重来（实验期）是录像带倒回 E7。
	game.call("ClearSoundLogForTest")
	hud.get_node("Restart").pressed.emit()
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.has("E7") and not log.has("E7b"), "restart on day 1 plays E7"):
		return

	# ---- 第 2 天：任务丢了，很轻的一声 M2 ----
	game.call("JumpToDayForTest", 2)
	await _frames(2)
	hud.get_node("Pause").pressed.emit()   # 开始
	await _frames(2)
	var dark := -1
	for i in 9:   # 第 2 天是 3×3
		if game.call("IsPitEmptyForTest", i) and not game.call("IsSlotLit", i):
			dark = i
			break
	if not _check(dark >= 0, "day 2 has a dark empty pit"):
		return
	game.call("SetPlantForTest", dark, 1, 0.0, 89.5, true, 0)
	game.call("ClearSoundLogForTest")
	game.call("AdvanceForTest", 1.0)
	await _frames(3)
	log = game.call("SoundLog")
	if not _check(log.has("C5") and log.has("M2"), "day 2: a death plays C5 and the lost task its pencil stroke M2 (%s)" % [log]):
		return

	# ---- 第 3 天：三色堇换型 M1，同一种声音不叠 ----
	game.call("JumpToDayForTest", 3)
	await _frames(2)
	game.call("ClearSoundLogForTest")
	bot.call("Begin")
	var heard_turn := false
	var most_turn := 0
	for k in 120:
		bot.call("Play", game, 1.0)
		await process_frame
		most_turn = max(most_turn, int(game.call("SoundsPlayingForTest", "M1")))
		if game.call("SoundLog").has("M1"):
			heard_turn = true
		if game.call("StatusForTest") != "Playing":
			break
	if not _check(heard_turn and most_turn <= 1, "day 3: pansies turning play M1, never two at once (most %d)" % most_turn):
		return

	# ---- 第 5 天过关：变异种子 M4；赢了的结算有 E5，达成的任务每条一声 M3 ----
	game.call("JumpToDayForTest", 5)
	await _frames(2)
	game.call("ClearSoundLogForTest")
	bot.call("Begin")
	bot.call("Play", game, 400.0)
	await _frames(3)
	var met: int = game.call("TasksMetForTest")
	await _wait(0.7 + 0.28 * met + 0.4)
	log = game.call("SoundLog")
	if not _check(game.call("StatusForTest") == "Won" and log.has("M4") and log.has("E5"), "day 5 won: the mutant seed (M4) and E5"):
		return
	if not _check(log.count("M3") == met and log.find("E5") < log.find("M3") if met > 0 else not log.has("M3"), "day 5: one M3 per task met after E5 (%d met, %s)" % [met, log]):
		return

	# ---- 第 6 天 → 第 7 天：实验成功 H1、转灯 H2、信号中断 H3、黑屏静音、第 7 天阶段二配乐、阶段切换 M5、A3 ----
	game.call("JumpToDayForTest", 6)
	await _frames(2)
	bot.call("Begin")
	game.call("ClearSoundLogForTest")
	bot.call("Play", game, 400.0)
	await _frames(3)
	var seed_show := Time.get_ticks_msec()
	while game.call("SeedShowRunningForTest") and Time.get_ticks_msec() - seed_show < 8000:
		await process_frame
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(game.call("StoryCaptionForTest") == "实验日志：实验成功。" and log.has("H1") and not log.has("E5"), "day 6: H1 with 「实验成功」, E5 after it"):
		return
	game.call("SkipStoryForTest")
	await _frames(2)
	if not _check(game.call("SoundLog").has("E5"), "day 6: E5 once the story is over"):
		return
	game.call("ClearSoundLogForTest")
	hud.get_node("Result").find_child("Next", true, false).pressed.emit()
	await _frames(3)
	# 追加版：第 6 天过关进第 7 天是整段演出。第 1 段还是阶段一（没有阶段二、没有 A3 房间）；「开始」E1。
	log = game.call("SoundLog")
	if not _check(game.call("Day7ShowPartForTest") == "normal" and not log.has("music 2") and not log.has("loop+A3") and game.call("SoundExperimentForTest"), "day 7 opens looking like days 1–6: stage one, no A3 (%s)" % [log]):
		return
	hud.get_node("Pause").pressed.emit()
	await _frames(2)
	if not _check(game.call("SoundLog").has("E1"), "开始 plays the recording's beep E1"):
		return
	await _until(func(): return game.call("Day7FailStageForTest") >= 1, 4.0)
	game.call("ClearSoundLogForTest")
	for i in 7:
		game.call("PressKeyForTest", "D")
		await _wait(0.15)
	hud.get_node("Shop").pressed.emit()
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.count("N1") == 5 and not log.has("B1") and not log.has("D4") and not log.has("F1"), "dead keys: N1 five times then silence; the shaking button is silent (%s)" % [log]):
		return
	await _until(func(): return game.call("RecTextForTest") == "● AUTO", 6.0)
	if not _check(game.call("SoundLog").has("N2"), "REC → AUTO plays N2"):
		return
	await _until(func(): return game.call("Day7ShowPartForTest") == "wither", 6.0)
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.has("music off") and log.has("loop+A3") and not game.call("SoundExperimentForTest"), "withering: the music fades out, the A3 room stays (%s)" % [log]):
		return
	game.call("ClearSoundLogForTest")
	await _until(func(): return game.call("StoryCaptionForTest") == "灯慢慢停住了。", 14.0)
	await _wait(1.6)
	log = game.call("SoundLog")
	if not _check(log.has("N3") and log.has("H2") and log.has("music 2") and log.has("M5") and log.count("N4") >= 2 and log.count("N4") <= 6, "waking: N3, the lamp stopping (H2), stage two, M5, a quiet N4 per ring (%s)" % [log]):
		return
	if not _check(log.find("N3") < log.find("H2") and log.find("H2") < log.find("N4"), "N3, then H2, then the rings"):
		return
	game.call("SkipDay7ShowForTest")
	await _frames(3)
	if not _check(game.call("DayForTest") == 7 and game.call("Day7ShowPartForTest") == "" and not game.call("SoundExperimentForTest"), "day 7 itself after the show"):
		return
	# 第 7 天起不能暂停：开始以后按钮灰掉，悬停那句和 Esc 菜单一样。
	hud.get_node("Pause").pressed.emit()
	await _frames(2)
	if not _check((hud.get_node("Pause") as Button).disabled and game.call("PauseTooltipForTest") == "没有人会来按下暂停，时间照常在走。", "day 7: pause greyed while the clock runs, with the Esc menu's line"):
		return
	game.call("ClearSoundLogForTest")
	game.call("PressKeyForTest", "E")
	await _frames(2)
	if not _check(game.call("SoundLog").has("B3h"), "day 7: the fixed lamp plays B3h"):
		return
	game.call("ClearSoundLogForTest")
	hud.get_node("Restart").pressed.emit()
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.has("E7b") and not log.has("E7"), "restart from day 7 plays E7b"):
		return

	# ---- 第 7 天赢 → 第 8 天开局 K1（标记的玻璃亮起；上一天结算后也要响）、破顶 K3 再 K4 ----
	bot.call("Begin")
	bot.call("Play", game, 400.0)
	await _wait(1.0)
	if not _check(game.call("StatusForTest") == "Won", "day 7 won by the bot"):
		return
	game.call("ClearSoundLogForTest")
	hud.get_node("Result").find_child("Next", true, false).pressed.emit()
	await _frames(3)
	log = game.call("SoundLog")
	if not _check(game.call("DayForTest") == 8 and log.has("K1"), "day 8 opens with K1 (%s)" % [log]):
		return
	game.call("ClearSoundLogForTest")
	bot.call("Begin")
	bot.call("Play", game, 200.0)
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.has("K3") and not log.has("K4"), "day 8: the glass (K3) comes first"):
		return
	await _wait(0.9)
	log = game.call("SoundLog")
	if not _check(log.find("K3") < log.find("K4") and log.count("K4") == 1, "then the sunlight (K4), once"):
		return

	# ---- 第 11 天：最后一块玻璃，K4 一次，看见灯的演出之后才 E5 ----
	bot.call("LoadLateOpening", game, 11)
	await _frames(2)
	game.call("ClearSoundLogForTest")
	bot.call("Begin")
	bot.call("Play", game, 200.0)
	await _wait(0.9)
	game.call("SkipStoryForTest")
	await _frames(2)
	game.call("SkipStoryForTest")
	await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.count("K4") == 1 and log.has("E5"), "day 11: K4 once, E5 after the lamp is seen"):
		return

	# ---- 第 12 天：阶段三配乐；藤 L1 / L2，缠住灯 L3 一次，拉灯 L4，A3 停了 L5 才起 ----
	game.call("ClearSoundLogForTest")
	bot.call("LoadLateOpening", game, 12)
	await _frames(2)
	if not _check(game.call("SoundLog").has("music 3"), "day 12 brings stage three's music"):
		return
	game.call("ClearSoundLogForTest")
	bot.call("Begin")
	bot.call("Play", game, 300.0)
	await _frames(2)
	for i in 9:   # 追加版: the ending has eight parts before 「这里是一间实验室。」 (it had three)
		game.call("SkipStoryForTest")
		await _frames(2)
	log = game.call("SoundLog")
	if not _check(log.count("L3") == 1 and log.has("L2") and log.has("L1") and log.has("L4"), "day 12: L1 then L2 while climbing, L3 once, L4"):
		return
	if not _check(log.find("loop-A3") >= 0 and log.find("loop-A3") < log.find("loop+L5"), "A3 stops when L5 begins"):
		return
	print("PASS sound days")
	quit(0)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout


func _until(condition: Callable, seconds: float) -> void:
	var started := Time.get_ticks_msec()
	while not condition.call() and Time.get_ticks_msec() - started < seconds * 1000.0:
		await process_frame


func _check(ok: bool, what: String) -> bool:
	if not ok:
		push_error("FAIL: " + what)
		quit(1)
	return ok
