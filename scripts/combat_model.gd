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
const BLOCK_MAX_DURATION := 2.0
# Central guard-drop tuning. Every way of losing the guard (voluntary release,
# cancelling into an attack, a blocked hit, a spent duration) shares one re-block
# lockout that is at least as long as the block itself, so releasing and
# re-pressing can never refresh the meter for free.
const BLOCK_REBLOCK_RELEASE := 2.0
const BLOCK_REBLOCK_CANCEL := 2.2
const BLOCK_REBLOCK_HIT := 2.4
const BLOCK_REBLOCK_EXPIRE := 2.6
const DODGE_DURATION := 0.35
const DASH_DURATION := 0.18
const GRAB_HOLD_DURATION := 1.4
const GRAB_ESCAPE_DELAY := 0.4
const GRABBED_DURATION := 1.8
const AERIAL_WINDOW_DURATION := 1.4
const TARGET_CONTROL_DURATION := 2.0
const RECOVERY_MOVE_SCALE := 0.6

# One direction/range rule per action. "cone" is the half-angle in degrees from
# the committed facing; 180 means the action does not care about direction.
# The block cone below is a separate defensive rule and is not part of this table.
const ATTACK_TUNING := {
	"basic_attack": {"range": 96.0, "cone": 65.0},
	"spender": {"range": 96.0, "cone": 55.0},
	"grab": {"range": 112.0, "cone": 50.0},
	"throw": {"range": 170.0, "cone": 90.0},
	"launcher": {"range": 100.0, "cone": 50.0},
	"aerial": {"range": 130.0, "cone": 180.0},
	"riposte": {"range": 110.0, "cone": 70.0},
	"finisher": {"range": 110.0, "cone": 65.0},
	"enemy_blockable": {"range": 118.0, "cone": 55.0},
	"enemy_counterable": {"range": 118.0, "cone": 45.0},
	"enemy_unblockable": {"range": 145.0, "cone": 60.0},
	"enemy_grab": {"range": 125.0, "cone": 40.0},
}

# Start-up / active / recovery in seconds plus the movement scale during the
# committed start-up and active window. 0.0 roots the player, 1.0 is free.
const ACTION_TIMING := {
	"basic_attack": {"startup": 0.10, "active": 0.10, "recovery": 0.20, "move": 0.0},
	"spender": {"startup": 0.14, "active": 0.12, "recovery": 0.26, "move": 0.0},
	"grab": {"startup": 0.10, "active": 0.08, "recovery": 0.16, "move": 0.15},
	"throw": {"startup": 0.12, "active": 0.10, "recovery": 0.24, "move": 0.0},
	"launcher": {"startup": 0.12, "active": 0.12, "recovery": 0.22, "move": 0.0},
	"aerial": {"startup": 0.08, "active": 0.10, "recovery": 0.20, "move": 0.2},
	"riposte": {"startup": 0.08, "active": 0.10, "recovery": 0.18, "move": 0.0},
	"finisher": {"startup": 0.12, "active": 0.12, "recovery": 0.24, "move": 0.0},
	"enemy_blockable": {"startup": 0.9, "active": 0.12, "recovery": 0.9, "move": 0.0},
	"enemy_counterable": {"startup": 1.0, "active": 0.12, "recovery": 0.9, "move": 0.0},
	"enemy_unblockable": {"startup": 1.1, "active": 0.14, "recovery": 1.0, "move": 0.0},
	"enemy_grab": {"startup": 1.0, "active": 0.12, "recovery": 0.9, "move": 0.0},
}

# Every combat action lives in one cooldown table: seconds of lockout after a
# successful start. Raw movement, mouse aim, soft lock and the camera are never
# gated here; only committed combat actions are.
const COOLDOWN_DURATIONS := {
	"basic_attack": 0.55,
	"spender": 1.2,
	"block_release": BLOCK_REBLOCK_RELEASE,
	"block_cancel": BLOCK_REBLOCK_CANCEL,
	"block_hit": BLOCK_REBLOCK_HIT,
	"block_expire": BLOCK_REBLOCK_EXPIRE,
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
	"block_cancel": "Block cancel",
	"block_hit": "Block impact",
	"block_expire": "Block duration",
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
var block_time_left := 0.0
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
var commit_action := ""
var commit_phase := ""
var commit_time_left := 0.0
var commit_elapsed := 0.0
var commit_total := 0.0
var commit_direction := Vector2.RIGHT
var hit_pending := false
var enemy_kind := -1
var enemy_phase := ""
var enemy_time_left := 0.0
var enemy_direction := Vector2.RIGHT
var enemy_hit_pending := false
var counter_window_opened := false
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
	block_time_left = 0.0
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
	_cancel_commit()
	cancel_enemy_attack()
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
	if blocking:
		block_time_left = maxf(0.0, block_time_left - delta)
		if block_time_left <= 0.0:
			_drop_guard("block_expire", true)
			_result(true, "block_expired")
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
	_tick_commit(delta)
	_tick_enemy(delta)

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

# --- direction and timing tables -------------------------------------------

static func attack_tuning(action: String) -> Dictionary:
	return ATTACK_TUNING.get(action, {"range": 0.0, "cone": 0.0})

static func timing(action: String) -> Dictionary:
	return ACTION_TIMING.get(action, {"startup": 0.0, "active": 0.0, "recovery": 0.0, "move": 1.0})

static func in_attack_range(action: String, distance: float) -> bool:
	return distance <= float(attack_tuning(action)["range"])

static func in_attack_cone(action: String, forward: Vector2, to_target: Vector2) -> bool:
	var cone := float(attack_tuning(action)["cone"])
	if cone >= 180.0:
		return true
	if forward.length_squared() < 0.001 or to_target.length_squared() < 0.001:
		return false
	return forward.normalized().dot(to_target.normalized()) >= cos(deg_to_rad(cone))

static func hits_target(action: String, forward: Vector2, to_target: Vector2) -> bool:
	return in_attack_range(action, to_target.length()) and in_attack_cone(action, forward, to_target)

static func enemy_action_key(kind: int) -> String:
	match kind:
		AttackKind.COUNTERABLE:
			return "enemy_counterable"
		AttackKind.UNBLOCKABLE:
			return "enemy_unblockable"
		AttackKind.GRAB:
			return "enemy_grab"
	return "enemy_blockable"

func enemy_tuning() -> Dictionary:
	return attack_tuning(enemy_action_key(maxi(enemy_kind, 0)))

# --- player commitment -----------------------------------------------------

func is_committed() -> bool:
	return commit_phase == "startup" or commit_phase == "active"

func is_busy() -> bool:
	return commit_phase != ""

func has_pending_hit() -> bool:
	return hit_pending

func commit_progress() -> float:
	if commit_total <= 0.0:
		return 0.0
	return clampf(commit_elapsed / commit_total, 0.0, 1.0)

func commit_phase_ratio() -> float:
	if commit_action == "":
		return 0.0
	var duration := float(timing(commit_action).get(commit_phase, 0.0))
	if duration <= 0.0:
		return 0.0
	return clampf(1.0 - commit_time_left / duration, 0.0, 1.0)

func move_scale() -> float:
	if knocked_down or grabbed:
		return 0.0
	if is_committed():
		return float(timing(commit_action)["move"])
	if commit_phase == "recovery":
		return RECOVERY_MOVE_SCALE
	return 1.0

func resolve_attack(to_target: Vector2) -> Dictionary:
	if not hit_pending:
		return _result(false, "no_pending_hit")
	hit_pending = false
	var action := commit_action
	if not hits_target(action, commit_direction, to_target):
		return _result(true, "attack_miss", {"action": action})
	var result: Dictionary
	match action:
		"basic_attack":
			result = _basic_hit()
		"spender":
			result = _spender_hit()
		"riposte":
			result = _riposte_hit()
		"finisher":
			result = _finisher_hit()
		"grab":
			result = _grab_hit()
		"throw":
			result = _throw_target()
		"launcher":
			result = _launcher_hit()
		"aerial":
			result = _aerial_follow_up()
		_:
			result = _result(false, "unknown_action")
	if dummy_hp <= 0:
		cancel_enemy_attack()
	return result

# --- enemy attack commitment ----------------------------------------------

func begin_enemy_attack(kind: int, to_player: Vector2) -> void:
	if player_hp <= 0 or dummy_hp <= 0:
		return
	enemy_kind = kind
	enemy_direction = to_player.normalized() if to_player.length_squared() > 0.001 else Vector2.RIGHT
	enemy_phase = "startup"
	enemy_time_left = float(timing(enemy_action_key(kind))["startup"])
	enemy_hit_pending = false
	counter_window_opened = false

func cancel_enemy_attack() -> void:
	enemy_kind = -1
	enemy_phase = ""
	enemy_time_left = 0.0
	enemy_hit_pending = false
	counter_window_opened = false

func has_enemy_hit() -> bool:
	return enemy_hit_pending

# The attack keeps the direction it locked when the telegraph started.
func resolve_enemy_attack(to_player: Vector2, block_facing: bool) -> Dictionary:
	if not enemy_hit_pending:
		return _result(false, "no_enemy_hit")
	enemy_hit_pending = false
	var action := enemy_action_key(enemy_kind)
	if not hits_target(action, enemy_direction, to_player):
		return _result(true, "avoided")
	return resolve_incoming(enemy_kind, true, block_facing)

# --- block ---------------------------------------------------------------

func block_ratio() -> float:
	if not blocking:
		return 0.0
	return clampf(block_time_left / BLOCK_MAX_DURATION, 0.0, 1.0)

func set_blocking(requested: bool) -> bool:
	if not requested:
		if blocking:
			_drop_guard("block_release", false)
		block_released = true
		return false
	if blocking:
		return true
	if not can_act() or stance != Stance.GUARD or is_committed():
		return false
	if not block_released:
		return false
	for action in ["block_release", "block_cancel", "block_hit", "block_expire"]:
		if not is_action_ready(action):
			return false
	blocking = true
	block_time_left = BLOCK_MAX_DURATION
	return true

# The only path that lowers the guard.
func _drop_guard(cooldown_action: String, require_release: bool) -> void:
	blocking = false
	block_time_left = 0.0
	block_released = not require_release
	_start_cooldown(cooldown_action)

func switch_stance() -> Dictionary:
	var gate := _action_gate()
	if not gate.is_empty():
		return gate
	if not is_action_ready("stance_switch"):
		return _cooldown_failure("stance_switch")
	if blocking:
		_drop_guard("block_cancel", true)
	stance = Stance.FLOW if stance == Stance.GUARD else Stance.GUARD
	_start_cooldown("stance_switch")
	if combo_window_left > 0.0 and stance == Stance.FLOW:
		return _result(true, "stance_combo_ready")
	return _result(true, "stance_switched")

func open_counter_window(duration: float = 0.45) -> void:
	if can_act():
		counter_window_left = maxf(counter_window_left, duration)

# --- player actions -------------------------------------------------------

func try_dodge() -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if is_committed():
		return _result(false, "committed", {"action": commit_action})
	if not is_action_ready("dodge"):
		return _cooldown_failure("dodge")
	_cancel_commit()
	dodge_time_left = DODGE_DURATION
	_start_cooldown("dodge")
	return _result(true, "dodge")

func try_dash() -> Dictionary:
	if not can_act() or is_dodging():
		return _result(false, "unavailable")
	if is_committed():
		return _result(false, "committed", {"action": commit_action})
	if not is_action_ready("dash"):
		return _cooldown_failure("dash")
	_cancel_commit()
	dash_time_left = DASH_DURATION
	_start_cooldown("dash")
	return _result(true, "dash")

func try_basic_attack(forward: Vector2, to_target: Vector2) -> Dictionary:
	var gate := _action_gate()
	if not gate.is_empty():
		return gate
	if not is_action_ready("basic_attack"):
		return _cooldown_failure("basic_attack")
	if not hits_target("basic_attack", forward, to_target):
		return _result(false, "out_of_range_or_facing", {"action": "basic_attack"})
	_begin_commit("basic_attack", forward)
	_start_cooldown("basic_attack")
	return _result(true, "basic_attack_started", {"action": "basic_attack"})

func try_spender(forward: Vector2, to_target: Vector2) -> Dictionary:
	var gate := _action_gate()
	if not gate.is_empty():
		return gate
	if not is_action_ready("spender"):
		return _cooldown_failure("spender")
	if stance != Stance.FLOW:
		return _result(false, "requires_flow")
	if focus < 2:
		return _result(false, "not_enough_focus")
	if not hits_target("spender", forward, to_target):
		return _result(false, "out_of_range_or_facing", {"action": "spender"})
	focus -= 2
	_begin_commit("spender", forward)
	_start_cooldown("spender")
	return _result(true, "spender_started", {"action": "spender"})

# F is contextual: a fresh press grabs, a press inside the hold window throws.
func try_grab(forward: Vector2, to_target: Vector2) -> Dictionary:
	var gate := _action_gate()
	if not gate.is_empty():
		return gate
	if stance != Stance.FLOW:
		return _result(false, "requires_flow")
	if grab_window_left > 0.0:
		if not is_action_ready("throw"):
			return _cooldown_failure("throw")
		_begin_commit("throw", forward)
		_start_cooldown("throw")
		return _result(true, "throw_started", {"action": "throw"})
	if not is_action_ready("grab"):
		return _cooldown_failure("grab")
	if not hits_target("grab", forward, to_target):
		return _result(false, "out_of_range_or_facing", {"action": "grab"})
	_begin_commit("grab", forward)
	_start_cooldown("grab")
	return _result(true, "grab_started", {"action": "grab"})

# C is contextual: Guard launches, Flow finishes an already airborne target.
func try_launcher(forward: Vector2, to_target: Vector2) -> Dictionary:
	var gate := _action_gate()
	if not gate.is_empty():
		return gate
	if target_airborne:
		if stance != Stance.FLOW:
			return _result(false, "requires_flow")
		if not is_action_ready("aerial"):
			return _cooldown_failure("aerial")
		if not hits_target("aerial", forward, to_target):
			return _result(false, "out_of_range_or_facing", {"action": "aerial"})
		_begin_commit("aerial", forward)
		_start_cooldown("aerial")
		return _result(true, "aerial_started", {"action": "aerial"})
	if stance != Stance.GUARD:
		return _result(false, "requires_guard")
	if not is_action_ready("launcher"):
		return _cooldown_failure("launcher")
	if not hits_target("launcher", forward, to_target):
		return _result(false, "out_of_range_or_facing", {"action": "launcher"})
	_begin_commit("launcher", forward)
	_start_cooldown("launcher")
	return _result(true, "launcher_started", {"action": "launcher"})

func try_context(forward: Vector2 = Vector2.RIGHT, to_target: Vector2 = Vector2.RIGHT) -> Dictionary:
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
	if is_committed():
		return _result(false, "committed", {"action": commit_action})
	if counter_window_left > 0.0:
		if not is_action_ready("riposte"):
			return _cooldown_failure("riposte")
		if not hits_target("riposte", forward, to_target):
			return _result(false, "out_of_range_or_facing", {"action": "riposte"})
		_begin_commit("riposte", forward)
		_start_cooldown("riposte")
		return _result(true, "riposte_started", {"action": "riposte"})
	if combo_window_left > 0.0:
		if not is_action_ready("finisher"):
			return _cooldown_failure("finisher")
		if not hits_target("finisher", forward, to_target):
			return _result(false, "out_of_range_or_facing", {"action": "finisher"})
		_begin_commit("finisher", forward)
		_start_cooldown("finisher")
		return _result(true, "finisher_started", {"action": "finisher"})
	return _result(false, "no_context_action")

static func is_in_block_cone(facing_direction: Vector2, attacker_direction: Vector2) -> bool:
	if facing_direction.length_squared() < 0.001 or attacker_direction.length_squared() < 0.001:
		return false
	return facing_direction.normalized().dot(attacker_direction.normalized()) >= BLOCK_FACING_DOT

# Effect resolution for one incoming attack that already passed its geometry check.
func resolve_incoming(kind: int, in_range: bool, facing: bool) -> Dictionary:
	if player_hp <= 0 or dummy_hp <= 0:
		return _result(false, "unavailable")
	if not in_range or is_dodging():
		return _result(true, "avoided")
	match kind:
		AttackKind.BLOCKABLE:
			if stance == Stance.GUARD and blocking and facing:
				_drop_guard("block_hit", true)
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
	if is_committed():
		return "Committed: %s - finish the motion" % _commit_label()
	if commit_phase == "recovery":
		return "Recovering from %s" % _commit_label()
	if grab_window_left > 0.0:
		if stance != Stance.FLOW:
			return "Holding target - Q to Flow, then F throws (window %.1fs)" % grab_window_left
		return "F: throw the grabbed target (%s, window %.1fs)" % [_cooldown_text("throw"), grab_window_left]
	if target_airborne:
		if stance == Stance.FLOW:
			return "C in range: aerial follow-up %s (window %.1fs)" % [_cooldown_text("aerial"), aerial_window_left]
		return "Q to Flow, then C in range: aerial follow-up (window %.1fs)" % aerial_window_left
	if counter_window_left > 0.0:
		return "E in front: RIPOSTE now (%s)" % _cooldown_text("riposte")
	if combo_window_left > 0.0:
		if stance == Stance.FLOW:
			return "E in front: stance-combo finisher (%s)" % _cooldown_text("finisher")
		return "E: finisher, or Q to Flow for a stronger combo"
	if stance == Stance.GUARD:
		return "RMB block (2s) | C launcher in front %s | F grab in front needs Flow" % _cooldown_text("launcher")
	return "LMB build Focus in front | RMB burst %s | F grab %s | C aerial after launcher" % [_cooldown_text("spender"), _cooldown_text("grab")]

func _cooldown_text(action: String) -> String:
	var left := cooldown_left(action)
	return "ready" if left <= 0.0 else "%.1fs" % left

func _commit_label() -> String:
	return String(COOLDOWN_LABELS.get(commit_action, commit_action))

func _begin_commit(action: String, direction: Vector2) -> void:
	var table := timing(action)
	if blocking:
		_drop_guard("block_cancel", true)
	commit_action = action
	commit_phase = "startup"
	commit_time_left = float(table["startup"])
	commit_total = float(table["startup"]) + float(table["active"]) + float(table["recovery"])
	commit_elapsed = 0.0
	commit_direction = direction.normalized() if direction.length_squared() > 0.001 else Vector2.RIGHT
	hit_pending = false

func _cancel_commit() -> void:
	commit_action = ""
	commit_phase = ""
	commit_time_left = 0.0
	commit_elapsed = 0.0
	commit_total = 0.0
	hit_pending = false

func _tick_commit(delta: float) -> void:
	if commit_phase == "":
		return
	commit_elapsed += delta
	commit_time_left -= delta
	while commit_time_left <= 0.0 and commit_phase != "":
		var table := timing(commit_action)
		match commit_phase:
			"startup":
				commit_phase = "active"
				hit_pending = true
				commit_time_left += float(table["active"])
			"active":
				commit_phase = "recovery"
				hit_pending = false
				commit_time_left += float(table["recovery"])
			_:
				_cancel_commit()
				return

func _tick_enemy(delta: float) -> void:
	if enemy_phase == "":
		return
	enemy_time_left -= delta
	if enemy_phase == "startup" and not counter_window_opened and enemy_kind == AttackKind.COUNTERABLE:
		if enemy_time_left <= 0.45:
			counter_window_opened = true
			open_counter_window(0.45)
	while enemy_time_left <= 0.0 and enemy_phase != "":
		var table := timing(enemy_action_key(enemy_kind))
		match enemy_phase:
			"startup":
				enemy_phase = "active"
				enemy_hit_pending = true
				enemy_time_left += float(table["active"])
			"active":
				enemy_phase = "recovery"
				enemy_hit_pending = false
				enemy_time_left += float(table["recovery"])
			_:
				cancel_enemy_attack()
				return

func _basic_hit() -> Dictionary:
	dummy_hp = maxi(0, dummy_hp - 1)
	focus = mini(MAX_FOCUS, focus + 1)
	return _result(true, "basic_hit", {"damage": 1, "dummy_defeated": dummy_hp == 0})

func _spender_hit() -> Dictionary:
	dummy_hp = maxi(0, dummy_hp - 2)
	return _result(true, "spender_hit", {"damage": 2, "dummy_defeated": dummy_hp == 0})

func _riposte_hit() -> Dictionary:
	counter_window_left = 0.0
	combo_window_left = COMBO_WINDOW_DURATION
	focus = mini(MAX_FOCUS, focus + 1)
	return _result(true, "riposte", {"combo_window": combo_window_left})

func _finisher_hit() -> Dictionary:
	var damage := 3 if stance == Stance.FLOW else 2
	dummy_hp = maxi(0, dummy_hp - damage)
	combo_window_left = 0.0
	return _result(true, "finisher", {
		"damage": damage,
		"stance_combo": stance == Stance.FLOW,
		"dummy_defeated": dummy_hp == 0
	})

func _grab_hit() -> Dictionary:
	grab_window_left = GRAB_HOLD_DURATION
	_begin_target_control("held", GRAB_HOLD_DURATION)
	return _result(true, "grab", {"hold_window": grab_window_left})

func _throw_target() -> Dictionary:
	var damage := 2
	dummy_hp = maxi(0, dummy_hp - damage)
	grab_window_left = 0.0
	_begin_target_control("knockdown", TARGET_CONTROL_DURATION)
	return _result(true, "throw", {
		"damage": damage,
		"target_knockdown": true,
		"dummy_defeated": dummy_hp == 0
	})

func _launcher_hit() -> Dictionary:
	aerial_window_left = AERIAL_WINDOW_DURATION
	target_airborne = true
	_begin_target_control("airborne", AERIAL_WINDOW_DURATION)
	return _result(true, "launcher", {"aerial_window": aerial_window_left})

func _aerial_follow_up() -> Dictionary:
	var damage := 3
	dummy_hp = maxi(0, dummy_hp - damage)
	aerial_window_left = 0.0
	target_airborne = false
	_begin_target_control("knockdown", TARGET_CONTROL_DURATION)
	return _result(true, "aerial_hit", {
		"damage": damage,
		"bonus": true,
		"target_knockdown": true,
		"dummy_defeated": dummy_hp == 0
	})

func _begin_target_control(kind: String, duration: float) -> void:
	target_control_kind = kind
	target_control_left = duration
	cancel_enemy_attack()

func _action_gate() -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if is_committed():
		return _result(false, "committed", {"action": commit_action})
	return {}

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
	if blocking:
		_drop_guard("block_cancel", true)
	dodge_time_left = 0.0
	dash_time_left = 0.0
	counter_window_left = 0.0
	combo_window_left = 0.0
	grab_window_left = 0.0
	aerial_window_left = 0.0
	target_airborne = false
	target_control_left = 0.0
	target_control_kind = ""
	_cancel_commit()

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
	if blocking:
		_drop_guard("block_cancel", true)
	dodge_time_left = 0.0
	dash_time_left = 0.0
	counter_window_left = 0.0
	combo_window_left = 0.0
	grab_window_left = 0.0
	aerial_window_left = 0.0
	target_airborne = false
	target_control_left = 0.0
	target_control_kind = ""
	_cancel_commit()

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
