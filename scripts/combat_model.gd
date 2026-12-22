class_name CombatModel
extends RefCounted

enum Stance { GUARD, FLOW }
enum AttackKind { BLOCKABLE, COUNTERABLE, UNBLOCKABLE }

const MAX_FOCUS := 3
const MAX_PLAYER_HP := 5
const MAX_DUMMY_HP := 8
const COMBO_WINDOW_DURATION := 2.5
const KNOCKDOWN_ESCAPE_DELAY := 0.35
const KNOCKDOWN_DURATION := 2.0
const BLOCK_FACING_DOT := 0.5

var stance: int = Stance.GUARD
var focus := 0
var player_hp := MAX_PLAYER_HP
var dummy_hp := MAX_DUMMY_HP
var blocking := false
var dodge_time_left := 0.0
var dodge_cooldown_left := 0.0
var counter_window_left := 0.0
var combo_window_left := 0.0
var knocked_down := false
var knockdown_elapsed := 0.0
var knockdown_time_left := 0.0
var last_event := ""
var event_serial := 0

func reset() -> void:
	stance = Stance.GUARD
	focus = 0
	player_hp = MAX_PLAYER_HP
	dummy_hp = MAX_DUMMY_HP
	blocking = false
	dodge_time_left = 0.0
	dodge_cooldown_left = 0.0
	counter_window_left = 0.0
	combo_window_left = 0.0
	knocked_down = false
	knockdown_elapsed = 0.0
	knockdown_time_left = 0.0
	event_serial = 0
	_result(true, "reset")

func tick(delta: float) -> void:
	dodge_time_left = maxf(0.0, dodge_time_left - delta)
	dodge_cooldown_left = maxf(0.0, dodge_cooldown_left - delta)
	counter_window_left = maxf(0.0, counter_window_left - delta)
	combo_window_left = maxf(0.0, combo_window_left - delta)
	if knocked_down:
		knockdown_elapsed += delta
		knockdown_time_left = maxf(0.0, knockdown_time_left - delta)
		if knockdown_time_left <= 0.0:
			_recover_from_knockdown("auto_recover")

func is_dodging() -> bool:
	return dodge_time_left > 0.0

func can_act() -> bool:
	return player_hp > 0 and dummy_hp > 0 and not knocked_down

func stance_name() -> String:
	return "Guard" if stance == Stance.GUARD else "Flow"

func set_blocking(value: bool) -> void:
	blocking = value and stance == Stance.GUARD and can_act()

func switch_stance() -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	blocking = false
	stance = Stance.FLOW if stance == Stance.GUARD else Stance.GUARD
	if combo_window_left > 0.0 and stance == Stance.FLOW:
		return _result(true, "stance_combo_ready")
	return _result(true, "stance_switched")

func try_dodge() -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if dodge_cooldown_left > 0.0:
		return _result(false, "cooldown")
	dodge_time_left = 0.35
	dodge_cooldown_left = 0.9
	return _result(true, "dodge")

func open_counter_window(duration: float = 0.45) -> void:
	if can_act():
		counter_window_left = maxf(counter_window_left, duration)

func try_basic_attack(in_range: bool, facing: bool) -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if not in_range or not facing:
		return _result(false, "out_of_range_or_facing")
	dummy_hp = maxi(0, dummy_hp - 1)
	focus = mini(MAX_FOCUS, focus + 1)
	return _result(true, "basic_hit", {"damage": 1, "dummy_defeated": dummy_hp == 0})

func try_spender(in_range: bool, facing: bool) -> Dictionary:
	if not can_act():
		return _result(false, "unavailable")
	if stance != Stance.FLOW:
		return _result(false, "requires_flow")
	if focus < 2:
		return _result(false, "not_enough_focus")
	if not in_range or not facing:
		return _result(false, "out_of_range_or_facing")
	focus -= 2
	dummy_hp = maxi(0, dummy_hp - 2)
	return _result(true, "spender_hit", {"damage": 2, "dummy_defeated": dummy_hp == 0})

func try_context(in_range: bool = true, facing: bool = true) -> Dictionary:
	if player_hp <= 0 or dummy_hp <= 0:
		return _result(false, "unavailable")
	if knocked_down:
		if knockdown_elapsed < KNOCKDOWN_ESCAPE_DELAY:
			return _result(false, "escape_not_ready")
		_recover_from_knockdown("escape")
		return _result(true, "escape")
	if counter_window_left > 0.0:
		if not in_range or not facing:
			return _result(false, "out_of_range_or_facing")
		counter_window_left = 0.0
		combo_window_left = COMBO_WINDOW_DURATION
		focus = mini(MAX_FOCUS, focus + 1)
		return _result(true, "riposte", {"combo_window": combo_window_left})
	if combo_window_left > 0.0:
		if not in_range or not facing:
			return _result(false, "out_of_range_or_facing")
		var damage := 3 if stance == Stance.FLOW else 2
		dummy_hp = maxi(0, dummy_hp - damage)
		combo_window_left = 0.0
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
	return _result(false, "unknown_attack")

func get_context_hint() -> String:
	if player_hp <= 0:
		return "Defeated - press R to reset"
	if dummy_hp <= 0:
		return "Dummy defeated - press R to reset"
	if knocked_down:
		if knockdown_elapsed >= KNOCKDOWN_ESCAPE_DELAY:
			return "E: escape knockdown"
		return "Knocked down - escape input unlocks shortly"
	if counter_window_left > 0.0:
		return "E: RIPOSTE now"
	if combo_window_left > 0.0:
		if stance == Stance.FLOW:
			return "E: stance-combo finisher"
		return "E: finisher, or Q to Flow for a stronger combo"
	if stance == Stance.GUARD:
		return "Hold RMB to block; watch for the cyan riposte tell"
	return "RMB: Focus burst (costs 2); LMB builds Focus"

func _damage_player(amount: int) -> void:
	player_hp = maxi(0, player_hp - amount)

func _apply_knockdown() -> void:
	knocked_down = true
	knockdown_elapsed = 0.0
	knockdown_time_left = KNOCKDOWN_DURATION
	blocking = false
	counter_window_left = 0.0
	combo_window_left = 0.0

func _recover_from_knockdown(event: String) -> void:
	knocked_down = false
	knockdown_elapsed = 0.0
	knockdown_time_left = 0.0
	_result(true, event)

func _result(ok: bool, event: String, data: Dictionary = {}) -> Dictionary:
	var result := data.duplicate()
	result["ok"] = ok
	result["event"] = event
	last_event = event
	event_serial += 1
	return result
