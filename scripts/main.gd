extends Node2D

const Model = preload("res://scripts/combat_model.gd")
const ARENA := Rect2(32, 96, 776, 504)
const PLAYER_START := Vector2(280, 360)
const DUMMY_START := Vector2(620, 360)
const MOVE_SPEED := 220.0
const DODGE_SPEED := 480.0
const DASH_SPEED := 620.0
const AIRBORNE_LIFT := 70.0
const GRAB_COLOR := Color(0.72, 0.35, 1.0)
const WINDOW_SIZE := Vector2(1120, 700)
const COOLDOWN_PANEL_WIDTH := 176.0
const COOLDOWN_ROW_HEIGHT := 18.0
# The sidebar sits beyond the longest swing arc measured from the rightmost
# player position, so no animation or body art can reach it.
const COOLDOWN_PANEL_X := 928.0

var model = Model.new()
var player_pos := PLAYER_START
var dummy_pos := DUMMY_START
var facing := Vector2.RIGHT
var dodge_dir := Vector2.RIGHT
var dash_dir := Vector2.RIGHT
var dummy_state := "idle"
var dummy_timer := 1.0
var attack_index := 0
var message := ""
var dummy_flash := 0.0
var player_flash := 0.0
var block_flash := 0.0
var font: Font

func _ready() -> void:
	_setup_input()
	font = ThemeDB.fallback_font
	_reset_test()

func _process(delta: float) -> void:
	if Input.is_action_just_pressed("reset"):
		_reset_test()
		return
	if Input.is_action_just_pressed("ui_cancel"):
		get_tree().quit()
		return
	var serial_before_tick: int = model.event_serial
	model.tick(delta)
	if model.event_serial != serial_before_tick:
		_show_result({"ok": true, "event": model.last_event})
	if model.has_pending_hit():
		_show_result(model.resolve_attack(dummy_pos - player_pos))
	if model.has_enemy_hit() and model.player_hp > 0 and model.dummy_hp > 0:
		var block_facing := Model.is_in_block_cone(facing, dummy_pos - player_pos)
		var result: Dictionary = model.resolve_enemy_attack(player_pos - dummy_pos, block_facing)
		_show_result(result)
		if result.get("event", "") in ["hit", "knockdown", "grabbed", "defeat"]:
			player_flash = 0.2
	dummy_flash = maxf(0.0, dummy_flash - delta)
	player_flash = maxf(0.0, player_flash - delta)
	block_flash = maxf(0.0, block_flash - delta)
	if model.player_hp > 0 and model.dummy_hp > 0:
		_handle_player_input(delta)
		_update_dummy(delta)
	else:
		model.set_blocking(false)
	queue_redraw()

func _handle_player_input(delta: float) -> void:
	var input_vector := Input.get_vector("move_left", "move_right", "move_up", "move_down")
	if Input.is_action_pressed("soft_lock"):
		var lock_dir := dummy_pos - player_pos
		if lock_dir.length_squared() > 0.01:
			facing = lock_dir.normalized()
	else:
		var mouse_dir := get_global_mouse_position() - player_pos
		if mouse_dir.length_squared() > 16.0:
			facing = mouse_dir.normalized()
		elif input_vector.length_squared() > 0.01:
			facing = input_vector.normalized()
	if model.is_dodging():
		player_pos += dodge_dir * DODGE_SPEED * delta
	elif model.is_dashing():
		player_pos += dash_dir * DASH_SPEED * delta
	else:
		player_pos += input_vector * MOVE_SPEED * model.move_scale() * delta
	player_pos.x = clampf(player_pos.x, ARENA.position.x + 24.0, ARENA.end.x - 24.0)
	player_pos.y = clampf(player_pos.y, ARENA.position.y + 24.0, ARENA.end.y - 24.0)
	var to_dummy := dummy_pos - player_pos
	model.set_blocking(Input.is_action_pressed("secondary"))
	if Input.is_action_just_pressed("switch_stance"):
		_show_result(model.switch_stance())
	if Input.is_action_just_pressed("dodge"):
		var dodge_result: Dictionary = model.try_dodge()
		if dodge_result.ok:
			dodge_dir = input_vector.normalized() if input_vector.length_squared() > 0.01 else facing
		_show_result(dodge_result)
	if Input.is_action_just_pressed("dash"):
		var dash_result: Dictionary = model.try_dash()
		if dash_result.ok:
			dash_dir = input_vector.normalized() if input_vector.length_squared() > 0.01 else facing
		_show_result(dash_result)
	if Input.is_action_just_pressed("primary"):
		_show_result(model.try_basic_attack(facing, to_dummy))
	if Input.is_action_just_pressed("secondary") and model.stance == Model.Stance.FLOW:
		_show_result(model.try_spender(facing, to_dummy))
	if Input.is_action_just_pressed("grab"):
		_show_result(model.try_grab(facing, to_dummy))
	if Input.is_action_just_pressed("launcher"):
		_show_result(model.try_launcher(facing, to_dummy))
	if Input.is_action_just_pressed("context"):
		var context_result: Dictionary = model.try_context(facing, to_dummy)
		_show_result(context_result)
		if context_result.ok and context_result.event == "riposte_started":
			_interrupt_dummy()

func _update_dummy(delta: float) -> void:
	if model.knocked_down:
		return
	if model.target_control_left > 0.0:
		dummy_state = "controlled"
		return
	if model.enemy_phase != "":
		dummy_state = "attack"
		return
	if dummy_state == "controlled":
		dummy_state = "recover"
		dummy_timer = 0.8
		return
	if dummy_state == "attack":
		dummy_state = "idle"
		dummy_timer = 0.35
	if model.grabbed:
		dummy_state = "recover"
		dummy_timer = 0.9
		return
	match dummy_state:
		"idle":
			dummy_timer -= delta
			if dummy_timer <= 0.0:
				_begin_dummy_attack()
		"recover", "stagger":
			dummy_timer -= delta
			if dummy_timer <= 0.0:
				dummy_state = "idle"
				dummy_timer = 0.75

func _begin_dummy_attack() -> void:
	match attack_index % 4:
		0:
			message = "Yellow tell: get in front and hold RMB in Guard."
		1:
			message = "Cyan tell: press E in front during the riposte window."
		2:
			message = "Red tell: dodge with Space or step out of the cone."
		3:
			message = "Purple tell: grabs ignore block. Dodge or step out."
	model.begin_enemy_attack(attack_index % 4, player_pos - dummy_pos)
	attack_index += 1
	dummy_state = "attack"

func _interrupt_dummy() -> void:
	model.cancel_enemy_attack()
	dummy_state = "stagger"
	dummy_timer = 1.1

func _show_result(result: Dictionary) -> void:
	var event: String = result.get("event", "")
	if not result.get("ok", false):
		message = _failure_message(result)
		return
	match event:
		"basic_attack_started":
			message = "Basic swing committed - you are locked in until the follow-through."
		"spender_started":
			message = "Focus burst committed."
		"riposte_started":
			message = "Riposte committed."
		"finisher_started":
			message = "Finisher committed."
		"grab_started":
			message = "Grab committed."
		"throw_started":
			message = "Throw committed."
		"launcher_started":
			message = "Launcher committed."
		"aerial_started":
			message = "Aerial follow-up committed."
		"attack_miss":
			message = "Whiff: the target left the cone or the range before the hit landed."
		"basic_hit":
			message = "Basic hit. Focus %d/%d." % [model.focus, Model.MAX_FOCUS]
		"spender_hit":
			message = "Focus burst hits for %d damage." % result.get("damage", 0)
		"blocked":
			message = "Blocked. Guard dropped: release RMB before blocking again."
		"block_expired":
			block_flash = 0.5
			message = "Block duration spent. Release RMB and wait for the cooldown."
		"riposte":
			message = "Riposte lands! Press Q for Flow, then E within the window."
		"stance_combo_ready":
			message = "Stance combo ready: press E to finish."
		"finisher":
			if result.get("stance_combo", false):
				message = "Stance-combo finisher for %d damage!" % result.get("damage", 0)
			else:
				message = "Finisher for %d damage." % result.get("damage", 0)
		"knockdown":
			message = "Red slam hits. Press E after the short delay to escape."
		"grabbed":
			message = "Purple grab lands. Press E after the short delay to break free."
		"grab_escape":
			message = "Grab broken! Escape has its own cooldown."
		"grab_auto_recover":
			message = "Wrestled free from the grab."
		"avoided":
			message = "Attack avoided."
		"escape":
			message = "Escape successful."
		"auto_recover":
			message = "Recovered from knockdown."
		"dodge":
			message = "Dodge active: brief invulnerability."
		"dash":
			message = "Dash burst. Shift moves you; it does not dodge."
		"grab":
			message = "Grab! Press F again to throw the target."
		"throw":
			message = "Throw for %d damage. Target knocked down." % result.get("damage", 0)
		"launcher":
			message = "Launcher! Press Q for Flow, then C for the aerial follow-up."
		"aerial_hit":
			message = "Aerial follow-up for %d bonus damage!" % result.get("damage", 0)
		"grab_released":
			message = "Throw window closed. The target broke free."
		"target_landed":
			message = "Aerial window closed. The dummy landed cleanly."
		"stance_switched":
			message = "Stance: " + model.stance_name()
		"hit":
			message = "Hit. Read the tell and use the matching defense."
		"defeat":
			message = "Defeated. Press R to reset."
		_:
			message = event.replace("_", " ")

func _failure_message(result: Dictionary) -> String:
	var event: String = result.get("event", "")
	if event == "cooldown":
		var action: String = result.get("action", "")
		var label: String = Model.COOLDOWN_LABELS.get(action, action)
		return "%s is on cooldown (%.1fs)." % [label, result.get("remaining", 0.0)]
	if event == "committed":
		var action: String = result.get("action", "")
		return "Committed to %s - finish the motion first." % String(Model.COOLDOWN_LABELS.get(action, action))
	match event:
		"out_of_range_or_facing":
			return "No action: the dummy must be in front and inside the cone. Hold Tab to soft-lock."
		"not_enough_focus":
			return "Focus burst needs 2 Focus. Use LMB basic attacks first."
		"requires_flow":
			return "That action requires Flow stance. Press Q to switch."
		"requires_guard":
			return "Launcher requires Guard stance. Press Q to switch."
		"escape_not_ready":
			return "Escape input is not ready yet."
		"no_context_action":
			return "No contextual action is available right now."
		_:
			return "That action is unavailable right now."

func _reset_test() -> void:
	model.reset()
	player_pos = PLAYER_START
	dummy_pos = DUMMY_START
	facing = Vector2.RIGHT
	dodge_dir = Vector2.RIGHT
	dash_dir = Vector2.RIGHT
	dummy_state = "idle"
	dummy_timer = 1.0
	attack_index = 0
	dummy_flash = 0.0
	player_flash = 0.0
	block_flash = 0.0
	message = "Move close. The dummy cycles yellow, cyan, red, then purple grab attacks."
	queue_redraw()

func _draw() -> void:
	draw_rect(Rect2(Vector2.ZERO, WINDOW_SIZE), Color(0.055, 0.07, 0.11))
	draw_rect(ARENA, Color(0.09, 0.12, 0.17), true)
	draw_rect(ARENA, Color(0.25, 0.32, 0.42), false, 2.0)
	for x in range(64, int(ARENA.end.x), 64):
		draw_line(Vector2(x, ARENA.position.y), Vector2(x, ARENA.end.y), Color(0.13, 0.17, 0.23), 1.0)
	for y in range(128, 600, 64):
		draw_line(Vector2(ARENA.position.x, y), Vector2(ARENA.end.x, y), Color(0.13, 0.17, 0.23), 1.0)
	_draw_telegraph()
	_draw_dummy()
	_draw_player()
	_draw_hud()
	_draw_cooldowns()

func _draw_telegraph() -> void:
	if model.enemy_phase == "" or model.enemy_phase == "recovery" or model.dummy_hp <= 0:
		return
	var tell_color := _attack_color()
	var tuning: Dictionary = model.enemy_tuning()
	var half_angle := deg_to_rad(float(tuning["cone"]))
	var radius := float(tuning["range"])
	var angle: float = model.enemy_direction.angle()
	var striking: bool = model.enemy_phase == "active"
	var points := PackedVector2Array([dummy_pos])
	for i in 17:
		var step: float = angle - half_angle + 2.0 * half_angle * float(i) / 16.0
		points.append(dummy_pos + Vector2(cos(step), sin(step)) * radius)
	var fill_alpha := 0.30 if striking else 0.12
	draw_colored_polygon(points, Color(tell_color.r, tell_color.g, tell_color.b, fill_alpha))
	draw_arc(dummy_pos, radius, angle - half_angle, angle + half_angle, 32, Color(tell_color.r, tell_color.g, tell_color.b, 0.6), 2.0, true)
	draw_line(dummy_pos, dummy_pos + model.enemy_direction * radius, Color(tell_color.r, tell_color.g, tell_color.b, 0.5), 2.0, true)
	if not striking:
		var startup := float(Model.timing(Model.enemy_action_key(model.enemy_kind))["startup"])
		var progress := 1.0 - clampf(model.enemy_time_left / startup, 0.0, 1.0)
		draw_arc(dummy_pos, 46.0, -PI / 2.0, -PI / 2.0 + TAU * progress, 64, tell_color, 5.0, true)
	_text(dummy_pos + Vector2(-190, -100), _attack_label(), 17, tell_color)

func _draw_dummy() -> void:
	var body_color := Color(0.85, 0.32, 0.25)
	if dummy_state == "stagger" or model.target_control_kind != "":
		body_color = Color(0.65, 0.45, 0.9)
	if dummy_flash > 0.0:
		body_color = Color.WHITE
	if model.dummy_hp <= 0:
		body_color = Color(0.28, 0.30, 0.34)
	var draw_pos := dummy_pos
	if model.target_airborne:
		draw_pos = dummy_pos - Vector2(0.0, AIRBORNE_LIFT)
	if dummy_flash > 0.0:
		draw_pos += Vector2(sin(dummy_flash * 90.0) * 6.0 * (dummy_flash / 0.2), 0.0)
	var body := Rect2(draw_pos - Vector2(28, 28), Vector2(56, 56))
	draw_rect(body, body_color, true)
	draw_rect(body, Color(0.95, 0.75, 0.65), false, 2.0)
	if model.enemy_phase != "":
		var forward: Vector2 = model.enemy_direction
		draw_line(draw_pos, draw_pos + forward * 40.0, Color(1.0, 1.0, 1.0, 0.8), 3.0, true)
	_text(draw_pos + Vector2(-38, -40), "DUMMY", 14, Color.WHITE)
	_health_bar(draw_pos + Vector2(-50, -68), Vector2(100, 10), model.dummy_hp, Model.MAX_DUMMY_HP, Color(0.9, 0.3, 0.25))
	if model.target_airborne:
		draw_rect(Rect2(dummy_pos - Vector2(24, 8), Vector2(48, 16)), Color(0.1, 0.12, 0.16), true)
		_text(draw_pos + Vector2(-44, 52), "AIRBORNE", 15, Color(0.7, 0.5, 1.0))
	if model.grab_window_left > 0.0:
		draw_line(player_pos, draw_pos, Color(GRAB_COLOR.r, GRAB_COLOR.g, GRAB_COLOR.b, 0.75), 4.0, true)
		_text(draw_pos + Vector2(-52, -86), "HELD - F throws", 15, GRAB_COLOR)
	if model.dummy_hp <= 0:
		_text(dummy_pos + Vector2(-52, 52), "DEFEATED", 16, Color.WHITE)

func _draw_player() -> void:
	var player_color := Color(0.25, 0.55, 1.0) if model.stance == Model.Stance.GUARD else Color(0.25, 0.85, 0.55)
	if model.knocked_down:
		player_color = Color(0.55, 0.55, 0.60)
	if model.grabbed:
		player_color = Color(0.6, 0.4, 0.95)
	if model.is_dodging():
		player_color.a = 0.65
	if player_flash > 0.0:
		player_color = Color.WHITE
	draw_circle(player_pos, 22.0, player_color)
	var display_facing: Vector2 = facing
	if model.commit_action != "":
		display_facing = model.commit_direction
	draw_line(player_pos, player_pos + display_facing * 44.0, Color.WHITE, 3.0, true)
	if model.is_dashing():
		draw_line(player_pos - dash_dir * 56.0, player_pos, Color(0.75, 0.88, 1.0, 0.45), 7.0, true)
		draw_circle(player_pos - dash_dir * 30.0, 13.0, Color(0.8, 0.9, 1.0, 0.22))
	if model.blocking:
		var angle := facing.angle()
		var half_angle := acos(Model.BLOCK_FACING_DOT)
		var ratio: float = model.block_ratio()
		draw_arc(player_pos, 42.0, angle - half_angle, angle + half_angle, 48, Color(0.2, 0.6, 1.0, 0.25), 12.0, true)
		draw_arc(player_pos, 42.0, angle - half_angle * ratio, angle + half_angle * ratio, 48, Color(0.3, 0.85, 1.0), 5.0, true)
		if ratio > 0.85:
			draw_arc(player_pos, 52.0, angle - half_angle, angle + half_angle, 48, Color(0.8, 0.95, 1.0, 0.6), 3.0, true)
		_draw_block_shield()
	if block_flash > 0.0:
		draw_arc(player_pos, 34.0 + 40.0 * (0.5 - block_flash), 0.0, TAU, 40, Color(1.0, 0.45, 0.4, block_flash), 4.0, true)
		_text(player_pos + Vector2(-72, -34), "BLOCK SPENT", 14, Color(1.0, 0.55, 0.5))
	_draw_attack_animation()
	if model.combo_window_left > 0.0:
		var ratio: float = model.combo_window_left / Model.COMBO_WINDOW_DURATION
		draw_arc(player_pos, 40.0, -PI / 2.0, -PI / 2.0 + TAU * ratio, 48, Color(0.45, 1.0, 0.55), 3.0, true)
	if model.knocked_down:
		_text(player_pos + Vector2(-62, 48), "KNOCKED DOWN", 15, Color(1.0, 0.65, 0.45))
	if model.grabbed:
		var escape_ratio := clampf(model.grabbed_elapsed / Model.GRAB_ESCAPE_DELAY, 0.0, 1.0)
		draw_arc(player_pos, 32.0, 0.0, TAU, 40, GRAB_COLOR, 4.0, true)
		draw_arc(player_pos, 39.0, -PI / 2.0, -PI / 2.0 + TAU * escape_ratio, 40, Color(0.92, 0.78, 1.0), 3.0, true)
		_text(player_pos + Vector2(-92, 56), "GRABBED - E to escape", 15, Color(0.85, 0.65, 1.0))

func _draw_attack_animation() -> void:
	if model.commit_action == "":
		return
	var tuning: Dictionary = Model.attack_tuning(model.commit_action)
	var half_angle := deg_to_rad(clampf(float(tuning["cone"]), 20.0, 140.0))
	var reach := minf(float(tuning["range"]), 130.0)
	var direction: Vector2 = model.commit_direction
	var base_angle := direction.angle()
	var ratio := model.commit_phase_ratio()
	match model.commit_phase:
		"startup":
			var windup: float = base_angle - half_angle * 0.5
			draw_line(player_pos, player_pos + Vector2(cos(windup), sin(windup)) * reach * (0.3 + 0.2 * ratio), Color(1.0, 1.0, 1.0, 0.4), 4.0, true)
			draw_circle(player_pos + direction * 6.0, 24.0, Color(1.0, 1.0, 1.0, 0.07))
		"active":
			var sweep: float = base_angle - half_angle + 2.0 * half_angle * ratio
			draw_line(player_pos, player_pos + Vector2(cos(sweep), sin(sweep)) * reach, Color(1.0, 1.0, 1.0, 0.9), 5.0, true)
			draw_arc(player_pos, reach * 0.85, base_angle - half_angle, sweep, 24, Color(1.0, 0.95, 0.7, 0.35), 10.0, true)
			draw_circle(player_pos + direction * 20.0, 26.0, Color(1.0, 0.95, 0.8, 0.12))
		"recovery":
			draw_arc(player_pos, reach * 0.6, base_angle + half_angle * 0.2, base_angle + half_angle, 16, Color(1.0, 1.0, 1.0, 0.16), 4.0, true)

func _draw_block_shield() -> void:
	var forward := facing.normalized()
	var side := Vector2(-forward.y, forward.x)
	var center := player_pos + forward * 48.0
	var shield := PackedVector2Array([
		center + forward * 12.0,
		center + side * 15.0 - forward * 2.0,
		center + side * 11.0 - forward * 14.0,
		center - side * 11.0 - forward * 14.0,
		center - side * 15.0 - forward * 2.0
	])
	draw_colored_polygon(shield, Color(0.2, 0.65, 1.0, 0.9))
	var outline := shield.duplicate()
	outline.append(shield[0])
	draw_polyline(outline, Color(0.85, 0.95, 1.0), 2.0, true)

func _draw_hud() -> void:
	_text(Vector2(24, 36), "HP %d/%d   Focus %d/%d   Stance: %s   %s" % [model.player_hp, Model.MAX_PLAYER_HP, model.focus, Model.MAX_FOCUS, model.stance_name(), _block_status()], 22, Color.WHITE)
	_text(Vector2(730, 36), "Dummy HP %d/%d" % [model.dummy_hp, Model.MAX_DUMMY_HP], 20, Color(1.0, 0.75, 0.65))
	var context_hint: String = model.get_context_hint()
	if model.counter_window_left > 0.0 and not Model.hits_target("riposte", facing, dummy_pos - player_pos):
		context_hint = "Get in front and in range to riposte"
	_text(Vector2(24, 72), context_hint, 18, Color(1.0, 0.85, 0.4))
	_text(Vector2(24, 620), message, 17, Color(0.85, 0.9, 1.0))
	_text(Vector2(24, 650), "WASD move | Mouse aim | Tab soft lock | LMB attack | RMB block in Guard / Focus burst in Flow", 14, Color(0.65, 0.72, 0.82))
	_text(Vector2(24, 674), "Q stance | Space dodge | Shift dash | F grab / throw | C launcher / aerial | E context | R reset | Esc quit", 14, Color(0.65, 0.72, 0.82))

func _block_status() -> String:
	if model.blocking:
		return "Block %.1fs" % model.block_time_left
	if not model.block_released:
		return "Block: release RMB"
	for action in ["block_expire", "block_hit", "block_cancel", "block_release"]:
		if not model.is_action_ready(action):
			return "Block cd %.1fs" % model.cooldown_left(action)
	return "Block ready"

func _draw_cooldowns() -> void:
	var actions: Array = Model.COOLDOWN_LABELS.keys()
	var panel := _cooldown_panel_rect()
	draw_rect(panel, Color(0.06, 0.08, 0.12, 0.95), true)
	draw_rect(panel, Color(0.25, 0.32, 0.42), false, 1.0)
	_text(panel.position + Vector2(8, 16), "COOLDOWNS", 12, Color(0.6, 0.68, 0.78))
	var y := panel.position.y + 34.0
	for action in actions:
		var left: float = model.cooldown_left(String(action))
		var ready := left <= 0.0
		var color := Color(0.55, 0.62, 0.72) if ready else Color(1.0, 0.82, 0.38)
		_text(Vector2(panel.position.x + 8.0, y), String(Model.COOLDOWN_LABELS[action]), 12, color)
		var value_text := "ready" if ready else "%.1fs" % left
		draw_string(font, Vector2(panel.position.x + 8.0, y), value_text, HORIZONTAL_ALIGNMENT_RIGHT, panel.size.x - 16.0, 12, color)
		y += COOLDOWN_ROW_HEIGHT

func _cooldown_panel_rect() -> Rect2:
	var rows := Model.COOLDOWN_LABELS.size()
	return Rect2(
		COOLDOWN_PANEL_X,
		ARENA.position.y + 8.0,
		COOLDOWN_PANEL_WIDTH,
		COOLDOWN_ROW_HEIGHT * float(rows) + 30.0
	)

func _health_bar(pos: Vector2, bar_size: Vector2, value: int, max_value: int, color: Color) -> void:
	draw_rect(Rect2(pos, bar_size), Color(0.16, 0.18, 0.22), true)
	var ratio := clampf(float(value) / float(max_value), 0.0, 1.0)
	draw_rect(Rect2(pos, Vector2(bar_size.x * ratio, bar_size.y)), color, true)

func _attack_color() -> Color:
	match model.enemy_kind:
		Model.AttackKind.BLOCKABLE:
			return Color(1.0, 0.85, 0.25)
		Model.AttackKind.COUNTERABLE:
			return Color(0.25, 0.85, 1.0)
		Model.AttackKind.GRAB:
			return GRAB_COLOR
		_:
			return Color(1.0, 0.25, 0.25)

func _attack_label() -> String:
	match model.enemy_kind:
		Model.AttackKind.BLOCKABLE:
			return "YELLOW: block in front - this cone is fixed now"
		Model.AttackKind.COUNTERABLE:
			return "CYAN: press E in front in the riposte window"
		Model.AttackKind.GRAB:
			return "PURPLE GRAB: dodge or step out"
		_:
			return "RED: dodge with Space or step out"

func _text(pos: Vector2, text: String, size: int = 16, color: Color = Color.WHITE) -> void:
	draw_string(font, pos, text, HORIZONTAL_ALIGNMENT_LEFT, -1, size, color)

func _setup_input() -> void:
	_add_key_action("move_up", KEY_W)
	_add_key_action("move_up", KEY_UP)
	_add_key_action("move_down", KEY_S)
	_add_key_action("move_down", KEY_DOWN)
	_add_key_action("move_left", KEY_A)
	_add_key_action("move_left", KEY_LEFT)
	_add_key_action("move_right", KEY_D)
	_add_key_action("move_right", KEY_RIGHT)
	_add_key_action("soft_lock", KEY_TAB)
	_add_key_action("dodge", KEY_SPACE)
	_add_key_action("dash", KEY_SHIFT)
	_add_key_action("switch_stance", KEY_Q)
	_add_key_action("context", KEY_E)
	_add_key_action("grab", KEY_F)
	_add_key_action("launcher", KEY_C)
	_add_key_action("reset", KEY_R)
	_add_mouse_action("primary", MOUSE_BUTTON_LEFT)
	_add_mouse_action("secondary", MOUSE_BUTTON_RIGHT)

func _add_key_action(action: StringName, key: Key) -> void:
	if not InputMap.has_action(action):
		InputMap.add_action(action)
	var event := InputEventKey.new()
	event.physical_keycode = key
	InputMap.action_add_event(action, event)

func _add_mouse_action(action: StringName, button: MouseButton) -> void:
	if not InputMap.has_action(action):
		InputMap.add_action(action)
	var event := InputEventMouseButton.new()
	event.button_index = button
	InputMap.action_add_event(action, event)
