extends SceneTree

## 最终版（最后修补）：过场旁白字号变大后的检查图。带窗口跑：
##   godot --path . -s res://tests/capture_captions.gd [-- WxH]
## 每天开场（第 1～12 天，开场那一行和过场旁白是两个标签，一起拍下来对照）、第 6 天「实验成功」、第 6→7 天转灯的每一句、
## 第 7 天画面回来、第 11 天破顶、第 12 天结尾的每一句，各拍一帧。图存到 docs/ui-mockup/iterate/final/旁白/（给了 WxH 就放子目录）。
## 另写一份 旁白.txt：每张图上旁白标签的字、字号、标签宽和字的宽、是不是一行。不读写 user://。
var base := "res://docs/ui-mockup/iterate/final/旁白/"
var game: Node
var hud: Control
var bot: Node
var lines: PackedStringArray = []

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() > 0 and "x" in args[0]:
		var wh := args[0].split("x")
		root.size = Vector2i(int(wh[0]), int(wh[1]))
		base = base.path_join(args[0]) + "/"
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	game = current_scene
	hud = game.get_node("Hud/Root")
	game.call("SetAutoQualityForTest", false)
	bot = load("res://tests/godot/CampaignBot.cs").new()
	root.add_child(bot)
	await _wait(1.0)
	lines.append("窗口 %s" % [root.size])

	# 第 1～6 天开场
	for day in range(1, 7):
		game.call("JumpToDayForTest", day)
		await _wait(1.2)
		await _shot("d%02d-开场" % day)
	# 第 6 天过关：实验日志
	game.call("JumpToDayForTest", 6)
	await _wait(0.5)
	bot.call("Begin")
	bot.call("Play", game, 400.0)
	await _until(func(): return game.call("StoryCaptionForTest") == "实验日志：实验成功。", 20.0)
	await _wait(1.0)
	await _shot("d06-实验成功")
	game.call("SkipStoryForTest")
	await _wait(0.5)
	hud.get_node("Result").find_child("Next", true, false).pressed.emit()
	# 第 6→7 天转灯：三句，然后画面回来
	await _until(func(): return game.call("StoryCaptionForTest") == "灯慢慢停住了。", 20.0)
	await _wait(1.5)
	await _shot("d07-转灯1-灯慢慢停住了")
	await _until(func(): return game.call("StoryCaptionForTest") == "信号中断", 8.0)
	await _wait(1.5)
	await _shot("d07-转灯2-信号中断")
	await _until(func(): return game.call("StoryCaptionForTest") == "现在，轮到你了", 8.0)
	await _wait(1.5)
	await _shot("d07-转灯3-现在轮到你了")
	await _until(func(): return game.call("StoryRunningForTest") and game.call("StoryCaptionForTest") == "", 10.0)
	await _wait(0.8)
	await _shot("d07-转灯4-画面回来")
	await _until(func(): return not game.call("StoryRunningForTest"), 10.0)
	await _wait(1.0)
	await _shot("d07-开场")
	# 第 8～12 天开场
	for day in range(8, 13):
		bot.call("LoadLateOpening", game, day)
		for i in 600:
			if not game.call("StoryRunningForTest"):
				break
			game.call("SkipStoryForTest")
			await process_frame
		await _wait(1.2)
		await _shot("d%02d-开场" % day)
	# 第 11 天破顶
	bot.call("LoadLateOpening", game, 11)
	await _wait(0.5)
	bot.call("Begin")
	bot.call("Play", game, 400.0)
	await _until(func(): return game.call("StoryCaptionForTest") == "最后一块玻璃碎了。镜头第一次看见了灯。", 40.0)
	await _wait(2.0)
	await _shot("d11-破顶")
	for i in 10:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	# 第 12 天结尾
	bot.call("LoadLateOpening", game, 12)
	for i in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	await _wait(0.5)
	hud.get_node("Pause").pressed.emit()
	var column: int = game.call("ColumnForTest")
	var cap: int = game.call("VineCapForTest", column)
	game.call("SetVineForTest", column, 2, cap, 0.0)
	game.call("AdvanceForTest", 0.02)
	var ending := [["藤缠住了灯。", "1-藤缠住了灯", 2.5], ["灯被拉了下来。", "2-灯被拉了下来", 1.8], ["光铺满了整个穹顶。", "3-光铺满了整个穹顶", 1.8],
		["镜头拉高：这里是一间实验室。", "4-镜头拉高", 2.0]]
	for e in ending:
		await _until(func(): return game.call("StoryCaptionForTest") == e[0], 20.0)
		await _wait(e[2])
		await _shot("d12-结尾" + e[1])
	await _until(func(): return game.call("StoryCaptionForTest").begins_with("植物日记"), 20.0)
	await _wait(1.5)
	await _shot("d12-结尾5-第一句")
	await _until(func(): var c: String = game.call("StoryCaptionForTest"); return c != "" and not c.begins_with("植物日记"), 20.0)
	await _wait(1.5)
	await _shot("d12-结尾6-第二句")
	await _until(func(): return game.call("StoryCaptionForTest") == "一束光线", 20.0)
	await _wait(3.0)
	await _shot("d12-结尾7-名字")
	var f := FileAccess.open(ProjectSettings.globalize_path(base.path_join("旁白.txt")), FileAccess.WRITE)
	f.store_string("\n".join(lines) + "\n")
	f.close()
	print("captions: %d shots" % (lines.size() - 1))
	quit(0)

func _until(ok: Callable, seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	while Time.get_ticks_msec() < until and not ok.call():
		await process_frame
	if not ok.call():
		lines.append("（等不到：%s）" % [game.call("StoryCaptionForTest")])

func _wait(seconds: float) -> void:
	var until := Time.get_ticks_msec() + int(seconds * 1000)
	await process_frame
	while Time.get_ticks_msec() < until:
		await process_frame

func _shot(stem: String) -> void:
	await RenderingServer.frame_post_draw
	var folder := ProjectSettings.globalize_path(base)
	DirAccess.make_dir_recursive_absolute(folder)
	root.get_texture().get_image().save_png(folder.path_join(stem + ".png"))
	var caption := game.find_child("StoryCaption", true, false) as Label
	var opening := hud.get_node_or_null("Opening") as Label
	var info := "%s：旁白「%s」" % [stem, caption.text if caption else "?"]
	if caption and caption.text != "":
		var font := caption.get_theme_font("font")
		var size := caption.get_theme_font_size("font_size")
		var w := font.get_string_size(caption.text, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x
		info += " 字号 %d 字宽 %.0f 标签 %s 行数 %d" % [size, w, caption.get_global_rect(), caption.get_line_count()]
	if opening and opening.visible and opening.text != "":
		info += "；开场行「%s」" % opening.text
	info += "；中间「%s」" % game.call("StoryCaptionForTest")
	lines.append(info)
