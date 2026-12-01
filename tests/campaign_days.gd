extends SceneTree

## Every day of the campaign in the chamber scene, through the debug jump (跳到第 N 天):
## the planning bot (tests/godot/CampaignBot.cs) plays it to a win, then the day is played again
## doing nothing and must be lost. Day 6's win runs the turning scene, day 9's the first sight of
## the lamp, day 10's the ending. Set ONE_BEAM_DAYS_CAPTURE to a folder to save PNGs (needs a window).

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

	for day in range(1, 11):
		game.call("JumpToDayForTest", day)
		await _frames(2)
		if not _check(game.call("DayForTest") == day, "jumped to day %d" % day):
			return
		bot.call("Begin")
		bot.call("Play", game, 40.0 if day < 7 else 10.0)
		await _wait(0.6)
		await _capture("d%02d-play.png" % day)
		bot.call("Play", game, 400.0)
		await _wait(0.9)
		if not _check(game.call("StatusForTest") == "Won", "day %d is won by the bot" % day):
			return
		if day == 6:
			# 转折: no result card; the scene runs and ends on day 7.
			if not _check(game.call("StoryRunningForTest") and not (hud.get_node("Result") as Control).visible, "day 6 runs the turning scene instead of a result"):
				return
			await _capture("d06-turning-1.png")
			for i in 3:
				game.call("SkipStoryForTest")
				await _frames(2)
			if not _check(game.call("StoryCaptionForTest") == "现在，轮到你了", "the turning scene ends on 「现在，轮到你了」"):
				return
			await _capture("d06-turning-2.png")
			game.call("SkipStoryForTest")
			await _frames(3)
			if not _check(game.call("DayForTest") == 7 and game.call("StatusForTest") == "Playing", "and goes on to day 7"):
				return
		elif day == 9:
			if not _check(game.call("StoryRunningForTest"), "the last pane shows the lamp first"):
				return
			game.call("SkipStoryForTest")
			await _frames(2)
			await _wait(1.6)
			if not _check(root.get_camera_3d().transform.basis.z.y < normal_pose.basis.z.y, "camera looks up at the lamp"):
				return
			await _capture("d09-lamp.png")
			game.call("SkipStoryForTest")
			await _wait(0.3)
			if not _check(root.get_camera_3d().transform.is_equal_approx(normal_pose), "skipping restores the field camera before the result"):
				return
			await _capture("d09-win.png")
		elif day == 10:
			for i in 4:
				game.call("SkipStoryForTest")
				await _frames(2)
			if not _check(root.get_camera_3d().position.y > normal_pose.origin.y and root.get_camera_3d().position.z > normal_pose.origin.z, "ending pulls up and back on skip"):
				return
			if not _check(game.call("EndedForTest"), "day 10 ends the game"):
				return
			await _capture("d10-end.png")
		else:
			if not _check((hud.get_node("Result") as Control).visible, "day %d shows its result" % day):
				return
			await _capture("d%02d-win.png" % day)

		# The same day, doing nothing.
		if day == 10:
			continue
		game.call("JumpToDayForTest", day)
		await _frames(2)
		game.call("AdvanceForTest", 130.0)
		await _wait(0.9)
		if not _check(game.call("StatusForTest") == "Lost" and (hud.get_node("Result") as Control).visible, "day %d is lost doing nothing" % day):
			return
		await _capture("d%02d-lose.png" % day)

	game.call("JumpToDayForTest", 6)
	if not _check(root.get_camera_3d().transform.is_equal_approx(normal_pose) and not game.call("EndedForTest") and not game.call("StoryRunningForTest"), "jump resets ending and camera"):
		return
	bot.call("Begin")
	bot.call("Play", game, 400.0)
	await _frames(2)
	if not _check(game.call("StoryRunningForTest"), "second turning scene starts"):
		return
	game.call("JumpToDayForTest", 3)
	hud.get_node("Pause").pressed.emit()
	await _frames(4)
	if not _check(not game.call("StoryRunningForTest") and game.call("DayForTest") == 3 and game.call("ElapsedSeconds") > 0, "jump cancels turning and the day 3 clock runs"):
		return
	print("PASS campaign days")
	quit(0)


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
