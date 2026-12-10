extends SceneTree

## Every day of the campaign in the chamber scene, through the debug jump (跳到第 N 天):
## the planning bot (tests/godot/CampaignBot.cs) plays it to a win, then the day is played again
## doing nothing and must be lost. Day 6's win shows the experiment log, day 11's the first sight of
## the lamp, day 12's the ending. Set ONE_BEAM_DAYS_CAPTURE to a folder to save PNGs (needs a window).

var game: Node
var hud: Control
var bot: Node
var capture_dir: String
var normal_pose: Transform3D


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	capture_dir = OS.get_environment("ONE_BEAM_DAYS_CAPTURE")
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	normal_pose = root.get_camera_3d().transform
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	var reward_total := hud.get_node("Result").find_child("Total", true, false) as Control

	for day in range(1, 13):
		if day >= 7:
			bot.call("LoadLateOpening", game, day)
		else:
			game.call("JumpToDayForTest", day)
		await _frames(2)
		if not _check(game.call("DayForTest") == day, "jumped to day %d" % day):
			return
		if day == 7 and not await _finish_turning():
			return
		normal_pose = root.get_camera_3d().transform
		bot.call("Begin")
		bot.call("Play", game, 40.0 if day < 7 else 10.0)
		await _wait(0.6)
		await _capture("d%02d-play.png" % day)
		bot.call("Play", game, 400.0)
		await _wait(0.9)
		# 结籽演出（变异种子 3 秒、花苞变种子 1.2 秒）播完才出结算卡。
		# 迭代 14: real time with a cap, not 400 frames (only ~2.9 s at headless ~140 frames a second, shorter than the 3 s show).
		var show_started := Time.get_ticks_msec()
		while game.call("SeedShowRunningForTest") and Time.get_ticks_msec() - show_started < 8000:
			await process_frame
		await _frames(2)
		if not _check(game.call("StatusForTest") == "Won", "day %d is won by the bot (%s)" % [day, (hud.get_node("Score") as Label).text]):
			return
		if day == 6:
			if not _check(game.call("StoryRunningForTest") and game.call("StoryCaptionForTest") == "实验成功！" and not (hud.get_node("Result") as Control).visible, "day 6 ends with the experiment log before its result"):
				return
			game.call("SkipStoryForTest")
			await _frames(2)
			if not _check(not game.call("StoryRunningForTest") and (hud.get_node("Result") as Control).visible and game.call("ClockTextForTest") == "24:00", "day 6 ends at midnight with its regular result"):
				return
			hud.get_node("Result").find_child("Next", true, false).pressed.emit()
			await _frames(2)
			if not _check(game.call("DayForTest") == 7, "normal day-six result advances to day seven"):
				return
			# 追加版: won day 6 → the whole day-7 show, opening as if it were still the experiment (tests/day7_show.gd plays it through).
			if not _check(game.call("Day7ShowPartForTest") == "normal" and game.call("Day7MaskedForTest") and game.call("JournalTitleForTest").begins_with("实验日志"), "day seven from day six opens the whole show"):
				return
			game.call("SkipDay7ShowForTest")
			await _frames(2)
			if not _check(game.call("ClockTextForTest") == "00:00" and not game.call("StoryRunningForTest") and game.call("Day7ShowPartForTest") == "", "the show ends at day seven setup"):
				return
			hud.get_node("Restart").pressed.emit()
			await _frames(3)
			if not _check(game.call("ClockTextForTest") == "00:00" and not hud.get_node("Speed").disabled, "day-seven retry stays in setup"):
				return
		elif day == 11:
			if not _check(game.call("StoryRunningForTest"), "the last pane shows the lamp first"):
				return
			# 迭代 14: the story is a 1 s flash, then 4.5 s looking up. By now 0.9 s (+ the seed-show / pane wait) has gone,
			# so a blind skip sometimes skipped the look-up itself. Skip only the flash, then watch for the camera going up.
			if game.call("StoryCaptionForTest") == "":
				game.call("SkipStoryForTest")
			await _frames(2)
			var look_started := Time.get_ticks_msec()
			while game.call("StoryRunningForTest") and root.get_camera_3d().transform.basis.z.y >= normal_pose.basis.z.y and Time.get_ticks_msec() - look_started < 3000:
				await process_frame
			if not _check(root.get_camera_3d().transform.basis.z.y < normal_pose.basis.z.y, "camera looks up at the lamp"):
				return
			await _wait(0.5)
			await _capture("d11-lamp.png")
			game.call("SkipStoryForTest")
			await _wait(0.3)
			if not _check(root.get_camera_3d().transform.is_equal_approx(normal_pose), "skipping restores the field camera before the result"):
				return
			await _capture("d11-win.png")
		elif day == 12:
			for i in 9:   # 追加版: eight parts (拉灯与环视) and 「这里是一间实验室。」 before the black screen
				game.call("SkipStoryForTest")
				await _frames(2)
			# 追加版: the camera has gone round the field, so "back" is away from the middle, not +z.
			if not _check(root.get_camera_3d().position.y > normal_pose.origin.y and root.get_camera_3d().position.length() > normal_pose.origin.length(), "ending pulls up and away on skip"):
				return
			if not _check(game.call("EndedForTest"), "day 12 ends the game"):
				return
			await _capture("d12-end.png")
		else:
			if not _check((hud.get_node("Result") as Control).visible, "day %d shows its result" % day):
				return
			if day == 1:
				var points: int = game.call("PointsForTest")
				if not _check(points > 0 and reward_total.visible and reward_total.get_child_count() == 2
						and (reward_total.get_child(0) as Label).text == "获得 %d 奖励点" % points,
						"the first day's winning result highlights the earned points"):
					return
			await _capture("d%02d-win.png" % day)

		# The same day, doing nothing.
		if day == 12:
			continue
		game.call("JumpToDayForTest", day)
		await _frames(2)
		if day == 7 and not await _finish_turning():
			return
		game.call("AdvanceForTest", 140.0)   # 迭代 1: day 11 lasts 135 s
		await _wait(0.9)
		if not _check(game.call("StatusForTest") == "Lost" and (hud.get_node("Result") as Control).visible, "day %d is lost doing nothing" % day):
			return
		if day == 1 and not _check(not reward_total.visible, "the first day's failed result hides the reward total"):
			return
		await _capture("d%02d-lose.png" % day)

	game.call("JumpToDayForTest", 6)
	normal_pose = root.get_camera_3d().transform
	if not _check(root.get_camera_3d().transform.basis.z.y > 0 and not game.call("EndedForTest") and not game.call("StoryRunningForTest"), "jump resets ending and camera"):
		return
	bot.call("Begin")
	bot.call("Play", game, 400.0)
	await _frames(2)
	game.call("SkipStoryForTest")
	await _frames(2)
	if not _check(not game.call("StoryRunningForTest") and game.call("StatusForTest") == "Won" and game.call("DayForTest") == 6, "day six remains on the result until continued"):
		return
	game.call("JumpToDayForTest", 3)
	hud.get_node("Pause").pressed.emit()
	await _frames(4)
	if not _check(not game.call("StoryRunningForTest") and game.call("DayForTest") == 3 and game.call("ElapsedSeconds") > 0, "jump cancels turning and the day 3 clock runs"):
		return
	print("PASS campaign days")
	quit(0)


func _finish_turning() -> bool:
	# 追加版: with the day-7 show on, a jump into day 7 skips its first three parts (no false day, no withering) and
	# plays from the lamp stopping: 「灯慢慢停住了。」, the light going out ring by ring, the sun flower's four lines.
	# 迭代 12: wait on real time, not frames.
	var started := Time.get_ticks_msec()
	while not game.call("StoryRunningForTest") and Time.get_ticks_msec() - started < 15000:
		await process_frame
	if not _check(game.call("Day7ShowPartForTest") == "wake" and not game.call("Day7MaskedForTest"), "a jump into day seven plays no false day"):
		return false
	if not _check(game.call("StoryRunningForTest") and game.call("StoryCaptionForTest") == "灯慢慢停住了。", "day seven starts the turning scene with the lamp, not the experiment log"):
		return false
	for step in 12:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	return _check(game.call("ClockTextForTest") == "00:00" and not game.call("StoryRunningForTest"), "turning ends at day seven setup")


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout


func _capture(name: String) -> void:
	if capture_dir.is_empty():
		return
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(capture_dir.path_join(name))


func _check(ok: bool, what: String) -> bool:
	if not ok:
		push_error("FAIL: " + what)
		quit(1)
	return ok
