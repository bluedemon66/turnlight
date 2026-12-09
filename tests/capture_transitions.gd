extends SceneTree

## 阶段切换的关键帧（12-07）。带窗口、--fixed-fps 60 运行：
##   godot --path . --fixed-fps 60 -s res://tests/capture_transitions.gd
## 输出到 res://docs/ui-mockup/transitions-1207/：第 6 天的实验期画面；第 7 天灯卡住、黑屏之后镜头降下来的几帧；
## 破顶期第 9、11 天的机位（看后排会不会被顶栏挡）。
const DIRECTORY := "res://docs/ui-mockup/transitions-1207"
var game: Node
var saved := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	game.call("JumpToDayForTest", 6)
	await _frames(40)
	await _shot("1-day6-experiment")
	game.call("JumpToDayForTest", 7)
	await _frames(30)
	await _shot("2-day7-lamp-sticks")
	for i in 1500:
		if game.call("StoryRunningForTest"):
			break
		await process_frame
	# 灯停住、信号中断、「现在，轮到你了」，然后是从黑屏降到新机位的那一段（没有字）。
	for i in 3:
		await _frames(20)
		if i == 2:
			await _shot("3-your-turn")
		game.call("SkipStoryForTest")
	await _frames(2)
	if not (game.call("StoryRunningForTest") and game.call("StoryCaptionForTest") == ""):
		print("FAILED: the phase shift does not follow the black screen")
		quit(1)
		return
	for at in [30, 80, 130]:
		await _frames(50 if at > 30 else 30)
		await _shot("4-shift-%03d" % at)
	for i in 300:
		if not game.call("StoryRunningForTest"):
			break
		await process_frame
	await _frames(30)
	await _shot("5-day7-breakthrough")
	for day in [9, 11]:
		game.call("JumpToDayForTest", day)
		await _frames(40)
		await _shot("6-day%02d-view" % day)
	print("transitions capture: %d PNG" % saved)
	quit(0)

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("%s/%s.png" % [DIRECTORY, stem])
	saved += 1

func _frames(count: int) -> void:
	for i in count:
		await process_frame
