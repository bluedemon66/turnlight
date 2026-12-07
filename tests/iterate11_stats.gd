extends SceneTree

## 迭代 11：机器人 12 天统计（只跑规则层）。环境变量 STATS_GAMES（每种打法几局，默认 12）、STATS_OUT（写到哪个文件）。
## 用法：godot --headless --path . --script res://tests/iterate11_stats.gd


func _initialize() -> void:
	var runner: Node = load("res://tests/godot/RuleChecks.cs").new()
	var code: int = runner.call("RunStats", ProjectSettings.globalize_path("res://data"))
	runner.free()
	quit(code)
