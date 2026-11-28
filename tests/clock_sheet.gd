extends SceneTree

## Close-up frames of the top-left 24-hour clock and its moments, stacked into one sheet:
## before start, start, hour roll, 06:00 glow, paused, 21:00 hop, 24:00 flashes.
## Set ONE_BEAM_CLOCK_CAPTURE to a folder to save clock-sheet.png (needs a window).

const CROP := Rect2i(20, 30, 400, 76)
const ZOOM := 2

var game: Node
var hud: Control
var frames: Array[Image] = []
var labels: Array[String] = []


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	var dir := OS.get_environment("ONE_BEAM_CLOCK_CAPTURE")
	change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	await scene_changed
	await _frames(3)
	game = current_scene
	hud = game.get_node("Hud/Root")
	await _shot("开始前　暗")
	_click(hud.get_node("Pause"))
	await _wait(0.12)
	await _shot("开始　由暗变亮")
	await _wait(0.4)
	await _shot("走时　冒号闪")
	game.call("AdvanceForTest", 5.0 - game.call("ElapsedSeconds"))
	await _wait(0.09)
	await _shot("01:00　小时上翻中")
	game.call("AdvanceForTest", 30.0 - game.call("ElapsedSeconds"))
	await _wait(0.2)
	await _shot("06:00　整体亮一下")
	_click(hud.get_node("Pause"))
	await _wait(0.1)
	await _shot("暂停　变暗　冒号不闪")
	_click(hud.get_node("Pause"))
	game.call("AdvanceForTest", 105.0 - game.call("ElapsedSeconds"))
	await _wait(0.15)
	await _shot("21:00　警示色　轻跳")
	game.call("AdvanceForTest", 200.0)
	await _wait(0.33)
	await _shot("24:00　闪（亮）")
	await _wait(0.17)
	await _shot("24:00　闪（暗）")
	await _wait(0.5)
	await _shot("结算")
	if not dir.is_empty():
		_sheet().save_png(dir.path_join("clock-sheet.png"))
	print("PASS clock sheet")
	quit(0)


func _shot(label: String) -> void:
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	if img == null:
		return
	var part := img.get_region(CROP)
	part.resize(CROP.size.x * ZOOM, CROP.size.y * ZOOM, Image.INTERPOLATE_NEAREST)
	frames.append(part)
	labels.append(label)
	print("frame: ", label, "  ", game.call("ClockTextForTest"))


func _sheet() -> Image:
	var w := CROP.size.x * ZOOM
	var h := CROP.size.y * ZOOM
	var cols := 2
	var rows := int(ceil(frames.size() / float(cols)))
	var sheet := Image.create(w * cols, h * rows, false, frames[0].get_format())
	for i in frames.size():
		sheet.blit_rect(frames[i], Rect2i(Vector2i.ZERO, frames[i].get_size()), Vector2i(i % cols * w, i / cols * h))
	return sheet


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout


func _click(control: Control) -> void:
	var point := control.get_global_rect().get_center()
	for down in [true, false]:
		var e := InputEventMouseButton.new()
		e.position = point
		e.global_position = point
		e.button_index = MOUSE_BUTTON_LEFT
		e.pressed = down
		root.push_input(e, true)
