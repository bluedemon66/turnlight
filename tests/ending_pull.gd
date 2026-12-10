extends SceneTree

## 追加版（12-07）结尾拉灯与环视（ChamberGame.Ending.cs）。
## 查：五句旁白按顺序出现、退出穹顶那一段没有字（12-09 删了「这里是一间实验室。」）；灯真的降到底、光铺到最远的格；整段里规则层的田一格没变；
## 单击到下一段；连点两下直接到定格（灯和光已经是最后的样子）；黑屏后灯和光还给规则；开关关掉走回原结尾。
## 用法：godot --headless --path . --fixed-fps 60 --script res://tests/ending_pull.gd
## 不读写 user://。
var game: Node
var hud: Control
var bot: Node
var failures := 0
const LINES := ["藤蔓缠住了灯。", "一起拉。", "灯落下来了。", "温暖的光线照亮了每一格。", "这里再也没有黑暗。"]

func _initialize() -> void:
	_run.call_deferred()

func _check(ok: bool, what: String) -> void:
	print("[ending] ", "ok   " if ok else "FAIL ", what)
	if not ok: failures += 1

func _field() -> String:
	var grid: int = game.call("GridForTest")
	var text := ""
	for slot in grid * grid:
		text += "%s:%d:%d|" % [game.call("SpeciesAtForTest", slot), game.call("StageAtForTest", slot), game.call("NodesAtForTest", slot)]
	return text

func _start() -> void:
	bot.call("LoadLateOpening", game, 12)
	for i in 600:
		if not game.call("StoryRunningForTest"): break
		game.call("SkipStoryForTest")
		await process_frame
	hud.get_node("Pause").pressed.emit()
	var column: int = game.call("ColumnForTest")
	var cap: int = game.call("VineCapForTest", column)
	game.call("SetVineForTest", column, 2, cap, 0.0)
	game.call("AdvanceForTest", 0.02)
	for i in 600:
		if game.call("StoryRunningForTest"): break
		await process_frame

func _run() -> void:
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	var grid: int = 0

	# 1. 从头放到退出穹顶那一段（第 9 段，12-09 起没有字）。
	await _start()
	grid = game.call("GridForTest")
	_check(game.call("StoryCaptionForTest") == LINES[0], "the ending opens with 「藤缠住了灯。」")
	var field := _field()
	var seen := []
	var drop_max := 0.0
	var drop_at_pulls := 0.0
	var same := true
	for i in 6000:
		var caption: String = game.call("StoryCaptionForTest")
		if caption != "" and (seen.is_empty() or seen[-1] != caption): seen.append(caption)
		var t: float = game.call("EndingTimeForTest")
		if t >= 0:
			drop_max = max(drop_max, game.call("EndingDropForTest"))
			if t > 9.8 and t < 10.4: drop_at_pulls = game.call("EndingDropForTest")
		if _field() != field: same = false
		if game.call("StoryStepForTest") >= 8: break
		await process_frame
	_check(seen == LINES, "the five lines in order (%s)" % str(seen))
	_check(game.call("StoryCaptionForTest") == "", "leaving the dome: no words (no 「这里是一间实验室。」)")
	_check(drop_at_pulls > 0.25 and drop_at_pulls < 0.36, "three pulls bring the lamp part of the way (%.2f)" % drop_at_pulls)
	_check(drop_max > 0.99, "the lamp comes all the way down (%.2f)" % drop_max)
	_check(game.call("EndingFloodForTest", 0) > 0.99 and game.call("EndingFloodForTest", grid * grid - 1) > 0.99, "the light reaches the far corners")
	_check(same, "the rules' field did not change during the ending")
	_check(not game.call("EndedForTest"), "not marked finished before the black screen")
	for i in 2000:
		if game.call("EndedForTest") and game.call("StoryCaptionForTest") != "": break
		await process_frame
	_check(game.call("EndedForTest"), "finished at the black screen")
	_check(game.call("EndingTimeForTest") < 0 and game.call("EndingFloodForTest", 0) == 0.0, "lamp and light given back after the black screen")

	# 2. 单击到下一段；连点两下到定格。
	await _start()
	var step: int = game.call("StoryStepForTest")
	game.call("SkipStoryForTest")
	await process_frame
	_check(game.call("StoryStepForTest") == step + 1, "one click goes to the next part")
	game.call("DoubleClickStoryForTest")
	await process_frame
	await process_frame
	_check(game.call("StoryCaptionForTest") == LINES[4], "a double click jumps to 「这里再也没有黑暗。」 (%s)" % game.call("StoryCaptionForTest"))
	_check(game.call("EndingDropForTest") > 0.99, "there the lamp is down")
	_check(game.call("EndingFloodForTest", grid * grid - 1) > 0.99, "there the light is everywhere")
	_check(_field() == field, "skipping leaves the rules' field as it was")
	game.call("DoubleClickStoryForTest")
	await process_frame
	_check(game.call("StoryCaptionForTest") == LINES[4], "a second double click does not go back or further")

	# 3. 开关关掉：原结尾。
	game.call("SetEndingPullForTest", false)
	await _start()
	var old := []
	for i in 3000:
		var caption: String = game.call("StoryCaptionForTest")
		if caption != "" and (old.is_empty() or old[-1] != caption): old.append(caption)
		if old.size() >= 2: break
		await process_frame
	_check(old.size() >= 2 and old[1] == "灯被拉了下来。" and game.call("EndingTimeForTest") < 0, "switched off: the earlier ending (%s)" % str(old))

	print("[ending] RESULT ", "PASS" if failures == 0 else "FAILED (%d)" % failures)
	quit(0 if failures == 0 else 1)
