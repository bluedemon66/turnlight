extends Node

## 迭代 9：从正常启动走一遍真实流程（标题、引导、结算、存档真的写盘再读回、Esc 菜单、设置、调试跳天）。
## 不是 `-s` 脚本：要作为自动加载跑，游戏才会出标题、读写 user:// 。用法（带窗口，跑完删掉 override.cfg）：
##   在工程目录放一个 override.cfg，内容两行：
##     [autoload]
##     RealFlow="*res://tests/real_flow.gd"
##   godot --path . --fixed-fps 60                 （FLOW_PHASE=1：标题 → 第 1 天引导 → 第 2 天 → 菜单 → 设置 → 标题 → 继续 → 退出）
##   FLOW_PHASE=2 godot --path . --fixed-fps 60    （再启动：标题上有「继续　第 2 天」，继续后是同一块田；再抽查几天）
##   FLOW_PHASE=3 FLOW_SIZE=1920x1080 godot ...    （只拍标题、第 1 天、Esc 菜单、设置，看 UI 跑位；FLOW_FULL=1 切全屏）
## 输出：FLOW_OUT 目录（默认 user://flow）里的 flow.txt 和截图。会写真的 user://save.json、settings.json、guide.json：
## 跑之前把它们挪走，跑完放回去。

var out := ""
var phase := 1
var game: Node
var hud: Control
var shell: Control
var lines: PackedStringArray = []
var failed := false


func _ready() -> void:
	out = OS.get_environment("FLOW_OUT")
	if out == "":
		out = OS.get_user_data_dir() + "/flow"
	DirAccess.make_dir_recursive_absolute(out)
	phase = int(OS.get_environment("FLOW_PHASE")) if OS.get_environment("FLOW_PHASE") != "" else 1
	var size := OS.get_environment("FLOW_SIZE")
	if size != "":
		var wh := size.split("x")
		get_window().size = Vector2i(int(wh[0]), int(wh[1]))
		get_window().move_to_center()
	_run.call_deferred()


func _run() -> void:
	await _frames(5)
	game = get_tree().current_scene
	hud = game.get_node("Hud/Root")
	shell = game.get_node("Shell/Root")
	if phase == 1:
		await _phase_one()
	elif phase == 2:
		await _phase_two()
	else:
		await _phase_sizes()
	_log("RESULT " + ("FAILED" if failed else "OK"))
	_flush()
	get_tree().quit(1 if failed else 0)


# ---- 第一次启动 -------------------------------------------------------------------------------------

func _phase_one() -> void:
	if not _check(game.call("TitleShownForTest"), "正常启动先出标题"):
		return
	await _wait(3.0)
	await _shot("p1-01-title")
	var start := shell.get_node("Title/Menu/Start") as Button
	if not _check(start.visible and start.text == "开始" and not (shell.get_node("Title/Menu/Continue") as Button).visible, "没有存档：第一个按钮是「开始」（%s）" % start.text):
		return
	await _click_control(start)
	await _wait(2.0)
	if not _check(not game.call("TitleShownForTest") and game.call("DayForTest") == 1, "按开始进第 1 天"):
		return
	if not await _until(func(): return game.call("TutorialStepForTest") == "G01" and game.call("TutorialShownForTest"), 600, "第 1 天先问要不要引导"):
		return
	await _wait(0.5)
	await _shot("p1-02-G01")
	var choice := hud.find_child("Choice0", true, false) as Button
	_log("Choice0 在 %s，可见 %s，引导层 %s" % [choice.get_global_rect() if choice else Rect2(), choice.is_visible_in_tree() if choice else false, hud.get_node("Tutorial").get_global_rect()])
	if not _check(choice != null and choice.text.contains("带我走一遍"), "第一项是「带我走一遍」（%s）" % (choice.text if choice else "没有")):
		return
	await _click_control(choice)
	# 12-10 受控引导：真点击、真按键走一遍，每一类步骤里先试一个不被允许的操作。
	if not await _step("G02"):
		await _shot("p1-fail-G02")
		return
	_log("引导版第 1 天：时钟位置「%s」" % game.call("GuideClockTextForTest"))
	await _continue()
	if not await _step("G03"):
		return
	await _click_control(hud.get_node("Seeds"))
	if not await _step("G04"):
		return
	await _click_slot(4)
	await _wait(0.3)
	if not _check(game.call("IsPitEmptyForTest", 4) and game.call("TutorialStepForTest") == "G04", "点错的格子没有反应"):
		return
	await _click_slot(1)
	if not await _step("G05"):
		return
	await _click_slot(0)
	if not await _step("G06"):
		return
	await _continue()
	await _wait(0.3)
	await _click_slot(4)
	await _key(KEY_D)
	if not _check(game.call("TutorialStepForTest") == "G07" and game.call("IsPitEmptyForTest", 4), "没有字的等待里点格子、按键都没有反应"):
		return
	if not await _step("G08", 2400):
		return
	await _shot("p1-03-G08")
	await _continue()
	if not await _step("G09"):
		return
	await _key(KEY_D)
	await _wait(0.3)
	if not _check(game.call("TutorialStepForTest") == "G09", "G09 只认 S"):
		return
	await _key(KEY_S)
	if not await _step("G10a"):
		return
	await _continue()
	if not await _step("G10b"):
		return
	await _continue()
	if not await _step("G11a", 3000):
		return
	await _shot("p1-04-G11a")
	await _continue()
	if not await _step("G11b"):
		return
	await _key(KEY_W)
	if not await _step("G12a", 900):
		return
	await _click_slot(0)
	await _wait(0.3)
	if not _check(game.call("TutorialStepForTest") == "G12a", "G12a 只认 B1"):
		return
	await _click_slot(1)
	if not await _step("G12b"):
		return
	await _continue()
	if not await _step("G13"):
		return
	await _click_control(hud.get_node("Speed"))
	if not await _step("G15", 3600):
		return
	await _shot("p1-05-G15")
	await _continue()
	if not await _step("G16"):
		return
	await _shot("p1-05b-fog-warning")
	await _continue()
	if not await _step("G17", 2400):
		return
	await _shot("p1-05c-yellow")
	await _continue()
	if not await _step("G18"):
		return
	await _continue()
	if not await _step("G20", 3600):
		return
	await _key(KEY_D)
	if not await _step("G22", 2400):
		return
	await _key(KEY_A)
	if not await _step("G24", 2400):
		return
	await _shot("p1-05d-G24")
	var harvest := hud.get_node("Cards").find_child("Harvest", true, false) as Button
	if not _check(harvest != null and harvest.is_visible_in_tree(), "母体的信息卡上有「收割」"):
		return
	await _click_control(harvest)
	if not await _step("G25a"):
		return
	await _click_control(hud.get_node("Seeds"))
	if not await _step("G25b"):
		return
	await _click_slot(1)
	if not await _step("G26"):
		return
	await _continue()
	await _wait(0.5)
	if not _check(game.call("TutorialStepForTest") == "" and game.call("GuideClockTextForTest") == "", "引导走完，时钟回来"):
		return
	_log("引导走完，离结束还剩 %.1f 秒，生机 %s" % [game.call("RemainingForTest"), _vitality()])
	# 把剩下的种子种在亮处，开到 2 倍速，等这一天结束。
	await _sow_all_lit()
	await _set_speed("2×")
	if not await _until(func(): return game.call("StatusForTest") != "Playing", 60 * 200, "第 1 天结束"):
		return
	_log("第 1 天结束：%s，生机 %s" % [game.call("StatusForTest"), _vitality()])
	if not _check(game.call("StatusForTest") == "Won", "第 1 天过关"):
		return
	var next := hud.find_child("Next", true, false) as Button
	if not await _step("G27", 60 * 30):
		return
	await _shot("p1-06-result-G27")
	await _continue()
	if not await _step("G28"):
		return
	await _continue()
	if not await _step("G29"):
		return
	await _click_control(next)
	if game.call("UnlockCardForTest") != "":
		await _wait(1.0)
		await _key(KEY_SPACE)
	if not await _until(func(): return game.call("DayForTest") == 2, 60 * 20, "进入第 2 天"):
		return
	await _skip_story()
	if not await _step("G30", 600):
		return
	await _continue()
	if not await _step("G31"):
		return
	await _click_control(hud.get_node("Shop"))
	if not await _step("G32"):
		return
	await _shot("p1-06b-shop")
	var points_before: int = game.call("PointsForTest")
	await _click_control(hud.get_node("ShopRow/Buy_pansy"))
	if not await _step("G33"):
		return
	if not _check(game.call("PointsForTest") == points_before - 2, "真的买了一颗三色堇（点数 %d → %d）" % [points_before, game.call("PointsForTest")]):
		return
	await _continue()
	await _wait(0.5)
	if not _check(game.call("TutorialStepForTest") == "" and not game.call("TutorialSettingForTest"), "收尾环节走完，设置里的引导自动关了"):
		return
	await _wait(1.0)
	await _shot("p1-07-day2")
	var saved := _read_user("save.json")
	if not _check(saved.contains("\"Day\": 2") or saved.contains("\"Day\":2"), "第 2 天开局写进了 user://save.json"):
		return
	var field2: String = game.call("DayStartJsonForTest")
	_write_file("day2-start.json", field2)

	# Esc 菜单。
	await _key(KEY_ESCAPE)
	await _wait(0.4)
	if not _check(game.call("MenuShownForTest") and not game.call("ClockRunsForTest"), "Esc 打开菜单，第 2 天停表"):
		return
	await _shot("p1-08-menu")
	await _click_control(shell.get_node("PauseMenu").find_child("Settings", true, false))
	await _wait(0.4)
	if not _check(game.call("SettingsShownForTest"), "菜单里点设置"):
		return
	await _shot("p1-09-settings")
	var panel := shell.get_node("Settings") as Control
	var before := _read_user("settings.json")
	# 每一项各改一次再改回。音量条：点到左边四分之一，再点回原值（十档，原值 100 / 80 / 90）。
	# LevelBar 是 C# 类，find_children 认不出类名：按 280 宽的最小尺寸找。
	var bars := panel.find_children("*", "Control", true, false).filter(func(c): return (c as Control).custom_minimum_size.x == 280)
	_log("音量条 %d 根" % bars.size())
	var originals := [1.0, 0.8, 0.9]
	for i in bars.size():
		var bar := bars[i] as Control
		var r := bar.get_global_rect()
		await _click_at(Vector2(r.position.x + r.size.x * 0.25, r.get_center().y))
		await _wait(0.2)
		var mid := _read_user("settings.json")
		var bus := AudioServer.get_bus_index(["Master", "Music", "Effects"][i])
		_log("音量 %d 改小后总线 %s %.1f dB" % [i, AudioServer.get_bus_name(bus), AudioServer.get_bus_volume_db(bus)])
		await _click_at(Vector2(r.position.x + r.size.x * originals[i] - 2, r.get_center().y))
		await _wait(0.2)
		_log("音量 %d：改成 %s → 改回 %s" % [i, _json_values(mid), _json_values(_read_user("settings.json"))])
	for pair in [["Option_low", "Option_auto"], ["Option_high", "Option_auto"], ["Option_medium", "Option_auto"], ["Option_full", "Option_window"]]:
		await _press_option(panel, pair[0], 0)
		await _wait(1.0 if pair[0] == "Option_full" else 0.3)
		if pair[0] == "Option_full":
			_log("全屏后窗口模式 %d、大小 %s" % [DisplayServer.window_get_mode(), DisplayServer.window_get_size()])
			await _shot("p1-10-fullscreen-settings")
		var mid := _read_user("settings.json")
		await _press_option(panel, pair[1], 0)
		await _wait(0.6 if pair[0] == "Option_full" else 0.3)
		_log("%s → %s：%s" % [pair[0], pair[1], _json_values(mid)])
	# 三个开关（开 / 关）：每一行的 Option_off 再 Option_on。
	for row in 3:
		await _press_option(panel, "Option_off", row)
		await _wait(0.2)
		var mid := _read_user("settings.json")
		await _press_option(panel, "Option_on", row)
		await _wait(0.2)
		_log("开关 %d 关 → 开：%s" % [row, _json_values(mid)])
	var after := _read_user("settings.json")
	_log("设置文件改前：%s" % _json_values(before))
	_log("设置文件改回后：%s" % _json_values(after))
	if not _check(after != "" and _json_values(after) == _json_values("{\"Master\":1,\"Music\":0.8,\"Effects\":0.9,\"Quality\":\"auto\",\"Look\":\"\",\"Fullscreen\":false,\"Tutorial\":true,\"Hints\":true,\"CodexPopup\":true,\"Difficulty\":\"normal\"}"), "设置每项改回后写盘的值和默认一样"):
		return
	await _click_control(panel.find_child("Back", true, false))
	await _wait(0.4)
	if not _check(not game.call("SettingsShownForTest") and game.call("MenuShownForTest"), "返回到菜单"):
		return
	await _click_control(shell.get_node("PauseMenu").find_child("ToTitle", true, false))
	await _wait(2.0)
	if not _check(game.call("TitleShownForTest"), "回到标题"):
		return
	var cont := shell.get_node("Title/Menu/Continue") as Button
	await _shot("p1-11-title-continue")
	if not _check(cont.visible and cont.text.contains("第 2 天"), "标题上有「继续　第 2 天」（%s）" % cont.text):
		return
	await _click_control(cont)
	await _wait(2.0)
	if not _check(not game.call("TitleShownForTest") and game.call("DayForTest") == 2 and game.call("ElapsedSeconds") == 0.0, "继续回到第 2 天开局"):
		return
	if not _check(game.call("DayStartJsonForTest") == field2, "继续读回的田和存的一样"):
		return
	await _shot("p1-12-continued")
	_log("第一次启动走完；关掉游戏")


# ---- 再启动 -----------------------------------------------------------------------------------------

func _phase_two() -> void:
	if not _check(game.call("TitleShownForTest"), "再启动先出标题"):
		return
	await _wait(3.0)
	await _shot("p2-01-title")
	var cont := shell.get_node("Title/Menu/Continue") as Button
	if not _check(cont.visible and cont.text.contains("第 2 天"), "再启动后标题上有「继续　第 2 天」（%s）" % cont.text):
		return
	var guide := _read_user("guide.json")
	_log("guide.json：%s" % guide)
	await _click_control(cont)
	await _wait(2.0)
	if not _check(game.call("DayForTest") == 2 and game.call("ElapsedSeconds") == 0.0, "继续进第 2 天开局"):
		return
	var expected := FileAccess.get_file_as_string(out + "/day2-start.json")
	if not _check(expected != "" and game.call("DayStartJsonForTest") == expected, "关掉再开，读回的田和第一次存的一样"):
		return
	await _shot("p2-02-day2")
	# 抽查几天：Ctrl+数字跳天，开着跑 20 秒（第 6 天过一次第 7 天的转折）。
	for day in [3, 5, 6, 8, 12]:
		await _jump(day)
		await _shot("p2-day%02d-open" % day)
		await _run_day(20.0)
		await _shot("p2-day%02d-20s" % day)
		_log("第 %d 天：状态 %s，时间 %.1f，生机 %s，提示「%s」" % [day, game.call("StatusForTest"), game.call("ElapsedSeconds"), _vitality(), game.call("HintForTest")])
		if day == 8:
			await _click_control(hud.get_node("Shop"))
			await _wait(0.5)
			await _shot("p2-day08-shop")
			await _click_control(hud.get_node("Shop"))
		if day == 6:
			# 追加版：第 7 天的整段演出（像第 6 天过关进来那样：看似正常 → 失效 → 枯 → 跳过），然后照常跑 20 秒。
			await _day7_show()
			await _shot("p2-day07-open")
			await _run_day(20.0)
			await _shot("p2-day07-20s")
			_log("第 7 天：状态 %s，时间 %.1f，生机 %s，转折 %s" % [game.call("StatusForTest"), game.call("ElapsedSeconds"), _vitality(), game.call("StoryCaptionForTest")])
	# 菜单开着按跳天：菜单应当一起关掉。
	await _key(KEY_ESCAPE)
	await _wait(0.3)
	await _key(KEY_3, true)
	await _wait(0.5)
	_log("菜单开着按 Ctrl+3：菜单 %s，第 %d 天，表在走 %s" % [game.call("MenuShownForTest"), game.call("DayForTest"), game.call("ClockRunsForTest")])
	_check(not game.call("MenuShownForTest"), "跳天时菜单关掉")


## 追加版：第 7 天开局的演出，真的按键、真的点：第 1 段挪一下光，点「开始」；失效后按键、点商店；枯的时候连点两下跳过。
func _day7_show() -> void:
	game.call("StartDay7ShowForTest", 3, 3)
	await _wait(1.0)
	_check(game.call("Day7ShowPartForTest") == "normal" and game.call("JournalTitleForTest") == "实验日志 · 第 7 天　复测" and game.call("PlantNameForTest", "sun") == "光源母体", "第 7 天先和前六天一样（实验日志、光源母体）")
	await _shot("p2-day07-show1-normal")
	await _key(KEY_A)
	await _wait(0.4)
	_check(game.call("ShowLampForTest") == Vector2(2, 3), "第 1 段光还能挪")
	await _click_control(hud.get_node("Pause"))
	await _wait(3.6)
	await _key(KEY_D)
	await _wait(0.3)
	await _click_control(hud.get_node("Shop"))
	await _wait(0.2)
	await _shot("p2-day07-show2-failing")
	var state_before: String = game.call("RuleStateForTest")
	await _until(func(): return game.call("Day7ShowPartForTest") == "wither", 600, "失效后自己进到枯的那一段")
	await _wait(5.0)
	await _shot("p2-day07-show3-wither")
	_check(game.call("RuleStateForTest") == state_before, "枯只是画面，规则层没动")
	var point := get_viewport().get_visible_rect().size * 0.5
	await _click_at(point)
	await _click_at(point)
	await _wait(0.5)
	if game.call("Day7ShowPartForTest") != "":
		_log("连点两下没跳过（这台机器两下之间超过 0.4 秒？），改用测试跳过")
		game.call("SkipDay7ShowForTest")
		await _wait(0.5)
	_check(game.call("Day7ShowPartForTest") == "" and game.call("JournalTitleForTest").begins_with("植物日记") and game.call("RuleStateForTest") == state_before, "跳过演出后是第 7 天的开局（植物日记），规则层不变")


# ---- 别的窗口大小 -----------------------------------------------------------------------------------

func _phase_sizes() -> void:
	var tag := OS.get_environment("FLOW_TAG")
	if OS.get_environment("FLOW_FULL") == "1":
		DisplayServer.window_set_mode(DisplayServer.WINDOW_MODE_FULLSCREEN)
		await _wait(1.0)
	_log("%s：窗口 %s，模式 %d，视口 %s" % [tag, DisplayServer.window_get_size(), DisplayServer.window_get_mode(), get_viewport().get_visible_rect().size])
	await _wait(3.0)
	# 标题的帧率（不带 --fixed-fps 跑时才有意义）。
	var t0 := Time.get_ticks_msec()
	await _frames(120)
	_log("%s：标题 120 帧用了 %.1f 秒（约 %.1f 帧/秒）" % [tag, (Time.get_ticks_msec() - t0) / 1000.0, 120000.0 / max(1, Time.get_ticks_msec() - t0)])
	await _shot("%s-title" % tag)
	game.call("OpenSettingsForTest")
	await _wait(0.5)
	await _shot("%s-title-settings" % tag)
	await _key(KEY_ESCAPE)
	await _jump(1)
	await _wait(1.5)
	await _shot("%s-day1" % tag)
	await _jump(12)
	await _wait(3.0)
	await _shot("%s-day12" % tag)
	await _key(KEY_ESCAPE)
	await _wait(0.4)
	await _shot("%s-day12-menu" % tag)
	await _key(KEY_ESCAPE)


# ---- 小工具 -----------------------------------------------------------------------------------------

func _jump(day: int) -> void:
	var key: int
	if day <= 9:
		key = KEY_0 + day
	elif day == 10:
		key = KEY_0
	elif day == 11:
		key = KEY_MINUS
	else:
		key = KEY_EQUAL
	await _key(key, true)
	await _wait(0.5)
	await _skip_story()
	await _wait(2.0)


## 开着跑：按开始（空格不行时点暂停按钮那一格），演出一出就跳过。
func _run_day(seconds: float) -> void:
	var t := 0.0
	var waited := 0.0
	while t < seconds and waited < 60.0:
		# 第 7 天开局灯在转，转完才能按「开始」：没走就隔一会儿再按一次。
		if not game.call("ClockRunsForTest") and game.call("StatusForTest") == "Playing" and fmod(waited, 2.0) < 0.01:
			await _click_control(hud.get_node("Pause"))
		await _wait(0.5)
		waited += 0.5
		if game.call("ClockRunsForTest"):
			t += 0.5
		if game.call("StoryRunningForTest"):
			await _wait(1.5)
			game.call("SkipStoryForTest")


func _skip_story() -> void:
	for i in 20:
		if not game.call("StoryRunningForTest"):
			return
		await _wait(1.0)
		game.call("SkipStoryForTest")
		await _wait(0.3)


func _set_speed(text: String) -> void:
	var speed := hud.get_node("Speed") as Button
	for i in 4:
		if speed.text == text:
			return
		await _click_control(speed)
		await _wait(0.1)


func _sow_all_lit() -> void:
	for i in 9:
		if game.call("SeedsForTest") <= 0:
			return
		if game.call("IsSlotLit", i) and game.call("IsPitEmptyForTest", i):
			await _click_control(hud.get_node("Seeds"))
			await _wait(0.1)
			await _click_slot(i)
			await _wait(0.2)
			_log("种在 %d" % i)


func _vitality() -> String:
	return (hud.get_node("Score") as Label).text if hud.has_node("Score") else "?"   # 最终版：右上角生机的节点叫 Score


func _lit_empty() -> Array:
	var cells := []
	for i in 9:
		if game.call("IsSlotLit", i) and game.call("IsPitEmptyForTest", i):
			cells.append(i)
	return cells


func _step(id: String, frames := 600) -> bool:
	var ok := await _until(func(): return game.call("TutorialStepForTest") == id and game.call("TutorialShownForTest"), frames, "引导到 %s（现在 %s）" % [id, game.call("TutorialStepForTest")])
	if ok:
		await _wait(0.4)
		_log("引导 %s：%s" % [id, game.call("TutorialTextForTest")])
	return ok


func _press_option(panel: Control, name: String, index: int) -> void:
	var found := panel.find_children(name, "Button", true, false)
	if index < found.size():
		await _click_control(found[index])
	else:
		_log("没找到 %s #%d" % [name, index])


## 屏幕上找这一格（逐点问 SlotAtScreenForTest），点它的中心。
func _click_slot(slot: int) -> void:
	var size := get_viewport().get_visible_rect().size
	var sum := Vector2.ZERO
	var n := 0
	for y in range(80, int(size.y) - 90, 8):
		for x in range(60, int(size.x) - 60, 8):
			if game.call("SlotAtScreenForTest", Vector2(x, y)) == slot:
				sum += Vector2(x, y)
				n += 1
	if n == 0:
		_log("屏幕上找不到格子 %d" % slot)
		return
	await _click_at(sum / n)


func _click_control(node: Node) -> void:
	var c := node as Control
	if c == null or not c.is_visible_in_tree():
		_log("点不了：%s" % (node.name if node else "null"))
		return
	await _click_at(c.get_global_rect().get_center())


## 引导框外的空处（左上角下面一点）。
# 12-10: a reading step goes on with any key (not a click); wait out the 0.4 s guard first.
func _continue() -> void:
	await _wait(0.6)
	await _key(KEY_Z)


func _click_free() -> void:
	await _click_at(Vector2(30, 200))


func _click_at(point: Vector2) -> void:
	var motion := InputEventMouseMotion.new()
	motion.position = point
	motion.global_position = point
	get_viewport().push_input(motion, true)
	for down in [true, false]:
		var e := InputEventMouseButton.new()
		e.position = point
		e.global_position = point
		e.button_index = MOUSE_BUTTON_LEFT
		e.button_mask = MOUSE_BUTTON_MASK_LEFT if down else 0
		e.pressed = down
		get_viewport().push_input(e, true)
		await _frames(2)


func _key(code: int, ctrl := false) -> void:
	for down in [true, false]:
		var e := InputEventKey.new()
		e.keycode = code
		e.physical_keycode = code
		e.ctrl_pressed = ctrl
		e.pressed = down
		get_viewport().push_input(e, true)
		await _frames(2)


func _until(condition: Callable, frames: int, text: String) -> bool:
	for i in frames:
		if condition.call():
			return true
		await get_tree().process_frame
	return _check(false, text)


func _read_user(name: String) -> String:
	var path := "user://" + name
	return FileAccess.get_file_as_string(path) if FileAccess.file_exists(path) else ""


func _json_values(text: String) -> String:
	var data = JSON.parse_string(text) if text != "" else null
	if data == null:
		return "（没有文件）"
	var keys: Array = data.keys()
	keys.sort()
	var parts := []
	for k in keys:
		var v = data[k]
		parts.append("%s=%s" % [k, ("%.1f" % v) if v is float else str(v)])
	return " ".join(parts)


func _write_file(name: String, text: String) -> void:
	var f := FileAccess.open(out + "/" + name, FileAccess.WRITE)
	f.store_string(text)


func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	get_viewport().get_texture().get_image().save_png("%s/%s.png" % [out, stem])


func _wait(seconds: float) -> void:
	await _frames(int(seconds * 60))


func _frames(count: int) -> void:
	for i in count:
		await get_tree().process_frame


func _log(text: String) -> void:
	print("[flow] " + text)
	lines.append(text)


func _flush() -> void:
	var f := FileAccess.open("%s/flow-phase%d%s.txt" % [out, phase, OS.get_environment("FLOW_TAG")], FileAccess.WRITE)
	f.store_string("\n".join(lines) + "\n")


func _check(ok: bool, text: String) -> bool:
	_log(("ok   " if ok else "FAIL ") + text)
	if not ok:
		failed = true
	return ok
