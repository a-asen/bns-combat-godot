extends SceneTree

const Model = preload("res://scripts/combat_model.gd")

var checks := 0
var failures := 0

func _init() -> void:
	_test_basic_attack_and_focus()
	_test_spender_requirements()
	_test_blocking_and_unblockable()
	_test_block_cone()
	_test_dodge()
	_test_counter_and_stance_combo()
	_test_guard_finisher()
	_test_knockdown_escape()
	_test_automatic_recovery()
	_test_reset()
	print("%d checks, %d failures" % [checks, failures])
	quit(0 if failures == 0 else 1)

func _test_basic_attack_and_focus() -> void:
	var model = Model.new()
	var miss: Dictionary = model.try_basic_attack(false, true)
	_check(not miss.ok and model.focus == 0, "out-of-range basic attack has no effect")
	_check(model.dummy_hp == Model.MAX_DUMMY_HP, "missed basic attack deals no damage")
	var hit: Dictionary = model.try_basic_attack(true, true)
	_check(hit.ok and hit.event == "basic_hit", "valid basic attack hits")
	_check(model.focus == 1 and model.dummy_hp == Model.MAX_DUMMY_HP - 1, "basic attack builds Focus and deals damage")
	model.try_basic_attack(true, true)
	model.try_basic_attack(true, true)
	model.try_basic_attack(true, true)
	_check(model.focus == Model.MAX_FOCUS, "Focus is capped")

func _test_spender_requirements() -> void:
	var model = Model.new()
	model.try_basic_attack(true, true)
	model.try_basic_attack(true, true)
	var wrong_stance: Dictionary = model.try_spender(true, true)
	_check(not wrong_stance.ok and wrong_stance.event == "requires_flow", "spender requires Flow stance")
	model.switch_stance()
	var before: int = model.dummy_hp
	var hit: Dictionary = model.try_spender(true, true)
	_check(hit.ok and model.focus == 0 and model.dummy_hp == before - 2, "Flow spender consumes two Focus and deals damage")
	var empty: Dictionary = model.try_spender(true, true)
	_check(not empty.ok and empty.event == "not_enough_focus", "spender rejects insufficient Focus")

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

func _test_dodge() -> void:
	var model = Model.new()
	var dodge: Dictionary = model.try_dodge()
	var result: Dictionary = model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	_check(dodge.ok and model.is_dodging(), "dodge activates an avoidance window")
	_check(result.event == "avoided" and model.player_hp == Model.MAX_PLAYER_HP and not model.knocked_down, "dodge avoids an unblockable attack")

func _test_counter_and_stance_combo() -> void:
	var model = Model.new()
	var no_context: Dictionary = model.try_context()
	_check(not no_context.ok and no_context.event == "no_context_action", "context action reports when no window is active")
	model.open_counter_window(0.5)
	var distant_riposte: Dictionary = model.try_context(false, false)
	_check(not distant_riposte.ok and distant_riposte.event == "out_of_range_or_facing", "riposte requires range and facing")
	_check(model.counter_window_left > 0.0, "failed riposte keeps the counter window open")
	var riposte: Dictionary = model.try_context()
	_check(riposte.ok and riposte.event == "riposte", "context action ripostes during the counter window")
	_check(model.combo_window_left > 0.0 and model.focus == 1, "riposte opens a combo window and builds Focus")
	model.switch_stance()
	var distant_finisher: Dictionary = model.try_context(false, false)
	_check(not distant_finisher.ok and model.combo_window_left > 0.0, "failed finisher keeps the combo window open")
	var finisher: Dictionary = model.try_context(true, true)
	_check(finisher.ok and finisher.event == "finisher", "context action spends the combo window on a finisher")
	_check(finisher.get("stance_combo", false) and finisher.get("damage", 0) == 3, "Flow finisher receives the stance-combo bonus")
	_check(model.dummy_hp == Model.MAX_DUMMY_HP - 3 and model.combo_window_left == 0.0, "finisher deals damage and closes the combo window")

func _test_guard_finisher() -> void:
	var model = Model.new()
	model.open_counter_window()
	model.try_context()
	var finisher: Dictionary = model.try_context(true, true)
	_check(finisher.get("damage", 0) == 2 and not finisher.get("stance_combo", true), "Guard finisher works without the Flow bonus")

func _test_knockdown_escape() -> void:
	var model = Model.new()
	model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	var early: Dictionary = model.try_context()
	_check(not early.ok and early.event == "escape_not_ready" and model.knocked_down, "knockdown escape has a short unlock delay")
	model.tick(Model.KNOCKDOWN_ESCAPE_DELAY + 0.01)
	var escape: Dictionary = model.try_context()
	_check(escape.ok and escape.event == "escape" and not model.knocked_down, "context action escapes after the unlock delay")

func _test_automatic_recovery() -> void:
	var model = Model.new()
	model.resolve_incoming(Model.AttackKind.UNBLOCKABLE, true, true)
	model.tick(Model.KNOCKDOWN_DURATION + 0.01)
	_check(not model.knocked_down and model.last_event == "auto_recover", "knockdown automatically expires")

func _test_reset() -> void:
	var model = Model.new()
	model.try_basic_attack(true, true)
	model.switch_stance()
	model.reset()
	_check(model.player_hp == Model.MAX_PLAYER_HP and model.dummy_hp == Model.MAX_DUMMY_HP, "reset restores health")
	_check(model.focus == 0 and model.stance == Model.Stance.GUARD and not model.knocked_down, "reset restores stance and combat state")

func _check(condition: bool, description: String) -> void:
	checks += 1
	if not condition:
		failures += 1
		printerr("FAIL: " + description)
