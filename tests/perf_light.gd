extends SceneTree

## 帧率（12-06 画面提升）：第 11 天 7×7 开局，机器人种满后测 6 秒的平均帧率。不要加 --fixed-fps。
var game: Node
var bot: Node

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	for day in [5, 11]:
		if day >= 7:
			bot.call("LoadLateOpening", game, day)
		else:
			game.call("JumpToDayForTest", day)
		for i in 600:
			if not game.call("StoryRunningForTest"):
				break
			game.call("SkipStoryForTest")
			await process_frame
		game.get_node("Hud/Root/Pause").pressed.emit()
		bot.call("Begin")
		bot.call("Play", game, 20.0)
		for i in 60:
			await process_frame
		var start := Time.get_ticks_usec()
		var frames := 0
		while Time.get_ticks_usec() - start < 6000000:
			await process_frame
			frames += 1
		print("day %d: %.1f fps" % [day, frames / ((Time.get_ticks_usec() - start) / 1000000.0)])
	quit(0)
