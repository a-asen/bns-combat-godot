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
		BlockDuration(c);
		BlockLockouts(c);
		GuardDropsOnCrowdControl(c);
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
		c.Check(CombatModel.AttackTunings.Count == 12, "one direction rule per player and enemy action");
		c.Check(CombatModel.ActionTimings.Count == 12, "one start-up/active/recovery rule per action");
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
		c.Check(CombatModel.CooldownDurations["block_release"] >= CombatModel.BlockMaxDuration,
			"guard-drop lockouts are at least as long as the block itself");
		c.Check(CombatModel.CooldownDurations["block_expire"] > CombatModel.CooldownDurations["block_hit"],
			"a spent duration is the longest guard-drop lockout");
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
		c.Check(!model.SetBlocking(true), "block cannot be raised during the commitment");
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
		var model = new CombatModel();
		c.Check(model.SetBlocking(true), "the guard raises when ready");
		var blocked = model.ResolveIncoming(AttackKind.Blockable, true, true);
		c.Check(blocked.Event == "blocked" && model.PlayerHp == CombatModel.MaxPlayerHp,
			"a facing Guard block stops a blockable hit");
		c.Check(!model.Blocking, "a blocked hit drops the guard");
		c.Check(model.CooldownLeft("block_hit") > 0f, "a blocked hit starts the impact lockout");
		c.Check(!model.BlockReleased, "a blocked hit requires a fresh RMB release");
		c.Check(!model.SetBlocking(true), "holding RMB cannot re-raise after a blocked hit");

		var exposed = new CombatModel();
		exposed.SetBlocking(true);
		c.Check(exposed.ResolveIncoming(AttackKind.Blockable, true, false).Event == "hit",
			"blocking fails outside the 120 degree cone");
		c.Check(!CombatModel.IsInBlockCone(Forward, Side), "a side attack bypasses the block cone");
		c.Check(!CombatModel.IsInBlockCone(Forward, Back), "a back attack bypasses the block cone");
		c.Check(CombatModel.IsInBlockCone(Forward, new Vector3(1.6f, 0f, 0.6f)),
			"an angled attack inside the cone is blockable");

		var flow = new CombatModel();
		flow.SwitchStance();
		c.Check(!flow.SetBlocking(true), "Flow stance cannot hold a block");
	}

	private static void BlockDuration(Checker c)
	{
		var model = new CombatModel();
		c.Check(model.SetBlocking(true), "block raises with a duration meter");
		c.Check(model.BlockRatio() == 1f, "the meter starts full");
		model.Tick(CombatModel.BlockMaxDuration * 0.5f);
		c.Check(model.Blocking && model.BlockRatio() <= 0.55f, "the meter drains while block is held");
		model.Tick(CombatModel.BlockMaxDuration);
		c.Check(!model.Blocking && model.LastEvent == "block_expired", "holding past the duration breaks the guard");
		c.Check(model.BlockRatio() == 0f, "the spent meter reads empty");
		c.Check(model.CooldownLeft("block_expire") > 0f, "expiry starts its own cooldown");
		c.Check(!model.SetBlocking(true), "holding RMB cannot re-raise a spent block");
		model.SetBlocking(false);
		c.Check(!model.SetBlocking(true), "a release alone does not skip the expiry cooldown");
		model.Tick(CombatModel.CooldownDurations["block_expire"] + 0.01f);
		c.Check(model.SetBlocking(true), "block returns after the expiry cooldown and a real release");
		c.Check(model.BlockRatio() == 1f, "a fresh block refills the meter");
	}

	private static void BlockLockouts(Checker c)
	{
		var guardCancel = new CombatModel();
		guardCancel.SetBlocking(true);
		guardCancel.Tick(0.5f);
		var started = Act(guardCancel, "basic");
		c.Check(started.Ok && !guardCancel.Blocking, "committing an attack out of guard drops the guard");
		c.Check(guardCancel.CooldownLeft("block_cancel") > 0f, "a guard-cancel starts the shared re-block cooldown");
		c.Check(!guardCancel.BlockReleased, "a guard-cancel also requires a real RMB release");
		for (var i = 0; i < 400; i++)
		{
			guardCancel.SetBlocking(true);
			guardCancel.Tick(0.01f);
		}

		c.Check(!guardCancel.Blocking, "holding RMB through a guard-cancel cannot refresh the block");
		guardCancel.SetBlocking(false);
		guardCancel.Tick(CombatModel.CooldownDurations["block_cancel"] + 0.01f);
		c.Check(guardCancel.SetBlocking(true), "the guard returns after a release and the cancel lockout");

		var tap = new CombatModel();
		tap.SetBlocking(true);
		tap.Tick(1f);
		tap.SetBlocking(false);
		tap.SetBlocking(true);
		c.Check(!tap.Blocking && tap.BlockRatio() == 0f, "an instant release and repress cannot refresh the meter");

		var stanceTap = new CombatModel();
		stanceTap.SetBlocking(true);
		stanceTap.Tick(1f);
		stanceTap.SwitchStance();
		c.Check(!stanceTap.Blocking && stanceTap.CooldownLeft("block_cancel") > 0f,
			"switching stance out of guard is a guard drop, not a free refresh");
		stanceTap.Tick(CombatModel.CooldownDurations["stance_switch"] + 0.01f);
		stanceTap.SwitchStance();
		c.Check(!stanceTap.SetBlocking(true), "stance dancing cannot re-raise the guard inside the lockout");

		var duty = new CombatModel();
		var blockedTime = 0f;
		var elapsed = 0f;
		for (var i = 0; i < 2000; i++)
		{
			duty.SetBlocking(true);
			duty.Tick(0.01f);
			elapsed += 0.01f;
			if (duty.Blocking)
			{
				blockedTime += 0.01f;
			}

			if (duty.Blocking && duty.BlockTimeLeft < 0.15f)
			{
				duty.SetBlocking(false);
			}
		}

		c.Check(blockedTime / elapsed <= 0.55f, "tapping RMB cannot hold the guard for most of the fight");
	}

	private static void GuardDropsOnCrowdControl(Checker c)
	{
		// A slam that breaks an active guard must use the shared guard-drop path.
		var slam = new CombatModel();
		c.Check(slam.SetBlocking(true) && slam.BlockRatio() == 1f, "the guard is up before the slam");
		var knockdown = slam.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(knockdown.Event == "knockdown" && slam.KnockedDown, "the slam knocks the player down");
		c.Check(!slam.Blocking && slam.BlockRatio() == 0f, "the slam drops the guard");
		c.Check(slam.CooldownLeft("block_cancel") > 0f, "the slam starts the shared re-block cooldown");
		c.Check(!slam.BlockReleased, "the slam requires a real RMB release");
		slam.Tick(CombatModel.KnockdownDuration + 0.01f);
		c.Check(!slam.KnockedDown, "knockdown auto-recovers");
		c.Check(!slam.SetBlocking(true), "holding RMB cannot re-block straight out of a slam");
		slam.SetBlocking(false);
		c.Check(!slam.SetBlocking(true), "a release alone does not skip the slam lockout");
		slam.Tick(CombatModel.CooldownDurations["block_cancel"] + 0.01f);
		c.Check(slam.SetBlocking(true), "the guard returns once the slam lockout and release are done");

		var grab = new CombatModel();
		c.Check(grab.SetBlocking(true) && grab.Blocking, "the guard is up before the grab");
		var grabbed = grab.ResolveIncoming(AttackKind.Grab, true, true);
		c.Check(grabbed.Event == "grabbed" && grab.Grabbed, "the grab applies its control state");
		c.Check(!grab.Blocking && grab.BlockRatio() == 0f, "the grab drops the guard");
		c.Check(grab.CooldownLeft("block_cancel") > 0f, "the grab starts the shared re-block cooldown");
		c.Check(!grab.BlockReleased, "the grab requires a real RMB release");
		grab.Tick(CombatModel.GrabEscapeDelay + 0.01f);
		c.Check(grab.TryContext(Vector3.Right).Event == "grab_escape", "the grab can still be escaped");
		c.Check(!grab.SetBlocking(true), "holding RMB cannot re-block straight out of a grab");
		grab.SetBlocking(false);
		c.Check(!grab.SetBlocking(true), "a release alone does not skip the grab lockout");
		grab.Tick(CombatModel.CooldownDurations["block_cancel"] + 0.01f);
		c.Check(grab.SetBlocking(true), "the guard returns after the grab lockout and a release");

		var unguarded = new CombatModel();
		unguarded.ResolveIncoming(AttackKind.Unblockable, true, true);
		c.Check(unguarded.CooldownLeft("block_cancel") == 0f,
			"crowd control without an active guard starts no block cooldown");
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
		blocked.SetBlocking(true);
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
		c.Check(new CombatModel().BlockStatus() == "Block ready", "the HUD reports a ready guard");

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
		c.Check(model.BlockRatio() == 0f && model.BlockReleased, "reset clears the guard state");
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
