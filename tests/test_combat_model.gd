extends SceneTree

const Model = preload("res://scripts/combat_model.gd")

const FORWARD := Vector2.RIGHT
const NEAR := Vector2(60.0, 0.0)
const FAR := Vector2(400.0, 0.0)
const SIDE := Vector2(0.0, 60.0)
const BACK := Vector2(-60.0, 0.0)

var checks := 0
var failures := 0

func _init() -> void:
	_test_cooldown_registry()
	_test_attack_cones()
	_test_basic_attack_and_focus()
	_test_spender_requirements()
	_test_whiffed_spender_costs_focus()
	_test_failed_actions_are_free()
	_test_commitment_lockdown()
	_test_active_window_resolution()
	_test_attack_committed_direction()
	_test_blocking_and_unblockable()
	_test_block_cone()
	_test_block_cooldowns()
	_test_block_release_survives_stance_and_grab()
	_test_guard_cancel_lockout()
	_test_cc_guard_lockout()
	_test_block_refresh_exploit()
	_test_timed_block()
	_test_dodge()
	_test_dodge_and_dash_cooldowns()
	_test_dash_differs_from_dodge()
	_test_counter_and_stance_combo()
	_test_guard_finisher()
	_test_riposte_and_finisher_cooldowns()
	_test_knockdown_escape()
	_test_knockdown_escape_cooldown()
	_test_automatic_recovery()
	_test_stance_switch_cooldown()
	_test_grab_and_throw()
	_test_grab_release_and_target_control()
	_test_launcher_and_aerial()
	_test_aerial_window_landing()
	_test_grab_tell_and_escape()
	_test_grab_auto_recovery_and_escape_cooldown()
	_test_control_state_exclusivity()
	_test_cc_action_gate()
	_test_enemy_direction_lock()
	_test_context_hint_wording()
	_test_reset()
	print("%d checks, %d failures" % [checks, failures])
	quit(0 if failures == 0 else 1)

# --- helpers --------------------------------------------------------------

# Start an action with the player facing right and the target at "offset".
func _act(model, action: String, offset: Vector2 = NEAR) -> Dictionary:
	match action:
		"basic":
			return model.try_basic_attack(FORWARD, offset)
		"spender":
			return model.try_spender(FORWARD, offset)
		"grab":
			return model.try_grab(FORWARD, offset)
		"launcher":
			return model.try_launcher(FORWARD, offset)
		"context":
			return model.try_context(FORWARD, offset)
	return {"ok": false, "event": "unknown_action"}

# Advance to the active window and resolve the hit against "resolve_offset".
func _advance_to_hit(model, resolve_offset: Vector2 = NEAR) -> Dictionary:
	for i in 200:
		if model.has_pending_hit():
			return model.resolve_attack(resolve_offset)
		model.tick(0.01)
	return {"ok": false, "event": "no_hit_window"}

# Let start-up, active and recovery finish so the next action can start.
func _finish(model) -> void:
	for i in 400:
		if not model.is_busy():
			return
		model.tick(0.01)

func _swing(model, action: String, offset: Vector2 = NEAR, resolve_offset: Vector2 = NEAR) -> Dictionary:
	var started := _act(model, action, offset)
	if not started.get("ok", false):
		return started
	var hit := _advance_to_hit(model, resolve_offset)
	_finish(model)
	return hit

# --- tests ----------------------------------------------------------------

func _test_cooldown_registry() -> void:
	var required := [
		"basic_attack", "spender", "block_release", "block_cancel", "block_hit", "block_expire",
		"stance_switch", "dodge", "dash", "riposte", "finisher",
		"knockdown_escape", "grab_escape", "grab", "throw", "launcher", "aerial"
	]
	var model = Model.new()
	var complete := true
	for action in required:
		complete = complete and Model.COOLDOWN_DURATIONS.has(action)
		complete = complete and Model.COOLDOWN_LABELS.has(action)
		complete = complete and Model.COOLDOWN_DURATIONS[action] > 0.0
		complete = complete and model.cooldown_left(action) == 0.0
	_check(complete, "every combat action has a positive cooldown, a HUD label, and starts ready")
	_check(Model.COOLDOWN_DURATIONS.size() == required.size(), "the cooldown table holds every action and nothing else")
	_check(model.cooldown_left("nonexistent") == 0.0, "unknown actions read as ready instead of crashing")
	_check(Model.COOLDOWN_DURATIONS["block_release"] < Model.COOLDOWN_DURATIONS["block_hit"], "blocked-hit lockout is longer than the release cooldown")
	_check(Model.COOLDOWN_DURATIONS["block_release"] >= Model.BLOCK_MAX_DURATION, "every guard-drop lockout is at least as long as the block itself")
	_check(Model.COOLDOWN_DURATIONS["block_cancel"] >= Model.BLOCK_MAX_DURATION, "cancelling into an attack locks the guard out for a real cooldown")
	_check(Model.COOLDOWN_DURATIONS["block_expire"] > Model.COOLDOWN_DURATIONS["block_hit"], "a spent duration is the longest guard-drop lockout")

func _test_attack_cones() -> void:
	_check(Model.ATTACK_TUNING.size() == 12, "one direction rule per player and enemy action")
	var sane := true
	for action in Model.ATTACK_TUNING:
		var tuning: Dictionary = Model.ATTACK_TUNING[action]
		sane = sane and float(tuning["cone"]) > 0.0 and float(tuning["cone"]) <= 180.0
		sane = sane and float(tuning["range"]) > 0.0
	_check(sane, "every direction rule uses a readable cone angle and a positive range")
	_check(Model.ACTION_TIMING.size() == 12, "one start-up/active/recovery rule per player and enemy action")
	for action in ["basic_attack", "spender", "riposte", "finisher", "grab", "launcher"]:
		_check(Model.hits_target(action, FORWARD, NEAR), "%s connects with a target in front and in range" % action)
		_check(not Model.hits_target(action, FORWARD, SIDE), "%s misses a target at the side" % action)
		_check(not Model.hits_target(action, FORWARD, BACK), "%s misses a target behind" % action)
		_check(not Model.hits_target(action, FORWARD, FAR), "%s misses an out-of-range target" % action)
	_check(Model.in_attack_cone("throw", FORWARD, Vector2(60.0, 40.0)), "the throw accepts a wide forward arc")
	_check(not Model.in_attack_cone("throw", FORWARD, BACK), "the throw rejects a target behind")
	_check(Model.in_attack_cone("aerial", FORWARD, BACK), "the aerial follow-up ignores the attack direction")
	_check(not Model.in_attack_range("aerial", 400.0), "the aerial follow-up still checks range")
	for kind in [Model.AttackKind.BLOCKABLE, Model.AttackKind.COUNTERABLE, Model.AttackKind.UNBLOCKABLE, Model.AttackKind.GRAB]:
		var key := Model.enemy_action_key(kind)
		_check(Model.hits_target(key, FORWARD, NEAR), "%s hits a target in front" % key)
		_check(not Model.hits_target(key, FORWARD, SIDE), "%s misses a sidestep" % key)
		_check(not Model.hits_target(key, FORWARD, BACK), "%s misses a target behind" % key)

func _test_basic_attack_and_focus() -> void:
	var model = Model.new()
	var miss: Dictionary = _act(model, "basic", FAR)
	_check(not miss.ok and model.focus == 0, "out-of-range basic attack has no effect")
	_check(model.dummy_hp == Model.MAX_DUMMY_HP, "missed basic attack deals no damage")
	_check(model.cooldown_left("basic_attack") == 0.0, "missed basic attack consumes no cooldown")
	var hit: Dictionary = _swing(model, "basic")
	_check(hit.ok and hit.event == "basic_hit", "valid basic attack hits")
	_check(model.focus == 1 and model.dummy_hp == Model.MAX_DUMMY_HP - 1, "basic attack builds Focus and deals damage")
	_check(model.cooldown_left("basic_attack") > 0.0, "successful basic attack starts its cooldown")
	var repeat: Dictionary = _act(model, "basic")
	_check(not repeat.ok and repeat.event == "cooldown" and repeat.get("action") == "basic_attack", "basic attack cannot be spammed inside its cooldown")
	for i in 3:
		model.tick(Model.COOLDOWN_DURATIONS["basic_attack"] + 0.01)
		_swing(model, "basic")
	_check(model.focus == Model.MAX_FOCUS, "Focus is capped")

func _test_spender_requirements() -> void:
	var model = Model.new()
	_swing(model, "basic")
	model.tick(Model.COOLDOWN_DURATIONS["basic_attack"] + 0.01)
	_swing(model, "basic")
	var wrong_stance: Dictionary = _act(model, "spender")
	_check(not wrong_stance.ok and wrong_stance.event == "requires_flow", "spender requires Flow stance")
	model.switch_stance()
	var before: int = model.dummy_hp
	var hit: Dictionary = _swing(model, "spender")
	_check(hit.ok and model.focus == 0 and model.dummy_hp == before - 2, "Flow spender consumes two Focus and deals damage")
	_check(model.cooldown_left("spender") > 0.0, "successful spender starts its cooldown")
	model.tick(Model.COOLDOWN_DURATIONS["spender"] + 0.01)
	var empty: Dictionary = _act(model, "spender")
	_check(not empty.ok and empty.event == "not_enough_focus", "spender rejects insufficient Focus")

func _test_failed_actions_are_free() -> void:
	var model = Model.new()
	_act(model, "basic", BACK)
	_check(model.cooldown_left("basic_attack") == 0.0, "a target behind consumes no basic attack cooldown")
	_act(model, "basic", SIDE)
	_check(model.cooldown_left("basic_attack") == 0.0, "a target at the side consumes no basic attack cooldown")
	_act(model, "spender")
	_check(model.cooldown_left("spender") == 0.0, "wrong-stance spender consumes no cooldown")
	model.switch_stance()
	_act(model, "spender")
	_check(model.cooldown_left("spender") == 0.0, "failed Focus check consumes no spender cooldown")
	_act(model, "launcher")
	_check(model.cooldown_left("launcher") == 0.0 and model.cooldown_left("aerial") == 0.0, "launcher in the wrong stance consumes no cooldown")
	_act(model, "grab", FAR)
	_check(model.cooldown_left("grab") == 0.0, "out-of-range grab consumes no cooldown")
	_act(model, "context")
	_check(model.cooldown_left("riposte") == 0.0 and model.cooldown_left("finisher") == 0.0, "no-op context action consumes no cooldown")
	_check(model.last_event == "no_context_action", "no-op context action reports why nothing happened")
	_check(not model.is_busy(), "rejected actions never start a commitment")

func _test_commitment_lockdown() -> void:
	var model = Model.new()
	_check(model.move_scale() == 1.0, "movement is free outside a committed action")
	var started: Dictionary = _act(model, "basic")
	_check(started.ok and model.is_committed(), "starting an attack enters the committed window")
	_check(started.event == "basic_attack_started", "the start reports the committed swing, not a hit")
	_check(model.move_scale() == 0.0, "the committed start-up roots the player")
	var rejected: Dictionary = _act(model, "basic")
	_check(not rejected.ok and rejected.event == "committed" and rejected.get("action") == "basic_attack", "input is rejected during the committed window")
	_check(not model.try_dodge().ok and not model.try_dash().ok, "dodge and dash cannot cancel start-up or the active window")
	_check(not model.set_blocking(true), "block cannot be raised during the committed window")
	_check(model.get_context_hint().begins_with("Committed"), "the hint reports the committed lock")
	model.tick(float(Model.timing("basic_attack")["startup"]) + 0.01)
	_check(model.commit_phase == "active" and model.has_pending_hit(), "the active window opens after start-up")
	_check(model.move_scale() == 0.0, "the active window stays rooted")
	model.resolve_attack(NEAR)
	model.tick(float(Model.timing("basic_attack")["active"]))
	_check(model.commit_phase == "recovery", "the active window hands over to recovery")
	_check(model.move_scale() == Model.RECOVERY_MOVE_SCALE, "recovery slows movement instead of rooting it")
	_check(model.get_context_hint().begins_with("Recovering"), "the hint reports recovery")
	_check(model.try_dodge().ok, "dodge can cancel the remaining recovery")
	_check(not model.is_busy() and model.move_scale() == 1.0, "dodging clears the commitment and frees movement")

func _test_active_window_resolution() -> void:
	var model = Model.new()
	var started: Dictionary = _act(model, "basic")
	_check(started.ok and model.dummy_hp == Model.MAX_DUMMY_HP, "starting the swing deals no damage yet")
	model.tick(0.05)
	_check(model.dummy_hp == Model.MAX_DUMMY_HP and not model.has_pending_hit(), "damage waits for the active window")
	model.tick(0.06)
	_check(model.has_pending_hit(), "the active window requests a hit resolution")
	var hit: Dictionary = model.resolve_attack(NEAR)
	_check(hit.event == "basic_hit" and model.dummy_hp == Model.MAX_DUMMY_HP - 1, "the hit lands when the active window resolves")
	_check(not model.has_pending_hit(), "the hit resolves only once")
	_check(model.resolve_attack(NEAR).event == "no_pending_hit", "a spent active window cannot hit twice")
	var late = Model.new()
	_act(late, "basic")
	var timing: Dictionary = Model.ACTION_TIMING["basic_attack"]
	late.tick(float(timing["startup"]) + float(timing["active"]) + 0.01)
	_check(late.commit_phase == "recovery", "the unresolved swing crosses into recovery")
	_check(not late.has_pending_hit(), "the pending hit expires exactly at the active/recovery boundary")
	_check(late.dummy_hp == Model.MAX_DUMMY_HP, "an expired pending hit deals no damage")

func _test_attack_committed_direction() -> void:
	var model = Model.new()
	_act(model, "basic")
	_check(model.commit_direction.is_equal_approx(FORWARD), "the swing commits the direction it started with")
	var miss: Dictionary = _advance_to_hit(model, SIDE)
	_check(miss.event == "attack_miss" and model.dummy_hp == Model.MAX_DUMMY_HP, "a target outside the committed cone is not hit")
	_check(model.cooldown_left("basic_attack") > 0.0, "a committed swing keeps its cooldown even when it whiffs")
	_finish(model)
	var turner = Model.new()
	_act(turner, "basic")
	var turned_miss: Dictionary = _advance_to_hit(turner, BACK)
	_check(turned_miss.event == "attack_miss", "turning after the swing starts does not re-aim the hit")
	var whiff = Model.new()
	whiff.open_counter_window(0.5)
	_swing(whiff, "context")
	_check(whiff.combo_window_left > 0.0, "the riposte opens its combo window")
	_act(whiff, "context")
	var finisher_miss: Dictionary = _advance_to_hit(whiff, BACK)
	_check(finisher_miss.event == "attack_miss" and whiff.combo_window_left > 0.0, "a whiffed finisher leaves the combo window open")
	_check(whiff.dummy_hp == Model.MAX_DUMMY_HP, "a whiffed finisher deals no damage")

func _test_blocking_and_unblockable() -> void:
	var blocked = Model.new()
	blocked.set_blocking(true)
	var block_result: Dictionary = blocked.resolve_incoming(Model.AttackKind.BLOCKABLE, true, true)
	_check(block_result.event == "blocked" and blocked.player_hp == Model.MAX_PLAYER_HP, "facing Guard block prevents blockable damage")
	var counter_result: Dictionary = blocked.resolve_incoming(Model.AttackKind.COUNTERABLE, true, true)
	_check(counter_result.event == "hit" and blocked.player_hp == Model.MAX_PLAYER_HP - 1, "block does not stop counterable attacks")
	var exposed = Model.new()
	exposed.set_blocking(true)
	var hit_result: Dictionary = exposed.resolve_incoming(Model.AttackKind.BLOCKABLE, true, false)
	_check(hit_result.event == "hit" and exposed.player_hp == Model.MAX_PLAYER_HP - 1, "block fails without valid facing")
	var unblockable = Model.new()
	unblockable.set_blocking(true)
	var slam: Dictionary = unblockable.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	_check(slam.event == "knockdown" and unblockable.knocked_down, "unblockable attack ignores block and knocks down")
	_check(unblockable.player_hp == Model.MAX_PLAYER_HP - 1, "unblockable attack deals damage")

func _test_block_cone() -> void:
	var forward := Vector2.RIGHT
	_check(Model.is_in_block_cone(forward, Vector2(2.0, 0.0)), "front attack is inside the block cone")
	_check(Model.is_in_block_cone(forward, Vector2(0.6, 0.8)), "angled attack inside the frontal cone is blockable")
	_check(not Model.is_in_block_cone(forward, Vector2(0.0, 1.0)), "side attack bypasses the block cone")
	_check(not Model.is_in_block_cone(forward, Vector2.LEFT), "back attack bypasses the block cone")
	_check(not Model.is_in_block_cone(forward, Vector2.ZERO), "zero-length attack direction is rejected")
	_check(not Model.is_in_block_cone(forward, Vector2(0.34, 0.94)), "an attack just outside 120 degrees bypasses the block cone")

func _test_block_cooldowns() -> void:
	var model = Model.new()
	_check(model.set_blocking(true), "block raises when ready")
	_check(model.resolve_incoming(Model.AttackKind.BLOCKABLE, true, true).event == "blocked", "block stops the yellow attack")
	_check(not model.blocking, "a blocked hit drops the guard")
	_check(model.cooldown_left("block_hit") > 0.0, "a blocked hit starts the longer block cooldown")
	_check(not model.set_blocking(true), "holding RMB cannot re-raise block after a blocked hit")
	model.tick(Model.COOLDOWN_DURATIONS["block_hit"] + 0.01)
	_check(not model.set_blocking(true), "blocked-hit lockout still requires an RMB release")
	model.set_blocking(false)
	_check(model.set_blocking(true), "release then press blocks again once the blocked-hit cooldown expired")
	model.set_blocking(false)
	_check(model.cooldown_left("block_release") > 0.0, "releasing an active block starts the short release cooldown")
	_check(not model.set_blocking(true), "block cannot be re-raised during the release cooldown")
	model.tick(Model.COOLDOWN_DURATIONS["block_release"] + 0.01)
	_check(model.set_blocking(true), "block returns after the release cooldown")
	var flow = Model.new()
	flow.switch_stance()
	_check(not flow.set_blocking(true), "Flow stance cannot hold a block")

func _test_block_release_survives_stance_and_grab() -> void:
	var model = Model.new()
	model.set_blocking(true)
	model.resolve_incoming(Model.AttackKind.BLOCKABLE, true, true)
	_check(not model.block_released, "a blocked hit records that RMB has not been released")
	model.switch_stance()
	_check(not model.block_released, "a stance switch does not clear the RMB release requirement")
	model.tick(Model.COOLDOWN_DURATIONS["stance_switch"] + 0.01)
	_check(model.switch_stance().ok and model.stance == Model.Stance.GUARD, "a second stance switch returns to Guard")
	model.tick(Model.COOLDOWN_DURATIONS["block_hit"] + 0.01)
	_check(not model.set_blocking(true), "holding RMB across stance switches cannot re-raise block")
	var grabbed = Model.new()
	grabbed.set_blocking(true)
	grabbed.resolve_incoming(Model.AttackKind.BLOCKABLE, true, true)
	grabbed.resolve_incoming(Model.AttackKind.GRAB, true, true)
	_check(not grabbed.block_released, "a grab does not clear the RMB release requirement")
	grabbed.tick(Model.GRAB_ESCAPE_DELAY + 0.01)
	_check(grabbed.try_context().event == "grab_escape", "the grab can still be escaped")
	grabbed.tick(Model.COOLDOWN_DURATIONS["block_hit"] + 0.01)
	_check(not grabbed.set_blocking(true), "block stays locked out after a grab while RMB is still held")
	grabbed.set_blocking(false)
	_check(grabbed.set_blocking(true), "only an RMB release restores blocking")

func _test_timed_block() -> void:
	var model = Model.new()
	_check(model.set_blocking(true), "block raises with a duration meter")
	_check(model.block_ratio() == 1.0, "the shield meter starts full")
	model.tick(Model.BLOCK_MAX_DURATION * 0.5)
	_check(model.blocking and model.block_ratio() <= 0.55, "the meter drains while block is held")
	model.tick(Model.BLOCK_MAX_DURATION)
	_check(not model.blocking and model.last_event == "block_expired", "holding block past its duration breaks the guard")
	_check(model.block_ratio() == 0.0, "the spent meter reads empty")
	_check(model.cooldown_left("block_expire") > 0.0, "duration expiry starts its own cooldown")
	_check(not model.set_blocking(true), "holding RMB cannot re-raise a spent block")
	model.set_blocking(false)
	_check(not model.set_blocking(true), "an RMB release alone does not skip the expiry cooldown")
	model.tick(Model.COOLDOWN_DURATIONS["block_expire"] + 0.01)
	_check(model.set_blocking(true), "block returns after the expiry cooldown and a real release")
	_check(model.block_ratio() == 1.0, "a fresh block refills the meter")
	var spammed = Model.new()
	spammed.set_blocking(true)
	spammed.tick(Model.BLOCK_MAX_DURATION + 0.01)
	for i in 60:
		spammed.tick(0.05)
		spammed.set_blocking(true)
	_check(not spammed.blocking, "mashing RMB through the expiry cooldown cannot keep a permanent block")

func _test_guard_cancel_lockout() -> void:
	var model = Model.new()
	_check(model.set_blocking(true), "the guard raises before attacking")
	model.tick(0.5)
	var started: Dictionary = _act(model, "basic")
	_check(started.ok and not model.blocking, "committing an attack out of guard drops the guard")
	_check(model.cooldown_left("block_cancel") > 0.0, "a guard-cancel starts the shared re-block cooldown")
	_check(not model.block_released, "a guard-cancel also requires a real RMB release")
	for i in 400:
		model.set_blocking(true)
		model.tick(0.01)
	_check(not model.blocking, "holding RMB through a guard-cancel cannot refresh the block")
	model.set_blocking(false)
	model.tick(Model.COOLDOWN_DURATIONS["block_cancel"] + 0.01)
	_check(model.set_blocking(true), "the guard returns after a release and the cancel lockout")
	var released = Model.new()
	released.set_blocking(true)
	_act(released, "basic")
	released.tick(0.5)
	released.set_blocking(false)
	_check(not released.set_blocking(true), "an RMB release inside the cancel lockout still cannot refresh")

func _test_cc_guard_lockout() -> void:
	var slammed = Model.new()
	slammed.set_blocking(true)
	slammed._apply_knockdown()
	_check(not slammed.blocking and slammed.cooldown_left("block_cancel") > 0.0, "knockdown drops the guard into the shared lockout")
	slammed.tick(Model.KNOCKDOWN_DURATION + 0.01)
	slammed.set_blocking(false)
	_check(not slammed.set_blocking(true), "knockdown recovery does not refresh guard inside the lockout")
	var grabbed = Model.new()
	grabbed.set_blocking(true)
	grabbed._apply_grab()
	_check(not grabbed.blocking and grabbed.cooldown_left("block_cancel") > 0.0, "grab drops the guard into the shared lockout")
	grabbed.tick(Model.GRABBED_DURATION + 0.01)
	grabbed.set_blocking(false)
	_check(not grabbed.set_blocking(true), "grab recovery does not refresh guard inside the lockout")

func _test_block_refresh_exploit() -> void:
	var tap = Model.new()
	tap.set_blocking(true)
	tap.tick(1.0)
	tap.set_blocking(false)
	tap.set_blocking(true)
	_check(not tap.blocking and tap.block_ratio() == 0.0, "an instant release and repress cannot refresh the meter")
	var stance_tap = Model.new()
	stance_tap.set_blocking(true)
	stance_tap.tick(1.0)
	stance_tap.switch_stance()
	_check(not stance_tap.blocking and stance_tap.cooldown_left("block_cancel") > 0.0, "switching stance out of guard is a guard drop, not a free refresh")
	stance_tap.tick(Model.COOLDOWN_DURATIONS["stance_switch"] + 0.01)
	stance_tap.switch_stance()
	_check(not stance_tap.set_blocking(true), "stance dancing cannot re-raise the guard inside the cancel lockout")
	# Optimal tap: hold the meter down, release, and re-press the instant the
	# shared lockout allows it. The steady-state duty cycle is 1.85 / 3.85 = 0.48.
	var model = Model.new()
	var blocked_time := 0.0
	var elapsed := 0.0
	for i in 2000:
		model.set_blocking(true)
		model.tick(0.01)
		elapsed += 0.01
		if model.blocking:
			blocked_time += 0.01
		if model.blocking and model.block_time_left < 0.15:
			model.set_blocking(false)
	_check(blocked_time / elapsed <= 0.55, "tapping RMB cannot hold the guard for most of the fight")

func _test_whiffed_spender_costs_focus() -> void:
	var model = Model.new()
	_swing(model, "basic")
	model.tick(Model.COOLDOWN_DURATIONS["basic_attack"] + 0.01)
	_swing(model, "basic")
	model.switch_stance()
	_check(model.focus == 2, "two basic hits bank enough Focus")
	var started: Dictionary = _act(model, "spender")
	_check(started.ok and model.focus == 0, "the Focus cost is paid when the burst commits, not when it lands")
	var miss: Dictionary = _advance_to_hit(model, BACK)
	_check(miss.event == "attack_miss", "the burst can still whiff")
	_check(model.focus == 0, "a whiffed Focus burst does not refund its Focus")
	_finish(model)
	_check(model.cooldown_left("spender") > 0.0, "a whiffed Focus burst still pays its cooldown")

func _test_dodge() -> void:
	var model = Model.new()
	var dodge: Dictionary = model.try_dodge()
	var result: Dictionary = model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	_check(dodge.ok and model.is_dodging(), "dodge activates an avoidance window")
	_check(result.event == "avoided" and model.player_hp == Model.MAX_PLAYER_HP and not model.knocked_down, "dodge avoids an unblockable attack")

func _test_dodge_and_dash_cooldowns() -> void:
	var model = Model.new()
	model.try_dodge()
	var again: Dictionary = model.try_dodge()
	_check(not again.ok and again.event == "cooldown" and again.get("action") == "dodge", "dodge cannot repeat inside its cooldown")
	_check(model.cooldown_left("dodge") > 0.0, "dodge cooldown is tracked by the shared system")
	model.tick(Model.COOLDOWN_DURATIONS["dodge"] + 0.01)
	_check(not model.is_dodging(), "dodge window closes before the cooldown")
	_check(model.try_dodge().ok, "dodge returns after its cooldown")
	var dasher = Model.new()
	dasher.try_dash()
	_check(not dasher.try_dash().ok and dasher.last_event == "cooldown", "dash cannot repeat inside its cooldown")
	dasher.tick(Model.COOLDOWN_DURATIONS["dash"] + 0.01)
	_check(not dasher.is_dashing() and dasher.try_dash().ok, "dash window closes and its cooldown expires")

func _test_dash_differs_from_dodge() -> void:
	var model = Model.new()
	var dash: Dictionary = model.try_dash()
	_check(dash.ok and dash.event == "dash" and model.is_dashing(), "dash starts a movement window")
	_check(not model.is_dodging(), "dash grants no dodge invulnerability")
	var hit: Dictionary = model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	_check(hit.event == "knockdown" and model.knocked_down, "dash does not avoid attacks")
	_check(not model.try_dash().ok, "dash is unavailable while knocked down")

func _test_counter_and_stance_combo() -> void:
	var model = Model.new()
	var no_context: Dictionary = _act(model, "context")
	_check(not no_context.ok and no_context.event == "no_context_action", "context action reports when no window is active")
	model.open_counter_window(0.5)
	var distant_riposte: Dictionary = _act(model, "context", FAR)
	_check(not distant_riposte.ok and distant_riposte.event == "out_of_range_or_facing", "riposte requires range and facing")
	_check(model.counter_window_left > 0.0, "failed riposte keeps the counter window open")
	var riposte: Dictionary = _swing(model, "context")
	_check(riposte.ok and riposte.event == "riposte", "context action ripostes during the counter window")
	_check(model.combo_window_left > 0.0 and model.focus == 1, "riposte opens a combo window and builds Focus")
	model.switch_stance()
	var distant_finisher: Dictionary = _act(model, "context", BACK)
	_check(not distant_finisher.ok and model.combo_window_left > 0.0, "failed finisher keeps the combo window open")
	var finisher: Dictionary = _swing(model, "context")
	_check(finisher.ok and finisher.event == "finisher", "context action spends the combo window on a finisher")
	_check(finisher.get("stance_combo", false) and finisher.get("damage", 0) == 3, "Flow finisher receives the stance-combo bonus")
	_check(model.dummy_hp == Model.MAX_DUMMY_HP - 3 and model.combo_window_left == 0.0, "finisher deals damage and closes the combo window")

func _test_guard_finisher() -> void:
	var model = Model.new()
	model.open_counter_window()
	_swing(model, "context")
	var finisher: Dictionary = _swing(model, "context")
	_check(finisher.get("damage", 0) == 2 and not finisher.get("stance_combo", true), "Guard finisher works without the Flow bonus")

func _test_riposte_and_finisher_cooldowns() -> void:
	var model = Model.new()
	model.open_counter_window(0.5)
	_swing(model, "context")
	_check(model.cooldown_left("riposte") > 0.0, "riposte starts its cooldown")
	model.open_counter_window(0.5)
	var locked: Dictionary = _act(model, "context")
	_check(not locked.ok and locked.event == "cooldown" and locked.get("action") == "riposte", "riposte cannot repeat inside its cooldown")
	_check(model.counter_window_left > 0.0, "cooldown-blocked riposte keeps the counter window")
	model.tick(Model.COOLDOWN_DURATIONS["riposte"] + 0.01)
	model.switch_stance()
	var first: Dictionary = _swing(model, "context")
	_check(first.ok and first.event == "finisher" and model.cooldown_left("finisher") > 0.0, "finisher starts its cooldown")
	model.combo_window_left = 1.0
	model.cooldowns["finisher"] = Model.COOLDOWN_DURATIONS["finisher"]
	var blocked_finisher: Dictionary = _act(model, "context")
	_check(not blocked_finisher.ok and blocked_finisher.get("action") == "finisher", "finisher cannot repeat inside its cooldown")
	_check(model.combo_window_left > 0.0, "cooldown-blocked finisher preserves the combo window")
	model.tick(Model.COOLDOWN_DURATIONS["finisher"] + 0.01)
	model.combo_window_left = 1.0
	var finisher: Dictionary = _swing(model, "context")
	_check(finisher.ok and finisher.event == "finisher", "finisher returns after its cooldown")

func _test_knockdown_escape() -> void:
	var model = Model.new()
	model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	var early: Dictionary = model.try_context()
	_check(not early.ok and early.event == "escape_not_ready" and model.knocked_down, "knockdown escape has a short unlock delay")
	model.tick(Model.KNOCKDOWN_ESCAPE_DELAY + 0.01)
	var escape: Dictionary = model.try_context()
	_check(escape.ok and escape.event == "escape" and not model.knocked_down, "context action escapes after the unlock delay")

func _test_knockdown_escape_cooldown() -> void:
	var model = Model.new()
	model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	model.tick(Model.KNOCKDOWN_ESCAPE_DELAY + 0.01)
	model.try_context()
	_check(model.cooldown_left("knockdown_escape") > 0.0, "knockdown escape starts its own cooldown")
	model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	model.tick(Model.KNOCKDOWN_ESCAPE_DELAY + 0.01)
	var locked: Dictionary = model.try_context()
	_check(not locked.ok and locked.event == "cooldown" and locked.get("action") == "knockdown_escape", "knockdown escape cannot repeat inside its cooldown")
	_check(model.knocked_down, "the player stays knocked down while the escape recharges")

func _test_automatic_recovery() -> void:
	var model = Model.new()
	model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	model.tick(Model.KNOCKDOWN_DURATION + 0.01)
	_check(not model.knocked_down and model.last_event == "auto_recover", "knockdown automatically expires")

func _test_stance_switch_cooldown() -> void:
	var model = Model.new()
	_check(model.switch_stance().ok, "stance switch works when ready")
	var quick: Dictionary = model.switch_stance()
	_check(not quick.ok and quick.event == "cooldown" and quick.get("action") == "stance_switch", "stance switching has a cooldown")
	_check(model.stance == Model.Stance.FLOW, "a cooldown-blocked switch keeps the current stance")
	model.tick(Model.COOLDOWN_DURATIONS["stance_switch"] + 0.01)
	_check(model.switch_stance().ok and model.stance == Model.Stance.GUARD, "stance switch returns after its cooldown")

func _test_grab_and_throw() -> void:
	var model = Model.new()
	var guard_grab: Dictionary = _act(model, "grab")
	_check(not guard_grab.ok and guard_grab.event == "requires_flow", "grab requires Flow stance")
	_check(model.cooldown_left("grab") == 0.0, "wrong-stance grab consumes no cooldown")
	model.switch_stance()
	var distant: Dictionary = _act(model, "grab", FAR)
	_check(not distant.ok and distant.event == "out_of_range_or_facing", "grab requires range")
	_check(model.cooldown_left("grab") == 0.0, "out-of-range grab consumes no cooldown")
	var grab: Dictionary = _swing(model, "grab")
	_check(grab.ok and grab.event == "grab", "Flow grab connects in range and facing")
	_check(model.cooldown_left("grab") > 0.0, "successful grab starts its cooldown")
	_check(model.grab_window_left > 0.0 and model.target_control_kind == "held", "grab holds the target in a control state")
	_check(model.target_control_left > 0.0, "held target keeps a control window that interrupts AI")
	var throw: Dictionary = _swing(model, "grab")
	_check(throw.ok and throw.event == "throw" and throw.get("damage", 0) == 2, "second F throws the held target for damage")
	_check(model.dummy_hp == Model.MAX_DUMMY_HP - 2, "throw damage is applied")
	_check(model.target_control_kind == "knockdown" and model.target_control_left > 0.0 and model.grab_window_left == 0.0, "throw knocks the target down for a control window")
	_check(model.cooldown_left("throw") > 0.0, "throw has its own cooldown")
	var repeat: Dictionary = _act(model, "grab")
	_check(not repeat.ok and repeat.event == "cooldown" and repeat.get("action") == "grab", "grab cannot repeat inside its cooldown")

func _test_grab_release_and_target_control() -> void:
	var stance_lock = Model.new()
	stance_lock.switch_stance()
	_swing(stance_lock, "grab")
	stance_lock.tick(Model.COOLDOWN_DURATIONS["stance_switch"] + 0.01)
	stance_lock.switch_stance()
	var wrong_stance: Dictionary = _act(stance_lock, "grab")
	_check(not wrong_stance.ok and wrong_stance.event == "requires_flow", "the throw also requires Flow stance")
	_check(stance_lock.grab_window_left > 0.0, "a stance-blocked throw keeps the hold window")
	var model = Model.new()
	model.switch_stance()
	_swing(model, "grab")
	model.tick(Model.GRAB_HOLD_DURATION + 0.01)
	_check(model.grab_window_left == 0.0 and model.target_control_left == 0.0, "the hold window expires and releases the target")
	_check(model.last_event == "grab_released", "an expired hold reports a release event")
	var thrown = Model.new()
	thrown.switch_stance()
	_swing(thrown, "grab")
	_swing(thrown, "grab")
	thrown.tick(Model.TARGET_CONTROL_DURATION + 0.01)
	_check(thrown.target_control_left == 0.0 and thrown.target_control_kind == "", "throw control window expires and frees the target")

func _test_launcher_and_aerial() -> void:
	var model = Model.new()
	var distant: Dictionary = _act(model, "launcher", FAR)
	_check(not distant.ok and distant.event == "out_of_range_or_facing", "launcher requires range")
	_check(model.cooldown_left("launcher") == 0.0, "failed launcher consumes no cooldown")
	var launch: Dictionary = _swing(model, "launcher")
	_check(launch.ok and launch.event == "launcher", "Guard launcher connects")
	_check(model.target_airborne and model.aerial_window_left > 0.0 and model.target_control_kind == "airborne", "launcher puts the target airborne for a follow-up window")
	_check(model.cooldown_left("launcher") > 0.0, "launcher starts its cooldown")
	var guard_aerial: Dictionary = _act(model, "launcher")
	_check(not guard_aerial.ok and guard_aerial.event == "requires_flow", "aerial follow-up requires Flow stance")
	_check(model.target_airborne and model.aerial_window_left > 0.0, "failed aerial keeps the airborne window")
	model.switch_stance()
	var aerial: Dictionary = _swing(model, "launcher")
	_check(aerial.ok and aerial.event == "aerial_hit" and aerial.get("damage", 0) == 3, "Flow aerial follow-up deals bonus damage")
	_check(model.dummy_hp == Model.MAX_DUMMY_HP - 3 and not model.target_airborne, "aerial follow-up ends the airborne state")
	_check(model.target_control_kind == "knockdown" and model.target_control_left > 0.0, "aerial follow-up knocks the target down")
	_check(model.cooldown_left("aerial") > 0.0, "aerial follow-up has its own cooldown")
	var flow_launcher: Dictionary = _act(model, "launcher")
	_check(not flow_launcher.ok and flow_launcher.event == "requires_guard", "launcher itself requires Guard stance")

func _test_aerial_window_landing() -> void:
	var model = Model.new()
	_swing(model, "launcher")
	model.tick(Model.AERIAL_WINDOW_DURATION + 0.01)
	_check(not model.target_airborne and model.target_control_left == 0.0, "an expired aerial window lands the target cleanly")
	_check(model.last_event == "target_landed", "landing reports a clean land event")
	var no_window = Model.new()
	no_window.switch_stance()
	var stray: Dictionary = _act(no_window, "launcher")
	_check(not stray.ok and stray.event == "requires_guard" and no_window.cooldown_left("launcher") == 0.0, "C in Flow without an airborne target is free")

func _test_grab_tell_and_escape() -> void:
	var blocked = Model.new()
	blocked.set_blocking(true)
	var tell: Dictionary = blocked.resolve_incoming(Model.AttackKind.GRAB, true, true)
	_check(tell.event == "grabbed" and blocked.grabbed, "the purple grab ignores Guard block")
	_check(blocked.player_hp == Model.MAX_PLAYER_HP and not blocked.knocked_down, "the grab is a distinct control state without damage or knockdown")
	_check(not blocked.blocking, "the grab drops an active block")
	var early: Dictionary = blocked.try_context()
	_check(not early.ok and early.event == "escape_not_ready" and blocked.grabbed, "grab escape has a readable delay")
	blocked.tick(Model.GRAB_ESCAPE_DELAY + 0.01)
	_check(blocked.get_context_hint().begins_with("E:"), "the hint explains the available grab escape")
	var escape: Dictionary = blocked.try_context()
	_check(escape.ok and escape.event == "grab_escape" and not blocked.grabbed, "E breaks the grab after the delay")
	_check(blocked.cooldown_left("grab_escape") > 0.0, "grab escape starts its own cooldown")
	var dodging = Model.new()
	dodging.try_dodge()
	_check(dodging.resolve_incoming(Model.AttackKind.GRAB, true, true).event == "avoided" and not dodging.grabbed, "dodge avoids the purple grab")
	var distant = Model.new()
	_check(distant.resolve_incoming(Model.AttackKind.GRAB, false, true).event == "avoided", "range avoids the purple grab")
	var grabbed_stance = Model.new()
	grabbed_stance.switch_stance()
	grabbed_stance.resolve_incoming(Model.AttackKind.GRAB, true, true)
	_check(not grabbed_stance.try_dodge().ok and not grabbed_stance.try_dash().ok, "a grabbed player cannot dodge or dash")
	var grab_back: Dictionary = grabbed_stance.try_grab(FORWARD, NEAR)
	_check(not grab_back.ok and grab_back.event == "unavailable", "a grabbed Flow player cannot grab back")

func _test_grab_auto_recovery_and_escape_cooldown() -> void:
	var auto = Model.new()
	auto.resolve_incoming(Model.AttackKind.GRAB, true, true)
	auto.tick(Model.GRABBED_DURATION + 0.01)
	_check(not auto.grabbed and auto.last_event == "grab_auto_recover", "the grab auto-recovers without input")
	var chained = Model.new()
	chained.resolve_incoming(Model.AttackKind.GRAB, true, true)
	chained.tick(Model.GRAB_ESCAPE_DELAY + 0.01)
	chained.try_context()
	chained.resolve_incoming(Model.AttackKind.GRAB, true, true)
	chained.tick(Model.GRAB_ESCAPE_DELAY + 0.01)
	var locked: Dictionary = chained.try_context()
	_check(not locked.ok and locked.event == "cooldown" and locked.get("action") == "grab_escape", "grab escape cooldown blocks an immediate second escape")
	_check(chained.grabbed, "the player stays grabbed while the escape is recharging")
	chained.tick(Model.COOLDOWN_DURATIONS["grab_escape"] + 0.01)
	chained.resolve_incoming(Model.AttackKind.GRAB, true, true)
	chained.tick(Model.GRAB_ESCAPE_DELAY + 0.01)
	_check(chained.try_context().ok, "grab escape returns after its cooldown")

func _test_control_state_exclusivity() -> void:
	var slam_then_grab = Model.new()
	slam_then_grab.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	slam_then_grab.resolve_incoming(Model.AttackKind.GRAB, true, true)
	_check(slam_then_grab.grabbed and not slam_then_grab.knocked_down, "a grab clears an active knockdown")
	_check(slam_then_grab.knockdown_time_left == 0.0 and slam_then_grab.knockdown_elapsed == 0.0, "a grab also resets the knockdown timers")
	var grab_then_slam = Model.new()
	grab_then_slam.resolve_incoming(Model.AttackKind.GRAB, true, true)
	grab_then_slam.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	_check(grab_then_slam.knocked_down and not grab_then_slam.grabbed, "a slam clears the grabbed state")
	grab_then_slam.tick(Model.KNOCKDOWN_ESCAPE_DELAY + 0.01)
	_check(grab_then_slam.try_context().event == "escape", "the knockdown escape takes priority after a slam")
	var hold_then_grab = Model.new()
	hold_then_grab.switch_stance()
	_swing(hold_then_grab, "grab")
	hold_then_grab.resolve_incoming(Model.AttackKind.GRAB, true, true)
	_check(hold_then_grab.grab_window_left == 0.0 and hold_then_grab.target_control_kind == "", "being grabbed releases the player's own hold")
	var hold_then_slam = Model.new()
	hold_then_slam.switch_stance()
	_swing(hold_then_slam, "grab")
	hold_then_slam.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	_check(hold_then_slam.grab_window_left == 0.0, "a slam cancels the player's grab hold window")
	_check(hold_then_slam.target_control_kind == "" and hold_then_slam.target_control_left == 0.0, "a slam clears the held target control window")
	var air_then_slam = Model.new()
	_swing(air_then_slam, "launcher")
	air_then_slam.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	_check(not air_then_slam.target_airborne and air_then_slam.aerial_window_left == 0.0, "a slam clears the airborne target state")
	var grab_then_escape = Model.new()
	grab_then_escape.resolve_incoming(Model.AttackKind.GRAB, true, true)
	grab_then_escape.tick(Model.GRAB_ESCAPE_DELAY + 0.01)
	_check(grab_then_escape.try_context().ok and not grab_then_escape.grabbed and not grab_then_escape.knocked_down, "escaping a grab leaves a single clean state")

func _test_cc_action_gate() -> void:
	var grabbed = Model.new()
	grabbed.switch_stance()
	grabbed.resolve_incoming(Model.AttackKind.GRAB, true, true)
	for action in ["basic", "spender", "grab", "launcher"]:
		var result: Dictionary = _act(grabbed, action)
		_check(not result.ok and result.event == "unavailable", "a grabbed Flow player cannot use the %s action" % action)
	_check(grabbed.switch_stance().event == "unavailable", "a grabbed player cannot switch stance")
	_check(grabbed.cooldown_left("grab") == 0.0 and grabbed.cooldown_left("basic_attack") == 0.0, "blocked CC actions never start cooldowns")
	_check(_act(grabbed, "context").event == "escape_not_ready", "the grabbed contextual action is the escape, not an attack")
	var down = Model.new()
	down.switch_stance()
	down.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	for action in ["basic", "spender", "grab", "launcher"]:
		var result: Dictionary = _act(down, action)
		_check(not result.ok and result.event == "unavailable", "a knocked-down Flow player cannot use the %s action" % action)
	_check(_act(down, "context").event == "escape_not_ready", "the knocked-down contextual action is the escape, not an attack")
	_check(down.switch_stance().event == "unavailable", "a knocked-down player cannot switch stance")
	_check(down.cooldown_left("spender") == 0.0 and down.cooldown_left("grab") == 0.0, "knocked-down rejections are free")
	down.tick(Model.KNOCKDOWN_ESCAPE_DELAY + 0.01)
	_check(down.try_context().event == "escape", "the knocked-down player can still escape once the delay passes")

func _test_enemy_direction_lock() -> void:
	var model = Model.new()
	var to_player := Vector2(-120.0, 0.0)
	model.begin_enemy_attack(Model.AttackKind.BLOCKABLE, to_player)
	_check(model.enemy_phase == "startup", "the telegraph starts a committed enemy attack")
	_check(model.enemy_direction.is_equal_approx(Vector2.LEFT), "the telegraph locks the dummy's facing toward the player")
	_check(not model.has_enemy_hit(), "the strike has not started during the telegraph")
	model.tick(float(Model.timing("enemy_blockable")["startup"]) + 0.01)
	_check(model.enemy_phase == "active" and model.has_enemy_hit(), "the strike window opens after the telegraph")
	_check(model.enemy_direction.is_equal_approx(Vector2.LEFT), "the locked direction survives the telegraph")
	var avoided: Dictionary = model.resolve_enemy_attack(Vector2(0.0, 110.0), true)
	_check(avoided.event == "avoided" and model.player_hp == Model.MAX_PLAYER_HP, "a sidestep beats the locked cone")
	var front = Model.new()
	front.set_blocking(true)
	front.begin_enemy_attack(Model.AttackKind.BLOCKABLE, Vector2(-110.0, 0.0))
	front.tick(0.91)
	var blocked: Dictionary = front.resolve_enemy_attack(Vector2(-110.0, 0.0), true)
	_check(blocked.event == "blocked" and front.player_hp == Model.MAX_PLAYER_HP, "a front attack into an active block is blocked")
	var behind = Model.new()
	behind.begin_enemy_attack(Model.AttackKind.UNBLOCKABLE, Vector2(-120.0, 0.0))
	behind.tick(1.11)
	var walked: Dictionary = behind.resolve_enemy_attack(Vector2(120.0, 0.0), true)
	_check(walked.event == "avoided" and not behind.knocked_down, "stepping behind the locked swing avoids the slam")
	var counter = Model.new()
	counter.begin_enemy_attack(Model.AttackKind.COUNTERABLE, Vector2(-100.0, 0.0))
	counter.tick(0.6)
	_check(counter.counter_window_left > 0.0, "the riposte window opens near the end of the telegraph")
	var grab = Model.new()
	grab.begin_enemy_attack(Model.AttackKind.GRAB, Vector2(-100.0, 0.0))
	grab.tick(1.01)
	var grabbed: Dictionary = grab.resolve_enemy_attack(Vector2(-100.0, 0.0), true)
	_check(grabbed.event == "grabbed" and grab.grabbed, "the grab lands when the player stays inside its cone")
	var control = Model.new()
	control.switch_stance()
	control.begin_enemy_attack(Model.AttackKind.BLOCKABLE, Vector2(-100.0, 0.0))
	_swing(control, "grab")
	_check(control.enemy_phase == "", "player target control cancels the dummy's telegraph")
	_check(not control.has_enemy_hit(), "a cancelled telegraph never resolves a hit")

func _test_context_hint_wording() -> void:
	var hint_model = Model.new()
	hint_model.open_counter_window(0.5)
	_check(hint_model.get_context_hint().find("in front") != -1, "the riposte hint states the direction rule")
	var holding = Model.new()
	holding.switch_stance()
	_swing(holding, "grab")
	_check(holding.get_context_hint().begins_with("F:"), "the hold hint offers the throw in Flow")
	holding.tick(Model.COOLDOWN_DURATIONS["stance_switch"] + 0.01)
	holding.switch_stance()
	var guard_hint: String = holding.get_context_hint()
	_check(guard_hint.find("Q") != -1 and guard_hint.find("F") != -1, "the hold hint tells Guard players to switch before throwing")
	var air = Model.new()
	_swing(air, "launcher")
	var guard_air_hint: String = air.get_context_hint()
	_check(guard_air_hint.find("Q") != -1 and guard_air_hint.find("in range") != -1, "the Guard airborne hint asks for a stance switch and states the range requirement")
	air.switch_stance()
	_check(air.get_context_hint().find("in range") != -1, "the Flow aerial hint states the range requirement")

func _test_reset() -> void:
	var model = Model.new()
	_swing(model, "basic")
	model.try_dash()
	model.switch_stance()
	model.begin_enemy_attack(Model.AttackKind.COUNTERABLE, Vector2(-100.0, 0.0))
	_act(model, "grab")
	model.reset()
	_check(model.player_hp == Model.MAX_PLAYER_HP and model.dummy_hp == Model.MAX_DUMMY_HP, "reset restores health")
	_check(model.focus == 0 and model.stance == Model.Stance.GUARD and not model.knocked_down, "reset restores stance and combat state")
	_check(not model.grabbed and model.target_control_kind == "" and not model.target_airborne and model.grab_window_left == 0.0, "reset clears grab and target control state")
	_check(not model.is_busy() and not model.has_pending_hit(), "reset clears the committed action")
	_check(model.enemy_phase == "" and model.enemy_kind == -1, "reset clears the dummy's committed attack")
	_check(model.block_ratio() == 0.0 and model.block_released, "reset clears the block state")
	for action in Model.COOLDOWN_DURATIONS:
		model.cooldowns[action] = Model.COOLDOWN_DURATIONS[action]
	model.reset()
	var all_clear := true
	for action in Model.COOLDOWN_DURATIONS:
		all_clear = all_clear and model.cooldown_left(action) == 0.0
	_check(all_clear, "reset zeroes every cooldown in the shared table")

func _check(condition: bool, description: String) -> void:
	checks += 1
	if not condition:
		failures += 1
		printerr("FAIL: " + description)
