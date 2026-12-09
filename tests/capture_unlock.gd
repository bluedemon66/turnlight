extends SceneTree

## 12-08 过关解锁卡（ChamberGame.Unlocks.cs、UnlockCard.cs）的截图和一次流程检查。带窗口跑（不要 --headless）：
##   godot --path . -s res://tests/capture_unlock.gd
## ① 七张卡各截一张（1280×720），量正文几行、有没有超出卡的内宽、卡有没有出屏；
## ② 第 1 天机器人过关 → 点「进入第 2 天」→ 出三色堇的卡、还在第 1 天 → 按空格 → 到第 2 天；
##    再跳回第 1 天过关一次 → 点「进入第 2 天」直接到第 2 天，不再出卡。
## 每项打印「解锁卡: 过/不过 …」。图存到 docs/ui-mockup/iterate/final2/解锁卡/（总览图另拼）。不写盘（guide 只在内存里）。
var directory := "res://docs/ui-mockup/iterate/final2/解锁卡/"
var game: Node
var hud: Control
var bot: Node
var failures := 0
const DAYS := [1, 2, 3, 4, 5, 8, 11]

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(directory))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)
	game.call("SetUnlocksForTest", true)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	DisplayServer.window_set_size(Vector2i(1280, 720))
	await _wait(0.6)
	await _cards()
	await _flow()
	print("解锁卡: 结束，不过 %d 项" % failures)
	quit(1 if failures > 0 else 0)

func _cards() -> void:
	var unlock := hud.find_child("UnlockCard", true, false) as Control
	var card := unlock.get_node("Card") as Control
	var i := 0
	for day in DAYS:
		i += 1
		if day >= 7:
			bot.call("LoadLateOpening", game, day)
		else:
			game.call("JumpToDayForTest", day)
		await _wait(0.8)
		_check(game.call("ShowUnlockForTest", day), "第 %d 天的卡有配置" % day)
		await _wait(0.45)   # the 0.25 s appear, and a little drift of the mist
		var id: String = game.call("UnlockCardForTest")
		var inner := card.size.x - 96.0
		var widest := 0.0
		for name in ["Eyebrow", "Name"]:
			var label := card.find_child(name, true, false) as Label
			widest = maxf(widest, label.get_minimum_size().x)
		var body := card.find_child("Body", true, false) as Label
		var lines := body.get_line_count()
		var fits := body.size.x <= inner + 0.5 and body.get_visible_line_count() == lines and body.size.y >= body.get_minimum_size().y - 0.5
		var on_screen := Rect2(Vector2.ZERO, Vector2(1280, 720)).encloses(card.get_global_rect())
		_check(widest <= inner + 0.5 and fits and lines >= 2 and lines <= 4, "%s：标题最宽 %.0f、正文 %d 行（宽 %.0f / 内宽 %.0f，高 %.0f），卡 %s" % [id, widest, lines, body.size.x, inner, body.size.y, card.size])
		_check(on_screen and is_equal_approx(card.scale.x, 1.0), "%s：卡在屏内（%s）、动效已停" % [id, card.get_global_rect()])
		print("解锁卡: %s 文字 %s" % [id, game.call("UnlockTextForTest")])
		await _shot("%d-%s" % [i, id])
		await _press()
		await _wait(0.2)
		_check(game.call("UnlockCardForTest") == "", "%s：空格关掉" % id)

func _flow() -> void:
	game.call("JumpToDayForTest", 1)
	await _wait(0.5)
	if not await _win_day_one():
		return
	game.call("ClearSoundLogForTest")
	hud.get_node("Result").find_child("Next", true, false).pressed.emit()
	await _wait(0.1)
	_check(game.call("UnlockCardForTest") == "pansy" and game.call("DayForTest") == 1, "第 1 天过关点「进入第 2 天」：出三色堇的卡，还在第 1 天")
	_check(not (hud.get_node("Result") as Control).visible, "出卡时结算卡收起")
	_check("Q1" in game.call("SoundLog"), "出卡有一声（Q1）")
	await _wait(0.4)
	await _shot("流程-a-第1天过关出卡")
	await _press()
	await _wait(0.4)
	_check(game.call("UnlockCardForTest") == "" and game.call("DayForTest") == 2, "按空格：卡收起、到第 2 天")
	await _shot("流程-b-到第2天")
	game.call("JumpToDayForTest", 1)
	await _wait(0.5)
	if not await _win_day_one():
		return
	hud.get_node("Result").find_child("Next", true, false).pressed.emit()
	await _wait(0.2)
	_check(game.call("UnlockCardForTest") == "" and game.call("DayForTest") == 2, "第二次过第 1 天：不再出卡，直接到第 2 天")

func _win_day_one() -> bool:
	bot.call("Begin")
	bot.call("Play", game, 400.0)
	var until := Time.get_ticks_msec() + 10000
	while Time.get_ticks_msec() < until and not (hud.get_node("Result") as Control).visible:
		await process_frame
	var ok: bool = game.call("StatusForTest") == "Won" and (hud.get_node("Result") as Control).visible
	_check(ok, "机器人过了第 1 天，结算卡出来")
	return ok

func _check(ok: bool, what: String) -> void:
	print("解锁卡: %s %s" % ["过" if ok else "不过", what])
	if not ok: failures += 1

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

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	await process_frame
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path(directory.path_join(stem + ".png")))
