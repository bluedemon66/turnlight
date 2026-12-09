extends Node3D
## 画面验证场景（12-06）：只验证「用代码做光、场景、氛围」能到什么程度，不接玩法。
## 运行：godot --path . --fixed-fps 60 -s res://lookdev/capture.gd

const GRID := 5
const TOP := 9.0
const WARM := Color(1.0, 0.8, 0.52)
const PX := 1.0 / 400.0

var floor_mat: ShaderMaterial
var beam_mat: ShaderMaterial
var dome_mat: ShaderMaterial
var lights: Array = []    # {pos: Vector2, r: Vector2, color: Color, energy, hard, tilt: Vector2, fog}
var plants: Array = []    # {cell, mat, shadow}
var profiles := {}
var code_plants := false
var animate := false
var clock := 0.0
# 演示用的走位：时刻、哪束光、往哪走一格（每格 0.4 秒）
var moves := [[1.0, 0, Vector2(1, 0)], [2.4, 0, Vector2(0, 1)], [3.4, 2, Vector2(-1, 0)], [4.2, 0, Vector2(-1, 0)], [5.4, 0, Vector2(0, -1)], [6.0, 2, Vector2(1, 0)]]
var home: Array = []

func _process(delta: float) -> void:
	if not animate: return
	if home.is_empty():
		for l in lights: home.append(l.pos)
	clock += delta
	for i in lights.size():
		var at: Vector2 = home[i]
		for m in moves:
			if m[1] == i:
				var u := clampf((clock - m[0]) / 0.4, 0.0, 1.0)
				at += m[2] * (u * u * (3.0 - 2.0 * u))
		lights[i].pos = at
	_push()

func _ready() -> void:
	_environment()
	_camera()
	_floor()
	_dome()
	_beams()
	_scene_day5()
	_post()
	_push()

func cell_pos(c: Vector2i) -> Vector2:
	return Vector2(c.x - (GRID - 1) * 0.5, c.y - (GRID - 1) * 0.5)

func _shader(path: String) -> ShaderMaterial:
	var m := ShaderMaterial.new()
	m.shader = load("res://lookdev/%s.gdshader" % path)
	return m

func _environment() -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.008, 0.012, 0.025)
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	env.glow_enabled = true
	env.glow_intensity = 0.9
	env.glow_strength = 1.1
	env.glow_bloom = 0.12
	env.glow_hdr_threshold = 1.05
	env.glow_blend_mode = Environment.GLOW_BLEND_MODE_SCREEN
	var we := WorldEnvironment.new()
	we.environment = env
	add_child(we)

func _camera() -> void:
	var cam := Camera3D.new()
	cam.fov = 42
	cam.position = Vector3(0, 5.3, 5.9)
	add_child(cam)
	cam.look_at(Vector3(0, 0.1, 0.1), Vector3.UP)
	cam.current = true

func _floor() -> void:
	var mesh := PlaneMesh.new()
	mesh.size = Vector2(40, 40)
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	floor_mat = _shader("floor")
	floor_mat.set_shader_parameter("grid_n", float(GRID))
	mi.material_override = floor_mat
	add_child(mi)

func _dome() -> void:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var rings := 6
	var segs := 16
	var radius := Vector3(9.0, 9.5, 12.5)
	var at := func(k: int, j: int) -> Vector3:
		var phi := float(k) / rings * PI * 0.5
		var theta := (j + 0.5 * k) * TAU / segs
		return Vector3(radius.x * cos(phi) * cos(theta), radius.y * sin(phi), radius.z * cos(phi) * sin(theta))
	var bary := [Color(1, 0, 0), Color(0, 1, 0), Color(0, 0, 1)]
	var rng := RandomNumberGenerator.new()
	rng.seed = 7
	for k in rings:
		for j in segs:
			for tri in [[at.call(k, j), at.call(k, j + 1), at.call(k + 1, j)], [at.call(k + 1, j), at.call(k, j + 1), at.call(k + 1, j + 1)]]:
				var r := rng.randf()
				for v in 3:
					st.set_color(bary[v])
					st.set_uv(Vector2(r, 0))
					st.add_vertex(tri[v])
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	dome_mat = _shader("dome")
	dome_mat.set_shader_parameter("height", radius.y)
	mi.material_override = dome_mat
	add_child(mi)

func _beams() -> void:
	var box := BoxMesh.new()
	box.size = Vector3(26, TOP, 26)
	var mi := MeshInstance3D.new()
	mi.mesh = box
	mi.position.y = TOP * 0.5
	beam_mat = _shader("beam")
	beam_mat.set_shader_parameter("top", TOP)
	beam_mat.render_priority = 10
	mi.material_override = beam_mat
	add_child(mi)

func add_light(pos: Vector2, r: Vector2, energy: float, color := WARM, hard := 0.0, tilt := Vector2.ZERO, fog := 0.42) -> Dictionary:
	var l := {pos = pos, r = r, color = color, energy = energy, hard = hard, tilt = tilt, fog = fog}
	lights.append(l)
	_dust(l)
	return l

func _dust(l: Dictionary) -> void:
	var p := CPUParticles3D.new()
	p.amount = int(70 * l.r.x * l.r.y / 0.3)
	p.lifetime = 9.0
	p.preprocess = 9.0
	p.emission_shape = CPUParticles3D.EMISSION_SHAPE_BOX
	p.emission_box_extents = Vector3(l.r.x * 0.8, 1.6, l.r.y * 0.8)
	p.position = Vector3(l.pos.x, 1.6, l.pos.y)
	p.gravity = Vector3(0, -0.01, 0)
	p.direction = Vector3(0.3, -1, 0.1)
	p.spread = 180
	p.initial_velocity_min = 0.01
	p.initial_velocity_max = 0.05
	p.scale_amount_min = 0.5
	p.scale_amount_max = 1.6
	var ramp := Gradient.new()
	ramp.offsets = PackedFloat32Array([0.0, 0.25, 0.7, 1.0])
	ramp.colors = PackedColorArray([Color(1, 1, 1, 0), Color(1, 1, 1, 1), Color(1, 1, 1, 0.8), Color(1, 1, 1, 0)])
	p.color_ramp = ramp
	var quad := QuadMesh.new()
	quad.size = Vector2(0.022, 0.022)
	var dot := GradientTexture2D.new()
	dot.fill = GradientTexture2D.FILL_RADIAL
	dot.fill_from = Vector2(0.5, 0.5)
	dot.fill_to = Vector2(0.5, 0.0)
	var g := Gradient.new()
	g.colors = PackedColorArray([Color(1, 1, 1, 1), Color(1, 1, 1, 0)])
	dot.gradient = g
	dot.width = 32
	dot.height = 32
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
	m.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
	m.vertex_color_use_as_albedo = true
	m.albedo_texture = dot
	m.albedo_color = Color(l.color.r, l.color.g, l.color.b) * 1.6
	m.no_depth_test = true
	quad.material = m
	p.mesh = quad
	add_child(p)
	l.dust = p

func _profile(species: String) -> Dictionary:
	if not profiles.has(species):
		profiles[species] = JSON.parse_string(FileAccess.get_file_as_string("res://art/plants/%s/profile.json" % species))
	return profiles[species]

func add_plant(species: String, key: String, cell: Vector2i, scale := 1.0) -> void:
	var info: Dictionary = _profile(species)[key]
	var tex: Texture2D = load("res://art/plants/%s/%s" % [species, String(info.file).get_file()])
	var size := Vector2(info.size[0], info.size[1])
	var ground := Vector2(info.ground[0], info.ground[1]) if info.has("ground") else Vector2(info.origin[0], info.origin[1])
	_plant_quad(tex, size, ground, cell, scale)

func add_code_pansy(cell: Vector2i, growth := 1.0, form := 0, progress := 0.0, wilt := 0.0) -> Node2D:
	var vp := SubViewport.new()
	vp.size = Vector2i(400, 400)
	vp.transparent_bg = true
	vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	var art: Node2D = load("res://lookdev/pansy_draw.gd").new()
	art.growth = growth; art.form = form; art.progress = progress; art.wilt = wilt
	art.phase = randf() * TAU
	vp.add_child(art)
	add_child(vp)
	_plant_quad(vp.get_texture(), Vector2(400, 400), Vector2(200, 388), cell, 1.35, 0.0)
	return art

func _plant_quad(tex: Texture2D, size: Vector2, ground: Vector2, cell: Vector2i, scale := 1.0, sway := 1.0) -> void:
	var s := PX * scale
	var x0 := -ground.x * s
	var x1 := (size.x - ground.x) * s
	var y1 := ground.y * s
	var y0 := (ground.y - size.y) * s
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var corners := [[Vector3(x0, y1, 0), Vector2(0, 0)], [Vector3(x1, y1, 0), Vector2(1, 0)], [Vector3(x1, y0, 0), Vector2(1, 1)], [Vector3(x0, y0, 0), Vector2(0, 1)]]
	for i in [0, 1, 2, 0, 2, 3]:
		st.set_uv(corners[i][1])
		st.add_vertex(corners[i][0])
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	var at := cell_pos(cell)
	mi.position = Vector3(at.x, 0.0, at.y + 0.08)
	mi.rotation.x = -0.3
	var mat := _shader("plant")
	mat.set_shader_parameter("tex", tex)
	mat.set_shader_parameter("phase", randf() * TAU)
	mat.set_shader_parameter("sway", sway)
	mat.render_priority = 2
	mi.material_override = mat
	add_child(mi)
	var sh := MeshInstance3D.new()
	var smat := _shader("shadow")
	smat.set_shader_parameter("tex", tex)
	smat.render_priority = 1
	sh.material_override = smat
	add_child(sh)
	plants.append({cell = cell, pos = at, mat = mat, shadow = sh, smat = smat, x0 = x0, x1 = x1, h = y1, vbase = ground.y / size.y})

func _scene_day5() -> void:
	seed(5)
	add_light(Vector2(-0.5, -1.0), Vector2(1.1, 0.62), 1.75)          # 主光：两格
	add_light(cell_pos(Vector2i(0, 0)), Vector2(0.6, 0.6), 1.5)     # 副光 1
	add_light(cell_pos(Vector2i(3, 2)), Vector2(0.6, 0.6), 1.5)     # 副光 2
	add_plant("pansy", "pansy_3_mother_cyan", Vector2i(0, 0))
	add_plant("pansy", "pansy_3_mother_yellow", Vector2i(1, 0))
	add_plant("pansy", "pansy_3_mother_green", Vector2i(2, 0))
	add_plant("pansy", "pansy_3_mother_cyan", Vector2i(1, 1))
	add_plant("pansy", "pansy_3_mother_yellow", Vector2i(2, 1))
	add_plant("pansy", "normal", Vector2i(0, 1))
	add_plant("fern", "mother", Vector2i(3, 1))
	add_plant("pansy", "seedling", Vector2i(0, 2))
	add_plant("pansy", "pansy_3_mother_green", Vector2i(2, 2))
	add_plant("pansy", "normal", Vector2i(3, 2))
	add_plant("pansy", "seedling", Vector2i(4, 1))
	if code_plants:
		# 代码画的三色堇（12-06 落雪定：不用，植物保留现有图）
		add_light(cell_pos(Vector2i(2, 3)), Vector2(0.6, 0.6), 1.5)
		add_code_pansy(Vector2i(1, 3), 1.0, 0, 0.0)
		add_code_pansy(Vector2i(2, 3), 1.0, 0, 0.6)
		add_code_pansy(Vector2i(3, 3), 1.0, 1, 0.3)
		add_code_pansy(Vector2i(4, 3), 1.0, 2, 0.0)
		add_code_pansy(Vector2i(0, 4), 0.2)
		add_code_pansy(Vector2i(1, 4), 0.45)
		add_code_pansy(Vector2i(2, 4), 0.7)
		add_code_pansy(Vector2i(3, 4), 1.0, 0, 0.0, 0.8)
	else:
		add_plant("pansy", "pansy_3_mother_cyan", Vector2i(1, 3))
		add_plant("pansy", "pansy_3_mother_yellow", Vector2i(3, 3))
		add_plant("pansy", "normal", Vector2i(2, 3))
		add_plant("pansy", "seedling", Vector2i(1, 4))
		add_plant("bamboo", "normal", Vector2i(4, 3))
		# 破口的直射光：白、硬边、从左后上方斜着进来
		add_light(cell_pos(Vector2i(4, 3)), Vector2(0.5, 0.5), 2.6, Color(1.0, 0.97, 0.9), 1.0, Vector2(-0.42, -0.2), 0.42)
	plants.sort_custom(func(a, b): return a.pos.y < b.pos.y)

func _post() -> void:
	var layer := CanvasLayer.new()
	layer.layer = 1
	var rect := ColorRect.new()
	rect.set_anchors_preset(Control.PRESET_FULL_RECT)
	rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var m := ShaderMaterial.new()
	m.shader = load("res://lookdev/post.gdshader")
	rect.material = m
	layer.add_child(rect)
	add_child(layer)

func light_at(p: Vector2) -> Dictionary:
	var best := 0.0
	var from := Vector2.ZERO
	for l in lights:
		var r: float = ((p - l.pos) / l.r).length()
		var v: float = smoothstep(1.25, 0.8, r)
		if v > best:
			best = v
			from = l.pos
	return {lit = best, from = from}

func _push() -> void:
	var spots := PackedVector4Array()
	var colors := PackedVector4Array()
	var bcolors := PackedVector4Array()
	var tilts := PackedVector4Array()
	var warm := 0.0
	for l in lights:
		spots.append(Vector4(l.pos.x, l.pos.y, l.r.x, l.r.y))
		var c: Color = l.color * l.energy
		colors.append(Vector4(c.r, c.g, c.b, l.hard))
		var f: float = l.fog * l.energy / sqrt(l.r.x * l.r.y / 0.3)
		bcolors.append(Vector4(l.color.r * f, l.color.g * f, l.color.b * f, l.hard))
		tilts.append(Vector4(l.tilt.x, l.tilt.y, 0, 0))
		warm += l.energy * l.r.x * l.r.y
		if l.has("dust"):
			l.dust.position = Vector3(l.pos.x + l.tilt.x * 1.6, 1.6, l.pos.y + l.tilt.y * 1.6)
	for i in range(lights.size(), 8):
		spots.append(Vector4(0, 0, 1, 1)); colors.append(Vector4()); bcolors.append(Vector4()); tilts.append(Vector4())
	floor_mat.set_shader_parameter("spot_count", lights.size())
	floor_mat.set_shader_parameter("spots", spots)
	floor_mat.set_shader_parameter("spot_color", colors)
	beam_mat.set_shader_parameter("beam_count", lights.size())
	beam_mat.set_shader_parameter("beams", spots)
	beam_mat.set_shader_parameter("beam_color", bcolors)
	beam_mat.set_shader_parameter("beam_tilt", tilts)
	dome_mat.set_shader_parameter("warm_amount", clampf(warm / 2.0, 0.0, 2.0))
	for p in plants:
		var info := light_at(p.pos)
		p.mat.set_shader_parameter("lit", info.lit)
		_shadow(p, info)

func _shadow(p: Dictionary, info: Dictionary) -> void:
	# 影子朝背离光斑中心的方向倒；正在中心时朝镜头外侧一点。
	var dir: Vector2 = p.pos - info.from
	dir = (dir.normalized() * 0.45 + Vector2(0.4, 0.8)).normalized() if info.lit > 0.01 else Vector2(0.35, 1).normalized()
	var perp: Vector2 = Vector2(-dir.y, dir.x)
	if perp.x < 0: perp = -perp
	var length: float = p.h * (0.7 if info.lit > 0.01 else 0.3)
	var base: Vector3 = Vector3(p.pos.x, 0.012, p.pos.y + 0.08)
	var a: Vector3 = base + Vector3(perp.x, 0, perp.y) * p.x0
	var b: Vector3 = base + Vector3(perp.x, 0, perp.y) * p.x1
	var d3: Vector3 = Vector3(dir.x, 0, dir.y) * length
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var corners := [[a + d3, Vector2(0, 0)], [b + d3, Vector2(1, 0)], [b, Vector2(1, p.vbase)], [a, Vector2(0, p.vbase)]]
	for i in [0, 1, 2, 0, 2, 3]:
		st.set_uv(corners[i][1])
		st.add_vertex(corners[i][0])
	p.shadow.mesh = st.commit()
	p.smat.set_shader_parameter("strength", lerpf(0.3, 0.85, info.lit))
