class_name CombatModel
extends RefCounted

enum Stance { GUARD, FLOW }
enum AttackKind { BLOCKABLE, COUNTERABLE, UNBLOCKABLE, GRAB }

const MAX_FOCUS := 3
const MAX_PLAYER_HP := 5
const MAX_DUMMY_HP := 8
const COMBO_WINDOW_DURATION := 2.5
const KNOCKDOWN_ESCAPE_DELAY := 0.35
const KNOCKDOWN_DURATION := 2.0
const BLOCK_FACING_DOT := 0.5
const DODGE_DURATION := 0.35
const DASH_DURATION := 0.18
const GRAB_HOLD_DURATION := 1.4
const GRAB_ESCAPE_DELAY := 0.4
const GRABBED_DURATION := 1.8
const AERIAL_WINDOW_DURATION := 1.4
const TARGET_CONTROL_DURATION := 2.0

# Every combat action lives in one cooldown table: seconds of lockout after a
# successful use. Raw movement, mouse aim, soft lock and the camera are never
# gated here; only committed combat actions are.
const COOLDOWN_DURATIONS := {
	"basic_attack": 0.4,
	"spender": 1.2,
	"block_release": 0.3,
	"block_hit": 1.0,
	"stance_switch": 0.4,
	"dodge": 0.9,
	"dash": 1.2,
	"riposte": 1.0,
	"finisher": 1.5,
	"knockdown_escape": 2.0,
	"grab_escape": 2.0,
	"grab": 2.5,
	"throw": 2.0,
	"launcher": 3.0,
	"aerial": 2.0,
}

const COOLDOWN_LABELS := {
	"basic_attack": "LMB attack",
	"spender": "RMB Focus burst",
	"block_release": "Block release",
	"block_hit": "Block impact",
	"stance_switch": "Q stance",
	"dodge": "Space dodge",
	"dash": "Shift dash",
	"riposte": "E riposte",
	"finisher": "E finisher",
	"knockdown_escape": "E KD escape",
	"grab_escape": "E grab escape",
	"grab": "F grab",
	"throw": "F throw",
	"launcher": "C launcher",
	"aerial": "C aerial",
}

var stance: int = Stance.GUARD
var focus := 0
var player_hp := MAX_PLAYER_HP
var dummy_hp := MAX_DUMMY_HP
var blocking := false
var block_released := true
var dodge_time_left := 0.0
var dash_time_left := 0.0
var counter_window_left := 0.0
var combo_window_left := 0.0
var knocked_down := false
var knockdown_elapsed := 0.0
var knockdown_time_left := 0.0
var grabbed := false
var grabbed_elapsed := 0.0
var grabbed_time_left := 0.0
var grab_window_left := 0.0
var aerial_window_left := 0.0
var target_airborne := false
var target_control_left := 0.0
var target_control_kind := ""
var cooldowns: Dictionary = {}
var last_event := ""
var event_serial := 0

func _init() -> void:
	_clear_cooldowns()

func _clear_cooldowns() -> void:
	cooldowns.clear()
	for action in COOLDOWN_DURATIONS:
		cooldowns[action] = 0.0

func reset() -> void:
	stance = Stance.GUARD
	focus = 0
	player_hp = MAX_PLAYER_HP
	dummy_hp = MAX_DUMMY_HP
	blocking = false
	block_released = true
	dodge_time_left = 0.0
	dash_time_left = 0.0
	counter_window_left = 0.0
	combo_window_left = 0.0
	knocked_down = false
	knockdown_elapsed = 0.0
	knockdown_time_left = 0.0
	grabbed = false
	grabbed_elapsed = 0.0
	grabbed_time_left = 0.0
	grab_window_left = 0.0
	aerial_window_left = 0.0
	target_airborne = false
	target_control_left = 0.0
	target_control_kind = ""
	_clear_cooldowns()
	event_serial = 0
	_result(true, "reset")

func tick(delta: float) -> void:
	for action in cooldowns:
		cooldowns[action] = maxf(0.0, float(cooldowns[action]) - delta)
	dodge_time_left = maxf(0.0, dodge_time_left - delta)
	dash_time_left = maxf(0.0, dash_time_left - delta)
	counter_window_left = maxf(0.0, counter_window_left - delta)
	combo_window_left = maxf(0.0, combo_window_left - delta)
	if grab_window_left > 0.0:
		grab_window_left = maxf(0.0, grab_window_left - delta)
		if grab_window_left <= 0.0 and target_control_kind == "held":
			target_control_left = 0.0
			target_control_kind = ""
			_result(true, "grab_released")
	if aerial_window_left > 0.0:
		aerial_window_left = maxf(0.0, aerial_window_left - delta)
		if aerial_window_left <= 0.0 and target_airborne:
			target_airborne = false
			target_control_left = 0.0
			target_control_kind = ""
			_result(true, "target_landed")
	if target_control_left > 0.0 and target_control_kind != "held":
		target_control_left = maxf(0.0, target_control_left - delta)
		if target_control_left <= 0.0:
			target_control_kind = ""
	if grabbed:
		grabbed_elapsed += delta
		grabbed_time_left = maxf(0.0, grabbed_time_left - delta)
		if grabbed_time_left <= 0.0:
			_release_grab("grab_auto_recover")
	if knocked_down:
		knockdown_elapsed += delta
		knockdown_time_left = maxf(0.0, knockdown_time_left - delta)
		if knockdown_time_left <= 0.0:
			_recover_from_knockdown("auto_recover")

func cooldown_left(action: String) -> float:
	return float(cooldowns.get(action, 0.0))

func is_action_ready(action: String) -> bool:
	return cooldown_left(action) <= 0.0

func is_dodging() -> bool:
	return dodge_time_left > 0.0

func is_dashing() -> bool:
	return dash_time_left > 0.0

func can_act() -> bool:
	return player_hp > 0 and dummy_hp > 0 and not knocked_down and not grabbed

func stance_name() -> String:
	return "Guard" if stance == Stance.GUARD else "Flow"

func set_blocking(requested: bool) -> bool:
	if not requested:
		block_released = true
		if blocking:
			blocking = false
			_start_cooldown("block_release")
		return false
	if blocking:
		return true
	if not can_act() or stance != Stance.GUARD:
		return false
	if not block_released or not is_action_ready("block_release") or not is_action_ready("block_hit"):
		return false
	blocking = true
	return true

func switch_stance() -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if not is_action_ready("stance_switch"):
		return _cooldown_failure("stance_switch")
	blocking = false
	stance = Stance.FLOW if stance == Stance.GUARD else Stance.GUARD
	_start_cooldown("stance_switch")
	if combo_window_left > 0.0 and stance == Stance.FLOW:
		return _result(true, "stance_combo_ready")
	return _result(true, "stance_switched")

func try_dodge() -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if not is_action_ready("dodge"):
		return _cooldown_failure("dodge")
	dodge_time_left = DODGE_DURATION
	_start_cooldown("dodge")
	return _result(true, "dodge")

func try_dash() -> Dictionary:
	if not can_act() or is_dodging():
		return _result(false, "unavailable")
	if not is_action_ready("dash"):
		return _cooldown_failure("dash")
	dash_time_left = DASH_DURATION
	_start_cooldown("dash")
	return _result(true, "dash")

func open_counter_window(duration: float = 0.45) -> void:
	if can_act():
		counter_window_left = maxf(counter_window_left, duration)

func try_basic_attack(in_range: bool, facing: bool) -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if not is_action_ready("basic_attack"):
		return _cooldown_failure("basic_attack")
	if not in_range or not facing:
		return _result(false, "out_of_range_or_facing")
	dummy_hp = maxi(0, dummy_hp - 1)
	focus = mini(MAX_FOCUS, focus + 1)
	_start_cooldown("basic_attack")
	return _result(true, "basic_hit", {"damage": 1, "dummy_defeated": dummy_hp == 0})

func try_spender(in_range: bool, facing: bool) -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if not is_action_ready("spender"):
		return _cooldown_failure("spender")
	if stance != Stance.FLOW:
		return _result(false, "requires_flow")
	if focus < 2:
		return _result(false, "not_enough_focus")
	if not in_range or not facing:
		return _result(false, "out_of_range_or_facing")
	focus -= 2
	dummy_hp = maxi(0, dummy_hp - 2)
	_start_cooldown("spender")
	return _result(true, "spender_hit", {"damage": 2, "dummy_defeated": dummy_hp == 0})

# F is contextual: a fresh press grabs, a press inside the hold window throws.
func try_grab(in_range: bool = true, facing: bool = true) -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if stance != Stance.FLOW:
		return _result(false, "requires_flow")
	if grab_window_left > 0.0:
		if not is_action_ready("throw"):
			return _cooldown_failure("throw")
		return _throw_target()
	if not is_action_ready("grab"):
		return _cooldown_failure("grab")
	if not in_range or not facing:
		return _result(false, "out_of_range_or_facing")
	grab_window_left = GRAB_HOLD_DURATION
	target_control_left = GRAB_HOLD_DURATION
	target_control_kind = "held"
	_start_cooldown("grab")
	return _result(true, "grab", {"hold_window": grab_window_left})

# C is contextual: Guard launches, Flow finishes an already airborne target.
func try_launcher(in_range: bool = true, facing: bool = true) -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if target_airborne:
		if stance != Stance.FLOW:
			return _result(false, "requires_flow")
		if not is_action_ready("aerial"):
			return _cooldown_failure("aerial")
		if not in_range:
			return _result(false, "out_of_range_or_facing")
		return _aerial_follow_up()
	if stance != Stance.GUARD:
		return _result(false, "requires_guard")
	if not is_action_ready("launcher"):
		return _cooldown_failure("launcher")
	if not in_range or not facing:
		return _result(false, "out_of_range_or_facing")
	target_airborne = true
	target_control_kind = "airborne"
	target_control_left = AERIAL_WINDOW_DURATION
	aerial_window_left = AERIAL_WINDOW_DURATION
	_start_cooldown("launcher")
	return _result(true, "launcher", {"aerial_window": aerial_window_left})

func try_context(in_range: bool = true, facing: bool = true) -> Dictionary:
	if player_hp <= 0 or dummy_hp <= 0:
		return _result(false, "unavailable")
	if grabbed:
		if grabbed_elapsed < GRAB_ESCAPE_DELAY:
			return _result(false, "escape_not_ready")
		if not is_action_ready("grab_escape"):
			return _cooldown_failure("grab_escape")
		_start_cooldown("grab_escape")
		_release_grab("grab_escape")
		return _result(true, "grab_escape")
	if knocked_down:
		if knockdown_elapsed < KNOCKDOWN_ESCAPE_DELAY:
			return _result(false, "escape_not_ready")
		if not is_action_ready("knockdown_escape"):
			return _cooldown_failure("knockdown_escape")
		_start_cooldown("knockdown_escape")
		_recover_from_knockdown("escape")
		return _result(true, "escape")
	if counter_window_left > 0.0:
		if not is_action_ready("riposte"):
			return _cooldown_failure("riposte")
		if not in_range or not facing:
			return _result(false, "out_of_range_or_facing")
		counter_window_left = 0.0
		combo_window_left = COMBO_WINDOW_DURATION
		focus = mini(MAX_FOCUS, focus + 1)
		_start_cooldown("riposte")
		return _result(true, "riposte", {"combo_window": combo_window_left})
	if combo_window_left > 0.0:
		if not is_action_ready("finisher"):
			return _cooldown_failure("finisher")
		if not in_range or not facing:
			return _result(false, "out_of_range_or_facing")
		var damage := 3 if stance == Stance.FLOW else 2
		dummy_hp = maxi(0, dummy_hp - damage)
		combo_window_left = 0.0
		_start_cooldown("finisher")
		return _result(true, "finisher", {
			"damage": damage,
			"stance_combo": stance == Stance.FLOW,
			"dummy_defeated": dummy_hp == 0
		})
	return _result(false, "no_context_action")

static func is_in_block_cone(facing_direction: Vector2, attacker_direction: Vector2) -> bool:
	if facing_direction.length_squared() < 0.001 or attacker_direction.length_squared() < 0.001:
		return false
	return facing_direction.normalized().dot(attacker_direction.normalized()) >= BLOCK_FACING_DOT

func resolve_incoming(kind: int, in_range: bool, facing: bool) -> Dictionary:
	if player_hp <= 0 or dummy_hp <= 0:
		return _result(false, "unavailable")
	if not in_range or is_dodging():
		return _result(true, "avoided")
	match kind:
		AttackKind.BLOCKABLE:
			if stance == Stance.GUARD and blocking and facing:
				blocking = false
				block_released = false
				_start_cooldown("block_hit")
				return _result(true, "blocked")
			_damage_player(1)
			if player_hp <= 0:
				return _result(true, "defeat", {"damage": 1})
			return _result(true, "hit", {"damage": 1})
		AttackKind.COUNTERABLE:
			counter_window_left = 0.0
			_damage_player(1)
			if player_hp <= 0:
				return _result(true, "defeat", {"damage": 1})
			return _result(true, "hit", {"damage": 1})
		AttackKind.UNBLOCKABLE:
			_damage_player(1)
			if player_hp <= 0:
				return _result(true, "defeat", {"damage": 1})
			_apply_knockdown()
			return _result(true, "knockdown", {"damage": 1})
		AttackKind.GRAB:
			_apply_grab()
			return _result(true, "grabbed", {"damage": 0})
	return _result(false, "unknown_attack")

func get_context_hint() -> String:
	if player_hp <= 0:
		return "Defeated - press R to reset"
	if dummy_hp <= 0:
		return "Dummy defeated - press R to reset"
	if grabbed:
		if grabbed_elapsed < GRAB_ESCAPE_DELAY:
			return "Grabbed - E escape unlocks in %.1fs" % (GRAB_ESCAPE_DELAY - grabbed_elapsed)
		if not is_action_ready("grab_escape"):
			return "Grabbed - E grab escape recharging %.1fs" % cooldown_left("grab_escape")
		return "E: break free from the grab"
	if knocked_down:
		if knockdown_elapsed >= KNOCKDOWN_ESCAPE_DELAY:
			if not is_action_ready("knockdown_escape"):
				return "Knocked down - escape recharging %.1fs" % cooldown_left("knockdown_escape")
			return "E: escape knockdown"
		return "Knocked down - escape input unlocks shortly"
	if grab_window_left > 0.0:
		if stance != Stance.FLOW:
			return "Holding target - Q to Flow, then F throws (window %.1fs)" % grab_window_left
		return "F: throw the grabbed target (%s, window %.1fs)" % [_cooldown_text("throw"), grab_window_left]
	if target_airborne:
		if stance == Stance.FLOW:
			return "C in range: aerial follow-up %s (window %.1fs)" % [_cooldown_text("aerial"), aerial_window_left]
		return "Q to Flow, then C in range: aerial follow-up (window %.1fs)" % aerial_window_left
	if counter_window_left > 0.0:
		return "E: RIPOSTE now (%s)" % _cooldown_text("riposte")
	if combo_window_left > 0.0:
		if stance == Stance.FLOW:
			return "E: stance-combo finisher (%s)" % _cooldown_text("finisher")
		return "E: finisher, or Q to Flow for a stronger combo"
	if stance == Stance.GUARD:
		return "RMB block | C launcher %s | F grab needs Flow | Shift dash %s" % [_cooldown_text("launcher"), _cooldown_text("dash")]
	return "LMB Focus build | RMB burst %s | F grab %s | C aerial after launcher" % [_cooldown_text("spender"), _cooldown_text("grab")]

func _cooldown_text(action: String) -> String:
	var left := cooldown_left(action)
	return "ready" if left <= 0.0 else "%.1fs" % left

func _throw_target() -> Dictionary:
	var damage := 2
	dummy_hp = maxi(0, dummy_hp - damage)
	grab_window_left = 0.0
	target_control_left = TARGET_CONTROL_DURATION
	target_control_kind = "knockdown"
	_start_cooldown("throw")
	return _result(true, "throw", {
		"damage": damage,
		"target_knockdown": true,
		"dummy_defeated": dummy_hp == 0
	})

func _aerial_follow_up() -> Dictionary:
	var damage := 3
	dummy_hp = maxi(0, dummy_hp - damage)
	aerial_window_left = 0.0
	target_airborne = false
	target_control_left = TARGET_CONTROL_DURATION
	target_control_kind = "knockdown"
	_start_cooldown("aerial")
	return _result(true, "aerial_hit", {
		"damage": damage,
		"bonus": true,
		"target_knockdown": true,
		"dummy_defeated": dummy_hp == 0
	})

func _start_cooldown(action: String) -> void:
	cooldowns[action] = float(COOLDOWN_DURATIONS.get(action, 0.0))

func _cooldown_failure(action: String) -> Dictionary:
	return _result(false, "cooldown", {"action": action, "remaining": cooldown_left(action)})

func _damage_player(amount: int) -> void:
	player_hp = maxi(0, player_hp - amount)

func _apply_knockdown() -> void:
	knocked_down = true
	knockdown_elapsed = 0.0
	knockdown_time_left = KNOCKDOWN_DURATION
	grabbed = false
	grabbed_elapsed = 0.0
	grabbed_time_left = 0.0
	blocking = false
	dash_time_left = 0.0
	counter_window_left = 0.0
	combo_window_left = 0.0
	grab_window_left = 0.0
	aerial_window_left = 0.0
	target_airborne = false
	target_control_left = 0.0
	target_control_kind = ""

func _recover_from_knockdown(event: String) -> void:
	knocked_down = false
	knockdown_elapsed = 0.0
	knockdown_time_left = 0.0
	_result(true, event)

func _apply_grab() -> void:
	grabbed = true
	grabbed_elapsed = 0.0
	grabbed_time_left = GRABBED_DURATION
	knocked_down = false
	knockdown_elapsed = 0.0
	knockdown_time_left = 0.0
	blocking = false
	dodge_time_left = 0.0
	dash_time_left = 0.0
	counter_window_left = 0.0
	combo_window_left = 0.0
	grab_window_left = 0.0
	aerial_window_left = 0.0
	target_airborne = false
	target_control_left = 0.0
	target_control_kind = ""

func _release_grab(event: String) -> void:
	grabbed = false
	grabbed_elapsed = 0.0
	grabbed_time_left = 0.0
	_result(true, event)

func _result(ok: bool, event: String, data: Dictionary = {}) -> Dictionary:
	var result := data.duplicate()
	result["ok"] = ok
	result["event"] = event
	last_event = event
	event_serial += 1
	return result
