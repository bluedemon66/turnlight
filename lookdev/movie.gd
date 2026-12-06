extends SceneTree
## 离线逐帧渲染成 60 帧的视频（不受本机帧率影响）：
## godot --path . --fixed-fps 60 --write-movie <out.avi> -s res://lookdev/movie.gd -- --seconds=7.5
var seconds := 7.5
var frames := 0

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--seconds="):
			seconds = float(arg.substr(10))
	var scene: Node = load("res://lookdev/lookdev.gd").new()
	scene.animate = true
	root.add_child(scene)

func _process(_delta: float) -> bool:
	frames += 1
	return frames >= int(seconds * 60.0)
