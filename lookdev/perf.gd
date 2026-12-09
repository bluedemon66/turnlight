extends SceneTree
## 逐项关掉，看每一项花多少时间。
func _initialize() -> void:
	_run.call_deferred()

func _fps(label: String) -> void:
	for i in 4:
		await process_frame
	var t0 := Time.get_ticks_usec()
	for i in 12:
		await process_frame
	print("PERF %s: %.1f ms" % [label, (Time.get_ticks_usec() - t0) / 12000.0])

func _run() -> void:
	var scene: Node = load("res://lookdev/lookdev.gd").new()
	root.add_child(scene)
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	for i in 10:
		await process_frame
	await _fps("all")
	var kids := scene.get_children()
	for k in kids:
		if k is SubViewport: k.render_target_update_mode = SubViewport.UPDATE_DISABLED
	await _fps("no code-plant viewports")
	for k in kids:
		if k is CanvasLayer: k.visible = false
	await _fps("+ no post")
	for k in kids:
		if k is WorldEnvironment: k.environment.glow_enabled = false
	await _fps("+ no glow")
	for k in kids:
		if k is MeshInstance3D and k.material_override == scene.beam_mat: k.visible = false
	await _fps("+ no beam volume")
	for k in kids:
		if k is MeshInstance3D and k.material_override is ShaderMaterial and k.material_override.shader.resource_path.ends_with("shadow.gdshader"): k.visible = false
	await _fps("+ no shadows")
	for k in kids:
		if k is MeshInstance3D and k.material_override == scene.floor_mat: k.visible = false
	await _fps("+ no floor")
	for k in kids:
		if k is CPUParticles3D: k.visible = false
	await _fps("+ no dust")
	quit()
