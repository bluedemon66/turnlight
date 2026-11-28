extends SceneTree

## Runs the C# rule checks (tests/domain) inside Godot; see tests/godot/RuleChecks.cs.


func _initialize() -> void:
	var runner: Node = load("res://tests/godot/RuleChecks.cs").new()
	var code: int = runner.call("RunAll", ProjectSettings.globalize_path("res://data"))
	runner.free()
	quit(code)
