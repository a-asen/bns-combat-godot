using Godot;

namespace BnsCombat3D.Tests;

/// <summary>Deterministic rules tests, ported from the 2D prototype's coverage.</summary>
public static class ModelTests
{
	private static readonly Vector3 Forward = Vector3.Right;
	private static readonly Vector3 Near = new(1.6f, 0f, 0f);
	private static readonly Vector3 Far = new(40f, 0f, 0f);
	private static readonly Vector3 Side = new(0f, 0f, 1.6f);
	private static readonly Vector3 Back = new(-1.6f, 0f, 0f);

	public static void Run(Checker c)
	{
		TuningAndTables(c);
		AttackCones(c);
		FrontBasicHit(c);
		FreeWhiffs(c);
		SpenderRules(c);
		FailedStatesAreFree(c);
		ActiveWindow(c);
		CommitmentLockdown(c);
		BlockBasics(c);
		GuardLoweredByCombatActions(c);
		GuardSurvivesCrowdControl(c);
		JabRules(c);
		SweepRules(c);
		JumpRules(c);
		EscapeCooldowns(c);
		ContextPrompt(c);
		DodgeAndDash(c);
		RiposteAndFinisher(c);
		ComboWhiffs(c);
		StanceSwitch(c);
		GrabAndThrow(c);
		LauncherAndAerial(c);
		CrowdControl(c);
		EnemyAttacks(c);
		Hints(c);
		Reset(c);
	}

	// --- helpers -----------------------------------------------------------

	private static CombatResult Act(CombatModel model, string action) => action switch
	{
		"basic" => model.TryBasicAttack(Forward),
		"spender" => model.TrySpender(Forward),
		"grab" => model.TryGrab(Forward),
		"launcher" => model.TryLauncher(Forward),
		"sweep" => model.TrySweep(Forward),
		"context" => model.TryContext(Forward),
		_ => new CombatResult { Ok = false, Event = "unknown_action" },
	};

	private static CombatResult AdvanceToHit(CombatModel model, Vector3 at)
	{
		for (var i = 0; i < 200; i++)
		{
			if (model.HasPendingHit())
			{
				return model.ResolveAttack(at);
			}

			model.Tick(0.01f);
		}

		return new CombatResult { Ok = false, Event = "no_hit_window" };
	}

	private static void Finish(CombatModel model)
	{
		for (var i = 0; i < 400; i++)
		{
			if (!model.IsBusy())
			{
				return;
			}

			model.Tick(0.01f);
		}
	}

	private static CombatResult Swing(CombatModel model, string action, Vector3 at)
	{
		var started = Act(model, action);
		if (!started.Ok)
		{
			return started;
		}

		var hit = AdvanceToHit(model, at);
		Finish(model);
		return hit;
	}

	private static CombatResult Swing(CombatModel model, string action) => Swing(model, action, Near);

	private static void BankFocus(CombatModel model, int hits)
	{
		for (var i = 0; i < hits; i++)
		{
			Swing(model, "basic");
			model.Tick(CombatModel.CooldownDurations["basic_attack"] + 0.01f);
		}
	}

	// --- tests -------------------------------------------------------------

	private static void TuningAndTables(Checker c)
	{
		c.Check(CombatModel.AttackTunings.Count == 13, "one direction rule per player and enemy action (incl. the sweep)");
		c.Check(CombatModel.ActionTimings.Count == 13, "one start-up/active/recovery rule per action (incl. the sweep)");
		c.Check(CombatModel.CooldownDurations.ContainsKey("sweep") && CombatModel.CooldownDurations.ContainsKey("block_downtime"),
			"the sweep and the guard downtime have cooldown rows");
		c.Check(Mathf.IsEqualApprox(CombatModel.CooldownDurations["sweep"], 4f), "the sweep cooldown is 4 s");
		c.Check(Mathf.IsEqualApprox(CombatModel.CooldownDurations["block_downtime"], 3f), "the guard downtime row is 3 s");
		var sane = true;
		foreach (var tuning in CombatModel.AttackTunings.Values)
		{
			sane = sane && tuning.Range > 0f && tuning.ConeDegrees > 0f && tuning.ConeDegrees <= 180f;
		}

		c.Check(sane, "every direction rule uses a readable cone and a positive range");
		var model = new CombatModel();
		var complete = Combinable(model);
		c.Check(complete, "every action has a cooldown, a HUD label and starts ready");
		c.Check(CombatModel.ActionOrder.Length == CombatModel.CooldownDurations.Count,
			"the HUD order lists every cooldown action once");
		var obsolete = new[] { "block_release", "block_cancel", "block_hit", "block_expire" };
		var leftovers = 0;
		foreach (var action in obsolete)
		{
			if (CombatModel.CooldownDurations.ContainsKey(action) || CombatModel.CooldownLabels.ContainsKey(action)
				|| System.Array.IndexOf(CombatModel.ActionOrder, action) >= 0)
			{
				leftovers++;
			}
		}

		c.Check(leftovers == 0, "no obsolete timed-block cooldown rows remain anywhere");
		c.Check(CombatModel.CooldownDurations.ContainsKey("jump"), "Space jump has its own cooldown");
		c.Check(Mathf.IsEqualApprox(CombatModel.CooldownDurations["knockdown_escape"], 4f)
			&& Mathf.IsEqualApprox(CombatModel.CooldownDurations["grab_escape"], 4f),
			"knockdown and grab escapes use a 4 second cooldown");
	}

	private static bool Combinable(CombatModel model)
	{
		var complete = true;
		foreach (var action in CombatModel.ActionOrder)
		{
			complete = complete
				&& CombatModel.CooldownDurations.ContainsKey(action)
				&& CombatModel.CooldownLabels.ContainsKey(action)
				&& model.CooldownLeft(action) == 0f;
		}

		return complete;
	}

	private static void AttackCones(Checker c)
	{
		foreach (var action in new[] { "basic_attack", "spender", "riposte", "finisher", "grab", "launcher" })
		{
			c.Check(CombatModel.HitsTarget(action, Forward, Near), $"{action} connects in front and in range");
			c.Check(!CombatModel.HitsTarget(action, Forward, Side), $"{action} misses a target at the side");
			c.Check(!CombatModel.HitsTarget(action, Forward, Back), $"{action} misses a target behind");
			c.Check(!CombatModel.HitsTarget(action, Forward, Far), $"{action} misses an out-of-range target");
		}

		c.Check(CombatModel.InAttackCone("aerial", Forward, Back), "the aerial follow-up ignores direction");
		c.Check(!CombatModel.InAttackRange("aerial", 40f), "the aerial follow-up still checks range");
		c.Check(!CombatModel.InAttackCone("throw", Forward, Back), "the throw rejects a target behind");
		c.Check(CombatModel.InAttackCone("throw", Forward, new Vector3(1.6f, 0f, 1.0f)), "the throw accepts a wide arc");

		foreach (var kind in new[] { AttackKind.Blockable, AttackKind.Counterable, AttackKind.Unblockable, AttackKind.Grab })
		{
			var key = CombatModel.EnemyActionKey((int)kind);
			c.Check(CombatModel.HitsTarget(key, Forward, Near), $"{key} hits a target in front");
			c.Check(!CombatModel.HitsTarget(key, Forward, Side), $"{key} misses a sidestep");
			c.Check(!CombatModel.HitsTarget(key, Forward, Back), $"{key} misses a target behind");
		}
	}

	private static void FrontBasicHit(Checker c)
	{
		var model = new CombatModel();
		var hit = Swing(model, "basic");
		c.Check(hit.Ok && hit.Event == "basic_hit", "a front basic attack hits");
		c.Check(model.Focus == 1 && model.DummyHp == CombatModel.MaxDummyHp - 1,
			"the basic attack builds Focus and deals damage");
		c.Check(model.CooldownLeft("basic_attack") > 0f, "a successful basic attack starts its cooldown");
		var repeat = Act(model, "basic");
		c.Check(!repeat.Ok && repeat.Event == "cooldown" && repeat.Action == "basic_attack",
			"the basic attack cannot be spammed inside its cooldown");
	}

	private static void FreeWhiffs(Checker c)
	{
		foreach (var offset in new[] { Far, Back })
		{
			var model = new CombatModel();
			var started = Act(model, "basic");
			c.Check(started.Ok && started.Event == "basic_attack_started",
				$"a basic swing starts with nothing in front ({offset})");
			c.Check(model.CommitPhase == CombatModel.PhaseStartup && model.IsCommitted(),
				$"the free swing enters its committed start-up ({offset})");
			c.Check(model.CooldownLeft("basic_attack") > 0f, $"the free swing pays its cooldown up front ({offset})");
			var miss = AdvanceToHit(model, offset);
			c.Check(miss.Event == "attack_miss" && model.DummyHp == CombatModel.MaxDummyHp,
				$"the free swing whiffs for no damage ({offset})");
			c.Check(model.Focus == 0, $"a whiffed swing builds no Focus ({offset})");
			Finish(model);
			c.Check(model.CooldownLeft("basic_attack") > 0f, $"the whiff keeps its spent cooldown ({offset})");
		}
	}

	private static void SpenderRules(Checker c)
	{
		var model = new CombatModel();
		BankFocus(model, 2);
		var wrongStance = Act(model, "spender");
		c.Check(!wrongStance.Ok && wrongStance.Event == "requires_flow", "the spender requires Flow stance");
		model.SwitchStance();
		var before = model.DummyHp;
		var hit = Swing(model, "spender");
		c.Check(hit.Ok && model.Focus == 0 && model.DummyHp == before - 2,
			"the Flow spender consumes two Focus and deals damage");
		model.Tick(CombatModel.CooldownDurations["spender"] + 0.01f);
		var empty = Act(model, "spender");
		c.Check(!empty.Ok && empty.Event == "not_enough_focus", "the spender rejects insufficient Focus");

		foreach (var offset in new[] { Far, Back })
		{
			var whiff = new CombatModel();
			BankFocus(whiff, 2);
			whiff.SwitchStance();
			var hpBefore = whiff.DummyHp;
			var start = Act(whiff, "spender");
			c.Check(start.Ok && start.Event == "spender_started", $"the burst starts with no target ({offset})");
			c.Check(whiff.Focus == 0, $"the burst pays its 2 Focus at commit ({offset})");
			var miss = AdvanceToHit(whiff, offset);
			c.Check(miss.Event == "attack_miss" && whiff.DummyHp == hpBefore,
				$"the burst whiffs for no damage ({offset})");
			Finish(whiff);
			c.Check(whiff.Focus == 0 && whiff.CooldownLeft("spender") > 0f,
				$"the whiffed burst keeps its Focus and cooldown cost ({offset})");
		}
	}

	private static void FailedStatesAreFree(Checker c)
	{
		var model = new CombatModel();
		c.Check(!Act(model, "spender").Ok && model.CooldownLeft("spender") == 0f,
			"a wrong-stance spender consumes no cooldown");
		model.SwitchStance();
		c.Check(!Act(model, "spender").Ok && model.CooldownLeft("spender") == 0f,
			"a failed Focus check consumes no cooldown");
		c.Check(!Act(model, "launcher").Ok && model.CooldownLeft("launcher") == 0f,
			"a launcher in the wrong stance consumes no cooldown");
		var noContext = Act(model, "context");
		c.Check(!noContext.Ok && noContext.Event == "no_context_action",
			"the context action reports when no window is active");
		c.Check(model.CooldownLeft("riposte") == 0f && model.CooldownLeft("finisher") == 0f,
			"a no-op context press costs nothing");
		c.Check(!model.IsBusy() && model.GrabWindowLeft == 0f && model.Focus == 0,
			"rejected states never start an action or spend a resource");
	}

	private static void ActiveWindow(Checker c)
	{
		var model = new CombatModel();
		Act(model, "basic");
		c.Check(model.DummyHp == CombatModel.MaxDummyHp, "starting a swing deals no damage");
		model.Tick(0.05f);
		c.Check(model.DummyHp == CombatModel.MaxDummyHp && !model.HasPendingHit(),
			"damage waits for the active window");
		model.Tick(0.06f);
		c.Check(model.HasPendingHit() && model.CommitPhase == CombatModel.PhaseActive,
			"the active window requests a hit");
		var hit = model.ResolveAttack(Near);
		c.Check(hit.Event == "basic_hit" && model.DummyHp == CombatModel.MaxDummyHp - 1,
			"the hit lands when the active window resolves");
		c.Check(model.ResolveAttack(Near).Event == "no_pending_hit", "a spent window cannot hit twice");

		var late = new CombatModel();
		var timing = CombatModel.Timing("basic_attack");
		Act(late, "basic");
		late.Tick(timing.Startup + timing.Active + 0.01f);
		c.Check(late.CommitPhase == CombatModel.PhaseRecovery, "the unresolved swing crosses into recovery");
		c.Check(!late.HasPendingHit(), "the pending hit expires at the active/recovery boundary");
		c.Check(late.DummyHp == CombatModel.MaxDummyHp, "the expired pending hit deals no damage");
	}

	private static void CommitmentLockdown(Checker c)
	{
		var model = new CombatModel();
		c.Check(model.MoveScale() == 1f, "movement is free outside a commitment");
		var started = Act(model, "basic");
		c.Check(started.Ok && model.IsCommitted(), "the swing enters the committed window");
		c.Check(model.MoveScale() == 0f, "the committed start-up roots the player");
		var rejected = Act(model, "basic");
		c.Check(!rejected.Ok && rejected.Event == "committed", "input is rejected during the commitment");
		c.Check(!model.TryDodge().Ok && !model.TryDash().Ok, "dodge and dash cannot cancel the start-up");
		c.Check(!model.TryRaiseGuard(), "guard cannot be raised during the commitment");
		c.Check(model.GetContextHint().StartsWith("Committed"), "the hint reports the committed lock");
		model.Tick(CombatModel.Timing("basic_attack").Startup + 0.01f);
		c.Check(model.CommitPhase == CombatModel.PhaseActive && model.HasPendingHit(),
			"the active window opens after start-up");
		c.Check(model.MoveScale() == 0f, "the active window stays rooted");
		model.ResolveAttack(Near);
		model.Tick(CombatModel.Timing("basic_attack").Active);
		c.Check(model.CommitPhase == CombatModel.PhaseRecovery, "the active window hands over to recovery");
		c.Check(Mathf.IsEqualApprox(model.MoveScale(), CombatModel.RecoveryMoveScale),
			"recovery slows movement instead of rooting it");
		c.Check(model.TryDodge().Ok, "dodge can cancel the remaining recovery");
		c.Check(!model.IsBusy() && model.MoveScale() == 1f, "dodging clears the commitment");
	}

	private static void BlockBasics(Checker c)
	{
		// Timed guard: a 1.0 s active window, then a 3.0 s downtime.
		var model = new CombatModel();
		c.Check(model.TryRaiseGuard(), "key 1 raises the guard in Guard stance");
		c.Check(Mathf.IsEqualApprox(model.BlockTimeLeft, CombatModel.BlockActiveDuration),
			"the guard window starts at 1.0 s");
		model.Tick(0.5f);
		c.Check(model.Blocking && model.BlockTimeLeft < 0.6f, "the active window counts down");
		c.Check(!model.TryRaiseGuard(), "pressing key 1 while guarding is a no-op");
		c.Check(model.Blocking, "the no-op press leaves the guard active");
		model.Tick(0.6f);
		c.Check(!model.Blocking, "the guard drops when the 1.0 s window expires");
		c.Check(Mathf.IsEqualApprox(model.BlockDowntimeLeft(), 3f), "expiry starts the 3.0 s downtime");
		c.Check(!model.TryRaiseGuard(), "key 1 is refused during the downtime");
		model.Tick(3.01f);
		c.Check(model.BlockDowntimeLeft() == 0f, "the downtime clears after 3 s");
		c.Check(model.TryRaiseGuard(), "key 1 works again once the downtime is over");

		// Blocked hits keep the guard and never add lockout.
		var blocked = new CombatModel();
		blocked.TryRaiseGuard();
		blocked.Tick(0.4f);
		var before = blocked.BlockTimeLeft;
		var result = blocked.ResolveIncoming(AttackKind.Blockable, true, true);
		c.Check(result.Event == "blocked" && result.Blocked && blocked.Blocking, "a blocked hit keeps the guard up");
		c.Check(Mathf.IsEqualApprox(blocked.BlockTimeLeft, before), "a blocked hit neither extends nor shortens the window");
		c.Check(blocked.BlockDowntimeLeft() == 0f, "a blocked hit adds no downtime");
		blocked.Tick(0f);
		c.Check(blocked.CooldownLeft("block_downtime") == 0f, "no block lockout row is touched by a blocked hit");

		var exposed = new CombatModel();
		exposed.TryRaiseGuard();
		c.Check(exposed.ResolveIncoming(AttackKind.Blockable, true, false).Event == "hit",
			"blocking fails outside the 120 degree cone");
		c.Check(!CombatModel.IsInBlockCone(Forward, Side), "a side attack bypasses the block cone");
		c.Check(!CombatModel.IsInBlockCone(Forward, Back), "a back attack bypasses the block cone");
		c.Check(CombatModel.IsInBlockCone(Forward, new Vector3(1.6f, 0f, 0.6f)),
			"an angled attack inside the cone is blockable");

		var flow = new CombatModel();
		flow.SwitchStance();
		c.Check(!flow.TryRaiseGuard(), "Flow stance cannot raise a guard");
	}

	private static void GuardLoweredByCombatActions(Checker c)
	{
		// Every combat-action input lowers the guard and starts the 3 s downtime,
		// even when the action itself then fails its own gates.
		foreach (var action in new[] { "basic", "spender", "grab", "launcher", "context", "sweep", "jump", "dodge", "dash", "stance" })
		{
			var model = new CombatModel();
			c.Check(model.TryRaiseGuard(), $"{action}: the guard is up before the action");
			switch (action)
			{
				case "basic":
					model.TryBasicAttack(Forward);
					break;
				case "spender":
					model.TrySpender(Forward);
					break;
				case "grab":
					model.TryGrab(Forward);
					break;
				case "launcher":
					model.TryLauncher(Forward);
					break;
				case "context":
					model.TryContext(Forward);
					break;
				case "sweep":
					model.TrySweep(Forward);
					break;
				case "jump":
					model.TryJump();
					break;
				case "dodge":
					model.TryDodge();
					break;
				case "dash":
					model.TryDash();
					break;
				default:
					model.SwitchStance();
					break;
			}

			c.Check(!model.Blocking, $"{action}: the combat action lowers the guard");
			c.Check(Mathf.IsEqualApprox(model.BlockDowntimeLeft(), 3f), $"{action}: the combat action starts the 3 s downtime");
		}

		var failing = new CombatModel();
		failing.TryRaiseGuard();
		var spender = failing.TrySpender(Forward); // Guard stance: the burst cannot start
		c.Check(!spender.Ok && spender.Event == "requires_flow", "a failing action really failed");
		c.Check(!failing.Blocking && Mathf.IsEqualApprox(failing.BlockDowntimeLeft(), 3f),
			"a failed action still lowers the guard and starts the downtime");

		var movement = new CombatModel();
		movement.TryRaiseGuard();
		movement.Tick(0.5f);
		c.Check(movement.Blocking, "movement and time inside the window do not lower the guard");
		var hit = movement.ResolveIncoming(AttackKind.Counterable, true, true);
		c.Check(hit.Event == "hit" && movement.Blocking, "a hit through the guard does not lower it");
		c.Check(movement.BlockDowntimeLeft() == 0f, "a hit through the guard starts no downtime");
	}

	private static void JabRules(Checker c)
	{
		var left = new CombatModel();
		var start = left.TryBasicAttack(Forward, CombatModel.JabSide.Left);
		c.Check(start.Ok && start.Side == 0, "LMB starts a left jab and reports the side");
		c.Check(left.CommitSide == CombatModel.JabSide.Left, "the commit remembers the left side");
		var hit = AdvanceToHit(left, Near);
		c.Check(hit.Event == "basic_hit" && hit.Side == 0 && hit.Damage == 1, "the left jab lands and reports its side");
		c.Check(left.Focus == 1, "the left jab builds Focus");
		Finish(left);
		var shared = left.TryBasicAttack(Forward, CombatModel.JabSide.Right);
		c.Check(!shared.Ok && shared.Event == "cooldown" && shared.Action == "basic_attack",
			"the right jab shares the left jab's cooldown");

		var right = new CombatModel();
		var rightStart = right.TryBasicAttack(Forward, CombatModel.JabSide.Right);
		c.Check(rightStart.Ok && rightStart.Side == 1, "RMB starts a right jab and reports the side");
		var rightHit = AdvanceToHit(right, Near);
		c.Check(rightHit.Event == "basic_hit" && rightHit.Side == 1, "the right jab lands and reports its side");
		c.Check(right.Focus == 1, "the right jab also builds Focus");
		Finish(right);

		var whiff = new CombatModel();
		c.Check(whiff.TryBasicAttack(Forward, CombatModel.JabSide.Right).Ok, "a jab starts with no target");
		var miss = AdvanceToHit(whiff, Far);
		c.Check(miss.Event == "attack_miss" && miss.Side == 1 && whiff.DummyHp == CombatModel.MaxDummyHp,
			"a right jab whiffs without a target and keeps its side");
		Finish(whiff);
		c.Check(whiff.CooldownLeft("basic_attack") > 0f, "the whiffed jab pays the shared basic cooldown");
	}

	private static void SweepRules(Checker c)
	{
		var model = new CombatModel();
		c.Check(model.CooldownLeft("sweep") == 0f, "the sweep starts ready");
		var start = model.TrySweep(Forward);
		c.Check(start.Ok && start.Event == "sweep_started", "key 3 starts the sweep");
		c.Check(model.CooldownLeft("sweep") > 0f, "the sweep pays its 4 s cooldown up front");
		c.Check(model.CommitAction == "sweep" && model.IsCommitted(), "the sweep commits like any attack");
		c.Check(Mathf.IsEqualApprox(model.MoveScale(), 0f), "the sweep roots the player while committed");
		var hit = AdvanceToHit(model, Near);
		c.Check(hit.Event == "sweep_hit" && hit.Damage == 1 && hit.SweepKnockdown,
			"the sweep hits for 1 and knocks the target down");
		c.Check(model.DummyHp == CombatModel.MaxDummyHp - 1, "the sweep damage applies");
		c.Check(model.TargetControlKind == "knockdown"
			&& Mathf.IsEqualApprox(model.TargetControlLeft, CombatModel.SweepControlDuration),
			"the sweep opens a 1.2 s knockdown control window");
		Finish(model);
		model.Tick(CombatModel.SweepControlDuration + 0.01f);
		c.Check(model.TargetControlLeft == 0f && model.TargetControlKind == "", "the sweep control window expires");
		model.Tick(CombatModel.CooldownDurations["sweep"] + 0.01f);
		c.Check(model.TrySweep(Forward).Ok, "the sweep returns after its cooldown");

		var behind = new CombatModel();
		behind.TrySweep(Forward);
		var miss = AdvanceToHit(behind, Back);
		c.Check(miss.Event == "attack_miss" && behind.DummyHp == CombatModel.MaxDummyHp,
			"the sweep whiffs against a target behind it");
		Finish(behind);

		var free = new CombatModel();
		c.Check(free.TrySweep(Forward).Ok, "the sweep starts with no target at all");
		var freeMiss = AdvanceToHit(free, Far);
		c.Check(freeMiss.Event == "attack_miss" && free.DummyHp == CombatModel.MaxDummyHp, "a targetless sweep whiffs");
		Finish(free);
		c.Check(free.CooldownLeft("sweep") > 0f, "a whiffed sweep still pays its cooldown");

		// No control refresh: held, airborne and already-knocked-down targets keep their window.
		var held = new CombatModel();
		held.SwitchStance();
		Swing(held, "grab");
		var heldBefore = held.TargetControlLeft;
		var heldHp = held.DummyHp;
		Swing(held, "sweep");
		c.Check(held.DummyHp == heldHp - 1, "the sweep still damages a held target");
		c.Check(held.TargetControlKind == "held" && held.TargetControlLeft <= heldBefore,
			"the sweep does not refresh an active hold");

		var airborne = new CombatModel();
		Swing(airborne, "launcher");
		var airborneBefore = airborne.TargetControlLeft;
		var airborneHp = airborne.DummyHp;
		Swing(airborne, "sweep");
		c.Check(airborne.DummyHp == airborneHp - 1, "the sweep still damages an airborne target");
		c.Check(airborne.TargetControlKind == "airborne" && airborne.TargetControlLeft < airborneBefore,
			"the sweep does not refresh an airborne target");

		var knocked = new CombatModel();
		knocked.SwitchStance();
		Swing(knocked, "grab");
		Swing(knocked, "grab");
		var knockedBefore = knocked.TargetControlLeft;
		var knockedHp = knocked.DummyHp;
		Swing(knocked, "sweep");
		c.Check(knocked.DummyHp == knockedHp - 1, "the sweep still damages a knocked-down target");
		c.Check(knocked.TargetControlKind == "knockdown" && knocked.TargetControlLeft < knockedBefore,
			"the sweep does not refresh an existing knockdown");
	}

	private static void GuardSurvivesCrowdControl(Checker c)
	{
		var slam = new CombatModel();
		c.Check(slam.TryRaiseGuard(), "the guard is up before the slam");
		var knockdown = slam.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(knockdown.Event == "knockdown" && slam.KnockedDown, "the slam knocks the player down");
		c.Check(slam.Blocking && slam.BlockDowntimeLeft() == 0f, "knockdown neither lowers the guard nor starts downtime");
		slam.Tick(0.4f);
		c.Check(slam.Blocking, "the timed guard window keeps running through a knockdown");
		// An airborne player is not hit by the slam at all, so the jump survives it…
		var airborne = new CombatModel();
		c.Check(airborne.TryJump().Ok && airborne.IsJumping(), "a jump starts before the slam");
		var avoidedSlam = airborne.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(avoidedSlam.Event == "avoided" && airborne.IsJumping() && !airborne.KnockedDown,
			"an airborne player keeps jumping through the red slam");

		// …while a grab still lands and cancels the jump.
		var grabbedMidAir = new CombatModel();
		c.Check(grabbedMidAir.TryJump().Ok && grabbedMidAir.IsJumping(), "a jump starts before the grab");
		var midAirGrab = grabbedMidAir.ResolveIncoming(AttackKind.Grab, true, true);
		c.Check(midAirGrab.Event == "grabbed" && grabbedMidAir.Grabbed && !grabbedMidAir.IsJumping(),
			"a grab cancels an airborne jump");
		slam.Tick(0.7f);
		c.Check(!slam.Blocking && slam.BlockDowntimeLeft() > 0f,
			"the 1 s guard window expires on its own schedule, not from the slam");
		c.Check(!slam.TryRaiseGuard(), "key 1 is refused during the downtime after a knockdown");

		var grab = new CombatModel();
		c.Check(grab.TryRaiseGuard(), "the guard is up before the grab");
		var grabbed = grab.ResolveIncoming(AttackKind.Grab, true, true);
		c.Check(grabbed.Event == "grabbed" && grab.Blocking && grab.BlockDowntimeLeft() == 0f,
			"a grab neither lowers the guard nor starts downtime");
		grab.Tick(CombatModel.GrabEscapeDelay + 0.01f);
		c.Check(grab.TryContext(Vector3.Right).Event == "grab_escape", "the grab can still be escaped");
		c.Check(!grab.Blocking, "the escape input lowers the guard (it is a combat action)");

		var unable = new CombatModel();
		unable.ResolveIncoming(AttackKind.Grab, true, true);
		c.Check(!unable.TryRaiseGuard(), "a grabbed player cannot raise a new guard");
		var down = new CombatModel();
		down.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(!down.TryRaiseGuard(), "a knocked-down player cannot raise a new guard");
	}

	private static void JumpRules(Checker c)
	{
		var model = new CombatModel();
		c.Check(model.TryJump().Ok && model.IsJumping(), "Space starts a jump");
		c.Check(model.CooldownLeft("jump") > 0f, "the jump starts its cooldown");
		c.Check(model.JumpProgress() >= 0f && model.JumpProgress() <= 1f, "the jump exposes a 0..1 progress");
		model.Tick(CombatModel.CooldownDurations["jump"] + 0.01f);
		c.Check(!model.IsJumping(), "the airborne state ends when the jump finishes");

		// Airborne avoids the whole red attack, and only that one.
		var airborne = new CombatModel();
		airborne.TryJump();
		var red = airborne.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(red.Event == "avoided" && airborne.PlayerHp == CombatModel.MaxPlayerHp && !airborne.KnockedDown,
			"an airborne player avoids the entire red slam");

		foreach (var kind in new[] { AttackKind.Blockable, AttackKind.Counterable, AttackKind.Grab })
		{
			var hit = new CombatModel();
			hit.TryJump();
			var result = hit.ResolveIncoming(kind, true, true);
			c.Check(result.Event != "avoided", $"jumping does not avoid a {kind} attack");
		}

		var grounded = new CombatModel();
		var slam = grounded.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(slam.Event == "knockdown" && grounded.KnockedDown, "the red slam still knocks down a grounded player");

		var guard = new CombatModel();
		guard.TryRaiseGuard();
		var jump = guard.TryJump();
		c.Check(jump.Ok && !guard.Blocking, "jump input lowers the timed guard and starts downtime");
		c.Check(jump.Ok, "jump still started");
	}

	private static void EscapeCooldowns(Checker c)
	{
		c.Check(Mathf.IsEqualApprox(CombatModel.CooldownDurations["knockdown_escape"], 4f),
			"the knockdown escape cooldown is 4 s");
		c.Check(Mathf.IsEqualApprox(CombatModel.CooldownDurations["grab_escape"], 4f),
			"the grab escape cooldown is 4 s");
		c.Check(CombatModel.CooldownLabels["knockdown_escape"].Contains("KD")
			&& CombatModel.CooldownLabels["grab_escape"].Contains("grab"), "escape labels are unchanged in wording");

		var down = new CombatModel();
		down.ResolveIncoming(AttackKind.Unblockable, true, true);
		down.Tick(CombatModel.KnockdownEscapeDelay + 0.01f);
		c.Check(down.TryContext(Vector3.Right).Event == "escape", "the knockdown escape still works");
		c.Check(Mathf.IsEqualApprox(down.CooldownLeft("knockdown_escape"), 4f),
			"the knockdown escape starts its new 4 s cooldown after success");

		var grab = new CombatModel();
		grab.ResolveIncoming(AttackKind.Grab, true, true);
		grab.Tick(CombatModel.GrabEscapeDelay + 0.01f);
		c.Check(grab.TryContext(Vector3.Right).Event == "grab_escape", "the grab escape still works");
		c.Check(grab.CooldownLeft("grab_escape") > 3.5f, "the grab escape starts its 4 s cooldown after success");

		var auto = new CombatModel();
		auto.ResolveIncoming(AttackKind.Unblockable, true, true);
		auto.Tick(CombatModel.KnockdownDuration + 0.01f);
		c.Check(!auto.KnockedDown && auto.LastEvent == "auto_recover",
			"automatic knockdown recovery timing is unchanged");
	}

	private static void ContextPrompt(Checker c)
	{
		var none = new CombatModel();
		c.Check(none.ContextActionName() == "" && none.ContextPromptText().Contains("no context action"),
			"the E prompt reports when nothing is available");
		c.Check(none.ContextPromptText().StartsWith("E"), "the E prompt is prefixed with the key");

		var riposte = new CombatModel();
		riposte.OpenCounterWindow(0.4f);
		c.Check(riposte.ContextActionName() == "RIPOSTE", "the prompt names the riposte");
		c.Check(riposte.ContextPromptText().Contains("RIPOSTE") && riposte.ContextPromptText().Contains("window"),
			"the riposte prompt includes its window time");

		var finisher = new CombatModel();
		finisher.OpenCounterWindow(0.4f);
		finisher.TryContext(Vector3.Right);
		AdvanceToHit(finisher, Near);
		Finish(finisher);
		c.Check(finisher.ComboWindowLeft > 0f && finisher.ContextActionName() == "FINISHER",
			"the prompt names the finisher when the combo window is open");

		var down = new CombatModel();
		down.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(down.ContextActionName() == "ESCAPE KNOCKDOWN", "the prompt names the knockdown escape");
		c.Check(down.ContextPromptText().Contains("unlocks") || down.ContextPromptText().Contains("ready"),
			"the knockdown prompt explains the delay");
		var grab = new CombatModel();
		grab.ResolveIncoming(AttackKind.Grab, true, true);
		c.Check(grab.ContextActionName() == "ESCAPE GRAB", "the prompt names the grab escape");
	}

	private static void DodgeAndDash(Checker c)
	{
		var model = new CombatModel();
		c.Check(model.TryDodge().Ok && model.IsDodging(), "dodge opens an avoidance window");
		c.Check(model.ResolveIncoming(AttackKind.Unblockable, true, true).Event == "avoided",
			"dodge avoids an unblockable hit");
		c.Check(!model.TryDodge().Ok && model.CooldownLeft("dodge") > 0f, "dodge has a cooldown");

		var dash = new CombatModel();
		c.Check(dash.TryDash().Ok && dash.IsDashing() && !dash.IsDodging(), "dash is a movement window, not a dodge");
		var hit = dash.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(hit.Event == "knockdown" && dash.KnockedDown, "dash does not avoid attacks");
		c.Check(!dash.TryDodge().Ok, "a knocked-down player cannot dodge");
	}

	private static void RiposteAndFinisher(Checker c)
	{
		var model = new CombatModel();
		model.OpenCounterWindow(0.5f);
		var riposte = Swing(model, "context");
		c.Check(riposte.Event == "riposte", "E ripostes inside the counter window");
		c.Check(model.ComboWindowLeft > 0f && model.Focus == 1, "the riposte opens a combo window and builds Focus");
		model.SwitchStance();
		var finisher = Swing(model, "context");
		c.Check(finisher.Event == "finisher" && finisher.Damage == 3 && finisher.StanceCombo,
			"the Flow finisher receives the stance-combo bonus");
		c.Check(model.ComboWindowLeft == 0f, "the finisher closes the combo window");

		var guard = new CombatModel();
		guard.OpenCounterWindow(0.5f);
		Swing(guard, "context");
		var plain = Swing(guard, "context");
		c.Check(plain.Damage == 2 && !plain.StanceCombo, "the Guard finisher works without the Flow bonus");
	}

	private static void ComboWhiffs(Checker c)
	{
		var model = new CombatModel();
		model.OpenCounterWindow(0.5f);
		var whiff = Swing(model, "context", Back);
		c.Check(whiff.Event == "attack_miss" && model.ComboWindowLeft == 0f && model.Focus == 0,
			"a riposte with nothing in reach commits, whiffs and opens no window");
		c.Check(model.CooldownLeft("riposte") > 0f, "a whiffed riposte pays its cooldown");

		var finisher = new CombatModel();
		finisher.OpenCounterWindow(0.5f);
		Swing(finisher, "context");
		var hpBefore = finisher.DummyHp;
		var miss = Swing(finisher, "context", Back);
		c.Check(miss.Event == "attack_miss" && finisher.ComboWindowLeft > 0f,
			"a whiffed finisher leaves the combo window open");
		c.Check(finisher.DummyHp == hpBefore, "a whiffed finisher deals no damage");
	}

	private static void StanceSwitch(Checker c)
	{
		var model = new CombatModel();
		c.Check(model.SwitchStance().Ok, "stance switching works when ready");
		var quick = model.SwitchStance();
		c.Check(!quick.Ok && quick.Event == "cooldown" && quick.Action == "stance_switch",
			"stance switching has a cooldown");
		c.Check(model.Stance == Stance.Flow, "a blocked switch keeps the current stance");
		model.Tick(CombatModel.CooldownDurations["stance_switch"] + 0.01f);
		c.Check(model.SwitchStance().Ok && model.Stance == Stance.Guard, "the stance switch returns after its cooldown");
	}

	private static void GrabAndThrow(Checker c)
	{
		var model = new CombatModel();
		var guardGrab = Act(model, "grab");
		c.Check(!guardGrab.Ok && guardGrab.Event == "requires_flow", "the grab requires Flow stance");
		c.Check(model.CooldownLeft("grab") == 0f, "a wrong-stance grab costs nothing");
		model.SwitchStance();

		var whiff = Swing(model, "grab", Far);
		c.Check(whiff.Event == "attack_miss", "a grab with nothing in range commits and whiffs");
		c.Check(model.GrabWindowLeft == 0f && model.TargetControlLeft == 0f,
			"a whiffed grab takes no control of the target");
		c.Check(model.CooldownLeft("grab") > 0f, "a whiffed grab pays its cooldown");
		model.Tick(CombatModel.CooldownDurations["grab"] + 0.01f);

		var grab = Swing(model, "grab");
		c.Check(grab.Event == "grab", "the Flow grab connects in front and in range");
		c.Check(model.GrabWindowLeft > 0f && model.TargetControlKind == "held",
			"the grab holds the target in a control state");
		var throwResult = Swing(model, "grab");
		c.Check(throwResult.Event == "throw" && throwResult.Damage == 2 && throwResult.TargetKnockdown,
			"the second F throws for damage and a knockdown");
		c.Check(model.TargetControlKind == "knockdown" && model.GrabWindowLeft == 0f,
			"the throw leaves a knockdown control window");
		c.Check(!Act(model, "grab").Ok && model.CooldownLeft("grab") > 0f, "the grab cannot repeat inside its cooldown");

		var lapsed = new CombatModel();
		lapsed.SwitchStance();
		Swing(lapsed, "grab");
		lapsed.GrabWindowLeft = 0.05f;
		var lateThrow = Act(lapsed, "grab");
		c.Check(lateThrow.Event == "throw_started", "the throw starts while the hold is live");
		var miss = AdvanceToHit(lapsed, Near);
		c.Check(miss.Event == "attack_miss" && lapsed.DummyHp == CombatModel.MaxDummyHp,
			"a hold that lapses before the active frame whiffs cleanly");

		var expiry = new CombatModel();
		expiry.SwitchStance();
		Swing(expiry, "grab");
		expiry.Tick(CombatModel.GrabHoldDuration + 0.01f);
		c.Check(expiry.GrabWindowLeft == 0f && expiry.TargetControlKind == "",
			"an expired hold releases the target");
		c.Check(expiry.LastEvent == "grab_released", "an expired hold reports a release");
	}

	private static void LauncherAndAerial(Checker c)
	{
		var model = new CombatModel();
		var whiff = Swing(model, "launcher", Far);
		c.Check(whiff.Event == "attack_miss" && !model.TargetAirborne,
			"a launcher with nothing in range commits and whiffs");
		model.Tick(CombatModel.CooldownDurations["launcher"] + 0.01f);

		var launch = Swing(model, "launcher");
		c.Check(launch.Event == "launcher", "the Guard launcher connects");
		c.Check(model.TargetAirborne && model.AerialWindowLeft > 0f && model.TargetControlKind == "airborne",
			"the launcher opens an airborne follow-up window");
		c.Check(!Act(model, "launcher").Ok, "the Guard aerial is refused while still in Guard");
		model.SwitchStance();
		var aerial = Swing(model, "launcher");
		c.Check(aerial.Event == "aerial_hit" && aerial.Damage == 3, "the Flow aerial deals bonus damage");
		c.Check(!model.TargetAirborne && model.TargetControlKind == "knockdown",
			"the aerial follow-up knocks the target down");
		c.Check(!Act(model, "launcher").Ok, "launcher itself requires Guard stance");

		var landing = new CombatModel();
		Swing(landing, "launcher");
		landing.Tick(CombatModel.AerialWindowDuration + 0.01f);
		c.Check(!landing.TargetAirborne && landing.LastEvent == "target_landed",
			"an expired aerial window lands the target cleanly");
	}

	private static void CrowdControl(Checker c)
	{
		var grabbed = new CombatModel();
		grabbed.SwitchStance();
		grabbed.ResolveIncoming(AttackKind.Grab, true, true);
		foreach (var action in new[] { "basic", "spender", "grab", "launcher" })
		{
			var result = Act(grabbed, action);
			c.Check(!result.Ok && result.Event == "unavailable", $"a grabbed player cannot use {action}");
		}

		c.Check(grabbed.SwitchStance().Event == "unavailable", "a grabbed player cannot switch stance");
		c.Check(Act(grabbed, "context").Event == "escape_not_ready", "the grabbed contextual action is the escape");
		grabbed.Tick(CombatModel.GrabEscapeDelay + 0.01f);
		c.Check(Act(grabbed, "context").Event == "grab_escape", "E breaks the grab after the delay");

		var down = new CombatModel();
		down.SwitchStance();
		down.ResolveIncoming(AttackKind.Unblockable, true, true);
		foreach (var action in new[] { "basic", "spender", "grab", "launcher" })
		{
			var result = Act(down, action);
			c.Check(!result.Ok && result.Event == "unavailable", $"a knocked-down player cannot use {action}");
		}

		c.Check(down.SwitchStance().Event == "unavailable", "a knocked-down player cannot switch stance");
		c.Check(down.PlayerHp == CombatModel.MaxPlayerHp - 1, "the slam costs one HP");
		down.Tick(CombatModel.KnockdownEscapeDelay + 0.01f);
		c.Check(Act(down, "context").Event == "escape", "the knockdown escape works after its delay");

		var auto = new CombatModel();
		auto.ResolveIncoming(AttackKind.Unblockable, true, true);
		auto.Tick(CombatModel.KnockdownDuration + 0.01f);
		c.Check(!auto.KnockedDown && auto.LastEvent == "auto_recover", "knockdown auto-recovers");

		var autoGrab = new CombatModel();
		autoGrab.ResolveIncoming(AttackKind.Grab, true, true);
		autoGrab.Tick(CombatModel.GrabbedDuration + 0.01f);
		c.Check(!autoGrab.Grabbed && autoGrab.LastEvent == "grab_auto_recover", "the grab auto-recovers");
	}

	private static void EnemyAttacks(Checker c)
	{
		var model = new CombatModel();
		model.BeginEnemyAttack(AttackKind.Blockable, new Vector3(-2f, 0f, 0f));
		c.Check(model.EnemyPhase == CombatModel.PhaseStartup, "the telegraph starts a committed enemy attack");
		c.Check(model.EnemyDirection.IsEqualApprox(Vector3.Left), "the telegraph locks the dummy's facing");
		model.Tick(CombatModel.Timing("enemy_blockable").Startup + 0.01f);
		c.Check(model.EnemyPhase == CombatModel.PhaseActive && model.HasEnemyHit(), "the strike window opens");
		c.Check(model.EnemyDirection.IsEqualApprox(Vector3.Left), "the locked direction survives the telegraph");
		var sidestep = model.ResolveEnemyAttack(new Vector3(0f, 0f, 2f), true);
		c.Check(sidestep.Event == "avoided" && model.PlayerHp == CombatModel.MaxPlayerHp,
			"a sidestep beats the locked cone");

		var blocked = new CombatModel();
		blocked.TryRaiseGuard();
		blocked.BeginEnemyAttack(AttackKind.Blockable, new Vector3(-2f, 0f, 0f));
		blocked.Tick(0.91f);
		c.Check(blocked.ResolveEnemyAttack(new Vector3(-2f, 0f, 0f), true).Event == "blocked",
			"a front attack into an active block is blocked");

		var counter = new CombatModel();
		counter.BeginEnemyAttack(AttackKind.Counterable, new Vector3(-2f, 0f, 0f));
		counter.Tick(0.6f);
		c.Check(counter.CounterWindowLeft > 0f, "the riposte window opens near the end of the telegraph");

		var grabTell = new CombatModel();
		grabTell.BeginEnemyAttack(AttackKind.Grab, new Vector3(-2f, 0f, 0f));
		grabTell.Tick(CombatModel.Timing("enemy_grab").Startup + 0.01f);
		var grabbed = grabTell.ResolveEnemyAttack(new Vector3(-2f, 0f, 0f), true);
		c.Check(grabbed.Event == "grabbed" && grabTell.Grabbed && grabTell.PlayerHp == CombatModel.MaxPlayerHp,
			"the purple grab lands as a distinct no-damage control state");

		var control = new CombatModel();
		control.SwitchStance();
		control.BeginEnemyAttack(AttackKind.Blockable, new Vector3(-2f, 0f, 0f));
		Swing(control, "grab");
		c.Check(control.EnemyPhase == "" && !control.HasEnemyHit(),
			"player target control cancels the dummy's telegraph");
	}

	private static void Hints(Checker c)
	{
		var model = new CombatModel();
		model.OpenCounterWindow(0.5f);
		var hint = model.GetContextHint();
		c.Check(hint.Contains("whiff") && !hint.Contains("in front"),
			"the riposte hint offers the swing and warns it can whiff");
		c.Check(!new CombatModel().GetContextHint().Contains("in front"),
			"the default hint does not demand a target to start a launcher or grab");
		c.Check(new CombatModel().BlockStatus() == "guard ready", "the HUD reports a ready guard");
		var raised = new CombatModel();
		raised.TryRaiseGuard();
		c.Check(raised.BlockStatus().StartsWith("GUARD ") && raised.BlockStatus().Contains("1.0"),
			"the HUD shows the active guard window with its remaining time");
		var downed = new CombatModel();
		downed.TryRaiseGuard();
		downed.Tick(1.01f);
		c.Check(downed.BlockStatus().StartsWith("GUARD DOWN") && downed.BlockStatus().Contains("3.0"),
			"the HUD shows the downtime remaining");

		var air = new CombatModel();
		Swing(air, "launcher");
		c.Check(air.GetContextHint().Contains("Q"), "the airborne hint asks for a stance switch");
		air.SwitchStance();
		c.Check(air.GetContextHint().Contains("whiff"), "the Flow aerial hint warns about reach");
	}

	private static void Reset(Checker c)
	{
		var model = new CombatModel();
		Swing(model, "basic");
		model.TryDash();
		model.SwitchStance();
		model.BeginEnemyAttack(AttackKind.Counterable, new Vector3(-2f, 0f, 0f));
		Act(model, "grab");
		model.Focus = 3;
		foreach (var action in CombatModel.ActionOrder)
		{
			model.Cooldowns[action] = CombatModel.CooldownDurations[action];
		}

		model.Reset();
		c.Check(model.PlayerHp == CombatModel.MaxPlayerHp && model.DummyHp == CombatModel.MaxDummyHp,
			"reset restores health");
		c.Check(model.Focus == 0 && model.Stance == Stance.Guard, "reset restores Focus and stance");
		c.Check(!model.IsBusy() && !model.HasPendingHit(), "reset clears the committed action");
		c.Check(model.EnemyPhase == "" && model.EnemyKind == -1, "reset clears the dummy attack");
		c.Check(!model.Blocking && !model.IsJumping(), "reset clears the guard and jump state");
		c.Check(!model.Grabbed && !model.KnockedDown && model.TargetControlKind == "",
			"reset clears crowd-control and target control");
		var allClear = true;
		foreach (var action in CombatModel.ActionOrder)
		{
			allClear = allClear && model.CooldownLeft(action) == 0f;
		}

		c.Check(allClear, "reset zeroes every cooldown");
	}
}
