extends SceneTree

## 两段结籽演出的截图（12-07）。带窗口、--fixed-fps 60 运行：
##   godot --path . --fixed-fps 60 -s res://tests/capture_seed_shows.gd
## 第 5 天摆一株三色堇母体和一株别的植物，直接叫 FieldOverlay 的 ShowMutantSeed / ShowBudSeeds。
## 输出到 res://docs/ui-mockup/seed-shows-1207/：mutant-00..14（每 0.2 秒）、bud-00..12（每 0.1 秒）。
const DIRECTORY := "res://docs/ui-mockup/seed-shows-1207"
var saved := 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIRECTORY))
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	var game := current_scene
	game.call("JumpToDayForTest", 5)
	await _frames(4)
	for frame in 600:
		if not game.call("StoryRunningForTest"):
			break
		game.call("SkipStoryForTest")
		await process_frame
	var overlay: Node = game.find_child("Overlay", true, false)
	var slot: int = game.call("SlotAtScreenForTest", Vector2(640, 400))
	game.call("SetPlantForTest", slot, 3, 0.0, 0.0, false, 0)
	game.call("SetSpeciesAtForTest", slot, "pansy")
	game.call("SetPlantForTest", slot + 1, 3, 0.0, 0.0, false, 0)
	game.call("SetSpeciesAtForTest", slot + 1, "sunbloom")
	game.call("SetBudsForTest", slot + 1, 2)
	# 旁边放一颗刚种下的阳光花种子：场上应是变异种子的图。
	game.call("SetPlantForTest", slot - 1, 0, 0.0, 0.0, false, 0)
	game.call("SetSpeciesAtForTest", slot - 1, "sunbloom")
	await _frames(90)
	print("overlay %s slot %d" % [overlay, slot])
	overlay.call("ShowMutantSeed", slot, Vector2(64, 667))
	for i in 15:
		await _frames(12)
		await _shot("mutant-%02d" % i)
	await _frames(30)
	overlay.call("ShowBudSeeds", slot + 1)
	for i in 13:
		await _frames(6)
		await _shot("bud-%02d" % i)
	print("seed shows capture: %d PNG" % saved)
	quit(0)

func _frames(count: int) -> void:
	for i in count:
		await process_frame

func _shot(name: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(ProjectSettings.globalize_path("%s/%s.png" % [DIRECTORY, name]))
	saved += 1
