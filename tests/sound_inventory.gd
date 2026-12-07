extends SceneTree

## 最终版收尾：把 12 天里每天实际放了哪些声音记下来（工具，不是测试，不断言）。
## 照 campaign_days 的路子：每天跳过去（第 7 天起用第 6 天赢下来的副光），机器人打到赢，演出一步步跳，
## 再重开一次、什么都不做打到输。每一帧把新的规则事件和声音请求（SoundDirector.Log，已经过 0.1 秒同名限流）记一行。
## 用法：godot --headless --path . --script res://tests/sound_inventory.gd -- <输出文件>
## 输出每行：「第 n 天 | 阶段 | 游戏秒 | 事件 | 声音」。

var game: Node
var hud: Control
var bot: Node
var lines: PackedStringArray = []
var day := 0
var part := ""


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var path: String = args[0] if args.size() > 0 else "user://sound_inventory.txt"
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	_take()   # whatever the start played
	lines.append("启动 | %s" % ", ".join(game.call("SoundLog")))
	game.call("ClearSoundLogForTest")

	for d in range(1, 13):
		day = d
		part = "开局"
		if d >= 7:
			bot.call("LoadLateOpening", game, d)
		else:
			game.call("JumpToDayForTest", d)
		await _frames(3)
		_take()
		if d == 7:
			part = "转灯"
			var started := Time.get_ticks_msec()
			while not game.call("StoryRunningForTest") and Time.get_ticks_msec() - started < 15000:
				await process_frame
				_take()
			await _story()
		if d >= 7:
			# 破顶期：按一下 Q（灯固定）和暂停（不能暂停），听拒绝的声音
			part = "按键"
			game.call("PressKeyForTest", "Q")
			await _frames(2)
			hud.get_node("Pause").pressed.emit()   # 开始
			await _frames(2)
			_take()
		part = "游玩"
		bot.call("Begin")
		var guard := 0
		while game.call("StatusForTest") == "Playing" and guard < 600:
			bot.call("Play", game, 0.5)
			guard += 1
			await process_frame
			_take()
		await _wait(0.9)
		_take()
		part = "结籽演出"
		var show_started := Time.get_ticks_msec()
		while game.call("SeedShowRunningForTest") and Time.get_ticks_msec() - show_started < 8000:
			await process_frame
			_take()
		await _story()
		part = "结算"
		await _wait(0.8)
		_take()
		if d == 12:
			continue
		part = "重开"
		hud.get_node("Restart").pressed.emit()
		await _frames(3)
		_take()
		if d == 7:
			part = "重开·转灯"
			var started2 := Time.get_ticks_msec()
			while not game.call("StoryRunningForTest") and Time.get_ticks_msec() - started2 < 15000:
				await process_frame
				_take()
			await _story()
		part = "不动到输"
		if game.call("StatusForTest") == "Playing":
			game.call("AdvanceForTest", 140.0)
		await _wait(0.9)
		_take()
	var f := FileAccess.open(path, FileAccess.WRITE)
	f.store_string("\n".join(lines) + "\n")
	f.close()
	print("sound inventory: %d lines -> %s" % [lines.size(), path])
	quit(0)


## Skip a running story one step at a time, writing each step's caption and its sounds.
func _story() -> void:
	var steps := 0
	while game.call("StoryRunningForTest") and steps < 12:
		var caption: String = game.call("StoryCaptionForTest")
		part = "演出「%s」" % caption.replace("\n", " / ")
		await _wait(0.3)
		_take()
		game.call("SkipStoryForTest")
		await _frames(2)
		_take()
		steps += 1


func _take() -> void:
	var events: Array = game.call("EventLog")
	var sounds: Array = game.call("SoundLog")
	if events.is_empty() and sounds.is_empty():
		return
	lines.append("第 %d 天 | %s | %.1f | %s | %s" % [day, part, game.call("ElapsedSeconds"), ", ".join(events), ", ".join(sounds)])
	game.call("ClearEventLogForTest")
	game.call("ClearSoundLogForTest")


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout
