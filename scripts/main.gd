extends Node2D

const Model = preload("res://scripts/combat_model.gd")
const ARENA := Rect2(32, 96, 776, 504)
const PLAYER_START := Vector2(280, 360)
const DUMMY_START := Vector2(620, 360)
const MOVE_SPEED := 220.0
const DODGE_SPEED := 480.0
const DASH_SPEED := 620.0
const ATTACK_RANGE := 96.0
const GRAB_RANGE := 112.0
const AIRBORNE_LIFT := 70.0
const GRAB_COLOR := Color(0.72, 0.35, 1.0)
const COOLDOWN_PANEL_WIDTH := 176.0
const COOLDOWN_ROW_HEIGHT := 18.0

var model = Model.new()
var player_pos := PLAYER_START
var dummy_pos := DUMMY_START
var facing := Vector2.RIGHT
var dodge_dir := Vector2.RIGHT
var dash_dir := Vector2.RIGHT
var dummy_state := "idle"
var dummy_timer := 1.0
var attack_index := 0
var current_attack: int = Model.AttackKind.BLOCKABLE
var current_attack_duration := 1.0
var counter_opened := false
var message := ""
var attack_flash := 0.0
var dummy_flash := 0.0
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
	attack_flash = maxf(0.0, attack_flash - delta)
	dummy_flash = maxf(0.0, dummy_flash - delta)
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
	elif not model.knocked_down and not model.grabbed:
		player_pos += input_vector * MOVE_SPEED * delta
	player_pos.x = clampf(player_pos.x, ARENA.position.x + 24.0, ARENA.end.x - 24.0)
	player_pos.y = clampf(player_pos.y, ARENA.position.y + 24.0, ARENA.end.y - 24.0)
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
		var basic_result: Dictionary = model.try_basic_attack(_in_attack_range(), _is_facing_dummy())
		_show_result(basic_result)
		if basic_result.ok:
			attack_flash = 0.18
			dummy_flash = 0.15
	if Input.is_action_just_pressed("secondary") and model.stance == Model.Stance.FLOW:
		var spender_result: Dictionary = model.try_spender(_in_attack_range(), _is_facing_dummy())
		_show_result(spender_result)
		if spender_result.ok:
			attack_flash = 0.25
			dummy_flash = 0.2
	if Input.is_action_just_pressed("grab"):
		var grab_result: Dictionary = model.try_grab(_in_grab_range(), _is_facing_dummy())
		_show_result(grab_result)
		if grab_result.ok:
			dummy_flash = 0.2
			if grab_result.event == "throw":
				attack_flash = 0.25
	if Input.is_action_just_pressed("launcher"):
		var launch_result: Dictionary = model.try_launcher(_in_attack_range(), _is_facing_dummy())
		_show_result(launch_result)
		if launch_result.ok:
			attack_flash = 0.2
			dummy_flash = 0.2
	if Input.is_action_just_pressed("context"):
		var context_result: Dictionary = model.try_context(_in_attack_range(), _is_facing_dummy())
		_show_result(context_result)
		if context_result.ok and context_result.event == "riposte":
			_interrupt_dummy()
		if context_result.ok and context_result.event == "finisher":
			attack_flash = 0.3
			dummy_flash = 0.25

func _update_dummy(delta: float) -> void:
	if model.knocked_down:
		return
	if model.target_control_left > 0.0:
		if dummy_state != "controlled":
			dummy_state = "controlled"
			dummy_timer = 0.0
			counter_opened = false
		return
	if dummy_state == "controlled":
		# Target control ended (throw, launcher window, or aerial finish).
		dummy_state = "recover"
		dummy_timer = 0.9
		counter_opened = false
		return
	if model.grabbed:
		if dummy_state != "recover":
			dummy_state = "recover"
			dummy_timer = 0.9
			counter_opened = false
		return
	match dummy_state:
		"idle":
			dummy_timer -= delta
			if dummy_timer <= 0.0:
				_begin_dummy_attack()
		"telegraph":
			dummy_timer -= delta
			if current_attack == Model.AttackKind.COUNTERABLE and not counter_opened and dummy_timer <= 0.45:
				counter_opened = true
				model.open_counter_window(0.45)
			if dummy_timer <= 0.0:
				_resolve_dummy_attack()
		"recover", "stagger":
			dummy_timer -= delta
			if dummy_timer <= 0.0:
				dummy_state = "idle"
				dummy_timer = 0.75

func _begin_dummy_attack() -> void:
	match attack_index % 4:
		0:
			current_attack = Model.AttackKind.BLOCKABLE
			current_attack_duration = 0.9
			message = "Yellow tell: hold RMB in Guard and face the dummy."
		1:
			current_attack = Model.AttackKind.COUNTERABLE
			current_attack_duration = 1.0
			message = "Cyan tell: press E when the riposte prompt appears."
		2:
			current_attack = Model.AttackKind.UNBLOCKABLE
			current_attack_duration = 1.1
			message = "Red tell: dodge with Space or move out of range."
		3:
			current_attack = Model.AttackKind.GRAB
			current_attack_duration = 1.0
			message = "Purple tell: grabs ignore block. Dodge or step away."
	attack_index += 1
	dummy_timer = current_attack_duration
	dummy_state = "telegraph"
	counter_opened = false

func _resolve_dummy_attack() -> void:
	var attack_range := 118.0
	if current_attack == Model.AttackKind.UNBLOCKABLE:
		attack_range = 145.0
	elif current_attack == Model.AttackKind.GRAB:
		attack_range = 125.0
	var in_range := player_pos.distance_to(dummy_pos) <= attack_range
	var attacker_direction := dummy_pos - player_pos
	var in_block_cone := Model.is_in_block_cone(facing, attacker_direction)
	var result: Dictionary = model.resolve_incoming(current_attack, in_range, in_block_cone)
	_show_result(result)
	if model.target_control_left > 0.0:
		dummy_state = "controlled"
	else:
		dummy_state = "recover"
		dummy_timer = 0.9
	counter_opened = false

func _interrupt_dummy() -> void:
	dummy_state = "stagger"
	dummy_timer = 1.1
	counter_opened = false

func _in_attack_range() -> bool:
	return player_pos.distance_to(dummy_pos) <= ATTACK_RANGE

func _in_grab_range() -> bool:
	return player_pos.distance_to(dummy_pos) <= GRAB_RANGE

func _is_facing_dummy() -> bool:
	var to_dummy := dummy_pos - player_pos
	if to_dummy.length_squared() < 0.01:
		return true
	return facing.dot(to_dummy.normalized()) >= 0.25

func _show_result(result: Dictionary) -> void:
	var event: String = result.get("event", "")
	if not result.get("ok", false):
		message = _failure_message(result)
		return
	match event:
		"basic_hit":
			message = "Basic hit. Focus %d/%d." % [model.focus, Model.MAX_FOCUS]
		"spender_hit":
			message = "Focus burst hits for %d damage." % result.get("damage", 0)
		"blocked":
			message = "Blocked. Guard dropped: release RMB before blocking again."
		"riposte":
			message = "Riposte! Press Q for Flow, then E within the window."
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
	match event:
		"out_of_range_or_facing":
			return "No hit: move closer and face the dummy. Hold Tab to soft-lock."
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
	current_attack = Model.AttackKind.BLOCKABLE
	current_attack_duration = 1.0
	counter_opened = false
	attack_flash = 0.0
	dummy_flash = 0.0
	message = "Move close. The dummy cycles yellow, cyan, red, then purple grab attacks."
	queue_redraw()

func _draw() -> void:
	draw_rect(Rect2(0, 0, 1000, 700), Color(0.055, 0.07, 0.11))
	draw_rect(ARENA, Color(0.09, 0.12, 0.17), true)
	draw_rect(ARENA, Color(0.25, 0.32, 0.42), false, 2.0)
	for x in range(64, int(ARENA.end.x), 64):
		draw_line(Vector2(x, ARENA.position.y), Vector2(x, ARENA.end.y), Color(0.13, 0.17, 0.23), 1.0)
	for y in range(128, 600, 64):
		draw_line(Vector2(ARENA.position.x, y), Vector2(ARENA.end.x, y), Color(0.13, 0.17, 0.23), 1.0)
	_draw_cooldowns()
	_draw_telegraph()
	_draw_dummy()
	_draw_player()
	_draw_hud()

func _draw_telegraph() -> void:
	if dummy_state != "telegraph" or model.dummy_hp <= 0:
		return
	var tell_color := _attack_color()
	var radius := _attack_radius()
	draw_circle(dummy_pos, radius, Color(tell_color.r, tell_color.g, tell_color.b, 0.10))
	draw_arc(dummy_pos, radius, 0.0, TAU, 96, Color(tell_color.r, tell_color.g, tell_color.b, 0.55), 2.0, true)
	var progress := 1.0 - clampf(dummy_timer / current_attack_duration, 0.0, 1.0)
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
	var body := Rect2(draw_pos - Vector2(28, 28), Vector2(56, 56))
	draw_rect(body, body_color, true)
	draw_rect(body, Color(0.95, 0.75, 0.65), false, 2.0)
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
	draw_circle(player_pos, 22.0, player_color)
	draw_line(player_pos, player_pos + facing * 44.0, Color.WHITE, 3.0, true)
	if model.is_dashing():
		draw_line(player_pos - dash_dir * 56.0, player_pos, Color(0.75, 0.88, 1.0, 0.45), 7.0, true)
		draw_circle(player_pos - dash_dir * 30.0, 13.0, Color(0.8, 0.9, 1.0, 0.22))
	if model.blocking:
		var angle := facing.angle()
		var half_angle := acos(Model.BLOCK_FACING_DOT)
		var block_color := Color(0.25, 0.8, 1.0)
		draw_arc(player_pos, 42.0, angle - half_angle, angle + half_angle, 48, Color(0.2, 0.6, 1.0, 0.25), 12.0, true)
		draw_arc(player_pos, 42.0, angle - half_angle, angle + half_angle, 48, block_color, 5.0, true)
		_draw_block_shield()
	if model.combo_window_left > 0.0:
		var ratio: float = model.combo_window_left / Model.COMBO_WINDOW_DURATION
		draw_arc(player_pos, 40.0, -PI / 2.0, -PI / 2.0 + TAU * ratio, 48, Color(0.45, 1.0, 0.55), 3.0, true)
	if attack_flash > 0.0:
		draw_line(player_pos, player_pos + facing * ATTACK_RANGE, Color(1.0, 1.0, 1.0, 0.35), 8.0, true)
	if model.knocked_down:
		_text(player_pos + Vector2(-62, 48), "KNOCKED DOWN", 15, Color(1.0, 0.65, 0.45))
	if model.grabbed:
		var escape_ratio := clampf(model.grabbed_elapsed / Model.GRAB_ESCAPE_DELAY, 0.0, 1.0)
		draw_arc(player_pos, 32.0, 0.0, TAU, 40, GRAB_COLOR, 4.0, true)
		draw_arc(player_pos, 39.0, -PI / 2.0, -PI / 2.0 + TAU * escape_ratio, 40, Color(0.92, 0.78, 1.0), 3.0, true)
		_text(player_pos + Vector2(-92, 56), "GRABBED - E to escape", 15, Color(0.85, 0.65, 1.0))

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
	_text(Vector2(24, 36), "HP %d/%d   Focus %d/%d   Stance: %s" % [model.player_hp, Model.MAX_PLAYER_HP, model.focus, Model.MAX_FOCUS, model.stance_name()], 22, Color.WHITE)
	_text(Vector2(730, 36), "Dummy HP %d/%d" % [model.dummy_hp, Model.MAX_DUMMY_HP], 20, Color(1.0, 0.75, 0.65))
	var context_hint: String = model.get_context_hint()
	if model.counter_window_left > 0.0 and (not _in_attack_range() or not _is_facing_dummy()):
		context_hint = "Move closer and face the dummy to riposte"
	_text(Vector2(24, 72), context_hint, 18, Color(1.0, 0.85, 0.4))
	_text(Vector2(24, 620), message, 17, Color(0.85, 0.9, 1.0))
	_text(Vector2(24, 650), "WASD move | Mouse aim | Tab soft lock | LMB attack | RMB block in Guard / Focus burst in Flow", 14, Color(0.65, 0.72, 0.82))
	_text(Vector2(24, 674), "Q stance | Space dodge | Shift dash | F grab / throw | C launcher / aerial | E context | R reset | Esc quit", 14, Color(0.65, 0.72, 0.82))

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
		ARENA.end.x + 8.0,
		ARENA.position.y + 8.0,
		COOLDOWN_PANEL_WIDTH,
		COOLDOWN_ROW_HEIGHT * float(rows) + 30.0
	)

func _health_bar(pos: Vector2, bar_size: Vector2, value: int, max_value: int, color: Color) -> void:
	draw_rect(Rect2(pos, bar_size), Color(0.16, 0.18, 0.22), true)
	var ratio := clampf(float(value) / float(max_value), 0.0, 1.0)
	draw_rect(Rect2(pos, Vector2(bar_size.x * ratio, bar_size.y)), color, true)

func _attack_radius() -> float:
	match current_attack:
		Model.AttackKind.UNBLOCKABLE:
			return 145.0
		Model.AttackKind.GRAB:
			return 125.0
		_:
			return 118.0

func _attack_color() -> Color:
	match current_attack:
		Model.AttackKind.BLOCKABLE:
			return Color(1.0, 0.85, 0.25)
		Model.AttackKind.COUNTERABLE:
			return Color(0.25, 0.85, 1.0)
		Model.AttackKind.GRAB:
			return GRAB_COLOR
		_:
			return Color(1.0, 0.25, 0.25)

func _attack_label() -> String:
	match current_attack:
		Model.AttackKind.BLOCKABLE:
			return "YELLOW: block with RMB in Guard"
		Model.AttackKind.COUNTERABLE:
			return "CYAN: press E in the riposte window"
		Model.AttackKind.GRAB:
			return "PURPLE GRAB: dodge or step out"
		_:
			return "RED: dodge with Space or move away"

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
