using System.Collections.Generic;
using Godot;

namespace BnsCombat3D;

public enum Stance
{
	Guard,
	Flow,
}

public enum AttackKind
{
	Blockable = 0,
	Counterable = 1,
	Unblockable = 2,
	Grab = 3,
}

/// <summary>One range/cone rule. ConeDegrees is a half-angle; 180 means direction-free.</summary>
public readonly struct AttackTuning
{
	public readonly float Range;
	public readonly float ConeDegrees;

	public AttackTuning(float range, float coneDegrees)
	{
		Range = range;
		ConeDegrees = coneDegrees;
	}
}

/// <summary>Start-up / active / recovery in seconds plus the movement scale while committed.</summary>
public readonly struct ActionTiming
{
	public readonly float Startup;
	public readonly float Active;
	public readonly float Recovery;
	public readonly float MoveScale;

	public ActionTiming(float startup, float active, float recovery, float moveScale)
	{
		Startup = startup;
		Active = active;
		Recovery = recovery;
		MoveScale = moveScale;
	}

	public float Total => Startup + Active + Recovery;
}

/// <summary>Small result object every combat call returns.</summary>
public sealed class CombatResult
{
	public bool Ok;
	public string Event = "";
	public string Action = "";
	public string MissReason = "";
	public float Remaining;
	public int Damage;
	public bool StanceCombo;
	public bool DummyDefeated;
	public bool TargetKnockdown;
	public bool Blocked;
	public int Side;
	public bool SweepKnockdown;

	public override string ToString() =>
		$"{Event} ok={Ok} action={Action} dmg={Damage} remaining={Remaining:0.00}";
}

/// <summary>
/// Rules-only combat model for the 3D slice. No nodes, no rendering: the scene
/// feeds it world positions and the model decides what happened.
///
/// All distances are metres and all directions are unit vectors on the XZ plane;
/// vertical offset is ignored for range and cones (documented simplification).
/// </summary>
public sealed class CombatModel
{
	public const int MaxFocus = 3;
	public const int MaxPlayerHp = 5;
	public const int MaxDummyHp = 8;

	public const float ComboWindowDuration = 2.5f;
	public const float KnockdownEscapeDelay = 0.35f;
	public const float KnockdownDuration = 2.0f;
	public const float BlockFacingDot = 0.5f; // 120 degree frontal cone
	// Guard is a timed cycle: exactly 1.0 s of active guard, then 3.0 s of
	// downtime. Another combat action also ends the active window and starts the
	// same downtime. Hits, blocked hits and crowd control never touch it.
	public const float BlockActiveDuration = 1.0f;
	public const float BlockDowntimeDuration = 3.0f;

	public const float JumpDuration = 0.55f;
	public const float DoubleTapWindow = 0.30f;

	// Key 3 sweep: placeholder tuning, deliberately slow and low damage.
	public const float SweepDamage = 1f;
	public const float SweepControlDuration = 1.2f;

	public enum JabSide
	{
		Left = 0,
		Right = 1,
	}

	public const float DodgeDuration = 0.35f;
	public const float DashDuration = 0.18f;
	public const float GrabHoldDuration = 1.4f;
	public const float GrabEscapeDelay = 0.4f;
	public const float GrabbedDuration = 1.8f;
	public const float AerialWindowDuration = 1.4f;
	public const float TargetControlDuration = 2.0f;
	public const float RecoveryMoveScale = 0.6f;
	public const float CounterWindowDuration = 0.45f;

	public const string PhaseStartup = "startup";
	public const string PhaseActive = "active";
	public const string PhaseRecovery = "recovery";

	// Placeholder 3D tuning. Ranges are the 2D prototype's pixel values scaled to
	// metres (0.02 per pixel, rounded); cones and timings are unchanged.
	public static readonly IReadOnlyDictionary<string, AttackTuning> AttackTunings =
		new Dictionary<string, AttackTuning>
		{
			["basic_attack"] = new(2.0f, 65f),
			["sweep"] = new(2.2f, 70f),
			["spender"] = new(2.0f, 55f),
			["grab"] = new(2.2f, 50f),
			["throw"] = new(3.4f, 90f),
			["launcher"] = new(2.0f, 50f),
			["aerial"] = new(2.6f, 180f),
			["riposte"] = new(2.2f, 70f),
			["finisher"] = new(2.2f, 65f),
			["enemy_blockable"] = new(2.4f, 55f),
			["enemy_counterable"] = new(2.4f, 45f),
			["enemy_unblockable"] = new(2.9f, 60f),
			["enemy_grab"] = new(2.5f, 40f),
		};

	public static readonly IReadOnlyDictionary<string, ActionTiming> ActionTimings =
		new Dictionary<string, ActionTiming>
		{
			["basic_attack"] = new(0.10f, 0.10f, 0.20f, 0.0f),
			["sweep"] = new(0.18f, 0.12f, 0.30f, 0.0f),
			["spender"] = new(0.14f, 0.12f, 0.26f, 0.0f),
			["grab"] = new(0.10f, 0.08f, 0.16f, 0.15f),
			["throw"] = new(0.12f, 0.10f, 0.24f, 0.0f),
			["launcher"] = new(0.12f, 0.12f, 0.22f, 0.0f),
			["aerial"] = new(0.08f, 0.10f, 0.20f, 0.2f),
			["riposte"] = new(0.08f, 0.10f, 0.18f, 0.0f),
			["finisher"] = new(0.12f, 0.12f, 0.24f, 0.0f),
			["enemy_blockable"] = new(0.9f, 0.12f, 0.9f, 0.0f),
			["enemy_counterable"] = new(1.0f, 0.12f, 0.9f, 0.0f),
			["enemy_unblockable"] = new(1.1f, 0.14f, 1.0f, 0.0f),
			["enemy_grab"] = new(1.0f, 0.12f, 0.9f, 0.0f),
		};

	public static readonly IReadOnlyDictionary<string, float> CooldownDurations =
		new Dictionary<string, float>
		{
			["basic_attack"] = 0.55f,
			["sweep"] = 4.0f,
			["spender"] = 1.2f,
			["stance_switch"] = 0.4f,
			["dodge"] = 0.9f,
			["dash"] = 1.2f,
			["jump"] = 1.4f,
			["block_downtime"] = BlockDowntimeDuration,
			["riposte"] = 1.0f,
			["finisher"] = 1.5f,
			["knockdown_escape"] = 4.0f,
			["grab_escape"] = 4.0f,
			["grab"] = 2.5f,
			["throw"] = 2.0f,
			["launcher"] = 3.0f,
			["aerial"] = 2.0f,
		};

	public static readonly IReadOnlyDictionary<string, string> CooldownLabels =
		new Dictionary<string, string>
		{
			["basic_attack"] = "LMB/RMB jab",
			["sweep"] = "3 sweep",
			["spender"] = "2 Focus burst",
			["stance_switch"] = "Q stance",
			["dodge"] = "Dodge (double tap)",
			["dash"] = "Shift dash",
			["jump"] = "Space jump",
			["block_downtime"] = "1 block downtime",
			["riposte"] = "E riposte",
			["finisher"] = "E finisher",
			["knockdown_escape"] = "E KD escape",
			["grab_escape"] = "E grab escape",
			["grab"] = "F grab",
			["throw"] = "F throw",
			["launcher"] = "C launcher",
			["aerial"] = "C aerial",
		};

	/// <summary>Stable HUD order for the cooldown panel.</summary>
	public static readonly string[] ActionOrder =
	{
		"basic_attack", "sweep", "spender", "block_downtime", "stance_switch", "dodge", "dash", "jump",
		"riposte", "finisher", "knockdown_escape", "grab_escape",
		"grab", "throw", "launcher", "aerial",
	};

	public Stance Stance = Stance.Guard;
	public int Focus;
	public int PlayerHp = MaxPlayerHp;
	public int DummyHp = MaxDummyHp;

	public bool Blocking;
	public float BlockTimeLeft;

	public float DodgeTimeLeft;
	public float DashTimeLeft;
	public float JumpTimeLeft;
	public float CounterWindowLeft;
	public float ComboWindowLeft;

	public bool KnockedDown;
	public float KnockdownElapsed;
	public float KnockdownTimeLeft;

	public bool Grabbed;
	public float GrabbedElapsed;
	public float GrabbedTimeLeft;

	public float GrabWindowLeft;
	public float AerialWindowLeft;
	public bool TargetAirborne;
	public float TargetControlLeft;
	public string TargetControlKind = "";

	public JabSide CommitSide = JabSide.Left;
	public string CommitAction = "";
	public string CommitPhase = "";
	public float CommitTimeLeft;
	public float CommitElapsed;
	public float CommitTotal;
	public Vector3 CommitDirection = Vector3.Right;
	public bool HitPending;

	public int EnemyKind = -1;
	public string EnemyPhase = "";
	public float EnemyTimeLeft;
	public Vector3 EnemyDirection = Vector3.Right;
	public bool EnemyHitPending;
	public bool CounterWindowOpened;

	public readonly Dictionary<string, float> Cooldowns = new();
	public string LastEvent = "";
	public int EventSerial;

	public CombatModel()
	{
		ClearCooldowns();
	}

	public static AttackTuning Tuning(string action) =>
		AttackTunings.TryGetValue(action, out var tuning) ? tuning : new AttackTuning(0f, 0f);

	public static ActionTiming Timing(string action) =>
		ActionTimings.TryGetValue(action, out var timing) ? timing : new ActionTiming(0f, 0f, 0f, 1f);

	public static string EnemyActionKey(int kind) => kind switch
	{
		(int)AttackKind.Counterable => "enemy_counterable",
		(int)AttackKind.Unblockable => "enemy_unblockable",
		(int)AttackKind.Grab => "enemy_grab",
		_ => "enemy_blockable",
	};

	public static bool InAttackRange(string action, float distance) => distance <= Tuning(action).Range;

	public static bool InAttackCone(string action, Vector3 forward, Vector3 toTarget)
	{
		var cone = Tuning(action).ConeDegrees;
		if (cone >= 180f)
		{
			return true;
		}

		var flatForward = CombatArena.Flat(forward);
		var flatTarget = CombatArena.Flat(toTarget);
		if (flatForward.LengthSquared() < 0.000001f || flatTarget.LengthSquared() < 0.000001f)
		{
			return false;
		}

		return flatForward.Normalized().Dot(flatTarget.Normalized()) >= Mathf.Cos(Mathf.DegToRad(cone));
	}

	public static bool HitsTarget(string action, Vector3 forward, Vector3 toTarget) =>
		InAttackRange(action, CombatArena.FlatLength(toTarget)) && InAttackCone(action, forward, toTarget);

	public static bool IsInBlockCone(Vector3 facing, Vector3 attackerDirection)
	{
		var flatFacing = CombatArena.Flat(facing);
		var flatAttacker = CombatArena.Flat(attackerDirection);
		if (flatFacing.LengthSquared() < 0.000001f || flatAttacker.LengthSquared() < 0.000001f)
		{
			return false;
		}

		return flatFacing.Normalized().Dot(flatAttacker.Normalized()) >= BlockFacingDot;
	}

	public AttackTuning EnemyTuning() => Tuning(EnemyActionKey(System.Math.Max(EnemyKind, 0)));

	public string StanceName() => Stance == Stance.Guard ? "Guard" : "Flow";

	public bool IsDodging() => DodgeTimeLeft > 0f;

	public bool IsDashing() => DashTimeLeft > 0f;

	public bool CanAct() => PlayerHp > 0 && DummyHp > 0 && !KnockedDown && !Grabbed;

	public bool IsCommitted() => CommitPhase == PhaseStartup || CommitPhase == PhaseActive;

	public bool IsBusy() => CommitPhase.Length > 0;

	public bool HasPendingHit() => HitPending;

	public bool HasEnemyHit() => EnemyHitPending;

	public float CooldownLeft(string action) => Cooldowns.TryGetValue(action, out var left) ? left : 0f;

	public bool IsActionReady(string action) => CooldownLeft(action) <= 0f;

	public float MoveScale()
	{
		if (KnockedDown || Grabbed)
		{
			return 0f;
		}

		if (IsCommitted())
		{
			return Timing(CommitAction).MoveScale;
		}

		return CommitPhase == PhaseRecovery ? RecoveryMoveScale : 1f;
	}

	public float CommitProgress() =>
		CommitTotal <= 0f ? 0f : Mathf.Clamp(CommitElapsed / CommitTotal, 0f, 1f);

	public float CommitPhaseRatio()
	{
		if (CommitAction.Length == 0)
		{
			return 0f;
		}

		var duration = CommitPhase switch
		{
			PhaseStartup => Timing(CommitAction).Startup,
			PhaseActive => Timing(CommitAction).Active,
			PhaseRecovery => Timing(CommitAction).Recovery,
			_ => 0f,
		};

		return duration <= 0f ? 0f : Mathf.Clamp(1f - (CommitTimeLeft / duration), 0f, 1f);
	}

	public void ClearCooldowns()
	{
		Cooldowns.Clear();
		foreach (var action in CooldownDurations.Keys)
		{
			Cooldowns[action] = 0f;
		}
	}

	public void Reset()
	{
		Stance = Stance.Guard;
		Focus = 0;
		PlayerHp = MaxPlayerHp;
		DummyHp = MaxDummyHp;
		Blocking = false;
		BlockTimeLeft = 0f;
		CommitSide = JabSide.Left;
		DodgeTimeLeft = 0f;
		DashTimeLeft = 0f;
		JumpTimeLeft = 0f;
		CounterWindowLeft = 0f;
		ComboWindowLeft = 0f;
		KnockedDown = false;
		KnockdownElapsed = 0f;
		KnockdownTimeLeft = 0f;
		Grabbed = false;
		GrabbedElapsed = 0f;
		GrabbedTimeLeft = 0f;
		GrabWindowLeft = 0f;
		AerialWindowLeft = 0f;
		TargetAirborne = false;
		TargetControlLeft = 0f;
		TargetControlKind = "";
		CancelCommit();
		CancelEnemyAttack();
		ClearCooldowns();
		EventSerial = 0;
		Result(true, "reset");
	}

	public void Tick(float delta)
	{
		foreach (var action in Cooldowns.Keys)
		{
			Cooldowns[action] = Mathf.Max(0f, Cooldowns[action] - delta);
		}

		if (Blocking)
		{
			BlockTimeLeft = Mathf.Max(0f, BlockTimeLeft - delta);
			if (BlockTimeLeft <= 0f)
			{
				DropGuard("guard_expired");
			}
		}

		DodgeTimeLeft = Mathf.Max(0f, DodgeTimeLeft - delta);
		DashTimeLeft = Mathf.Max(0f, DashTimeLeft - delta);
		JumpTimeLeft = Mathf.Max(0f, JumpTimeLeft - delta);
		CounterWindowLeft = Mathf.Max(0f, CounterWindowLeft - delta);
		ComboWindowLeft = Mathf.Max(0f, ComboWindowLeft - delta);

		if (GrabWindowLeft > 0f)
		{
			GrabWindowLeft = Mathf.Max(0f, GrabWindowLeft - delta);
			if (GrabWindowLeft <= 0f && TargetControlKind == "held")
			{
				TargetControlLeft = 0f;
				TargetControlKind = "";
				Result(true, "grab_released");
			}
		}

		if (AerialWindowLeft > 0f)
		{
			AerialWindowLeft = Mathf.Max(0f, AerialWindowLeft - delta);
			if (AerialWindowLeft <= 0f && TargetAirborne)
			{
				TargetAirborne = false;
				TargetControlLeft = 0f;
				TargetControlKind = "";
				Result(true, "target_landed");
			}
		}

		if (TargetControlLeft > 0f && TargetControlKind != "held")
		{
			TargetControlLeft = Mathf.Max(0f, TargetControlLeft - delta);
			if (TargetControlLeft <= 0f)
			{
				TargetControlKind = "";
			}
		}

		if (Grabbed)
		{
			GrabbedElapsed += delta;
			GrabbedTimeLeft = Mathf.Max(0f, GrabbedTimeLeft - delta);
			if (GrabbedTimeLeft <= 0f)
			{
				ReleaseGrab("grab_auto_recover");
			}
		}

		if (KnockedDown)
		{
			KnockdownElapsed += delta;
			KnockdownTimeLeft = Mathf.Max(0f, KnockdownTimeLeft - delta);
			if (KnockdownTimeLeft <= 0f)
			{
				RecoverFromKnockdown("auto_recover");
			}
		}

		TickCommit(delta);
		TickEnemy(delta);
	}

	// --- timed 1 s active / 3 s downtime guard ------------------------------

	/// <summary>
	/// Key 1. Raises the guard in Guard stance when the other gates and the
	/// downtime allow it. Pressing while the guard is active is a no-op; releasing
	/// the key does nothing at all.
	/// </summary>
	public bool TryRaiseGuard()
	{
		if (Blocking || !CanAct() || Stance != Stance.Guard || IsCommitted()
			|| !IsActionReady("block_downtime"))
		{
			return false;
		}

		Blocking = true;
		BlockTimeLeft = BlockActiveDuration;
		Result(true, "guard_raised");
		return true;
	}

	/// <summary>The active guard window as a 0..1 ratio, for the HUD.</summary>
	public float BlockActiveRatio() =>
		Blocking ? Mathf.Clamp(BlockTimeLeft / BlockActiveDuration, 0f, 1f) : 0f;

	/// <summary>Remaining guard downtime, or 0 when the guard is ready.</summary>
	public float BlockDowntimeLeft() => CooldownLeft("block_downtime");

	/// <summary>
	/// Ends the active guard window and starts the 3 s downtime. Called by the
	/// 1 s expiry and by every combat-action input, before its own gates, so a
	/// failed action still costs the guard.
	/// </summary>
	public void LowerGuard()
	{
		if (!Blocking)
		{
			return;
		}

		DropGuard("guard_lowered");
	}

	private void DropGuard(string eventName)
	{
		Blocking = false;
		BlockTimeLeft = 0f;
		StartCooldown("block_downtime");
		Result(true, eventName);
	}

	// --- stance and windows -------------------------------------------------

	public CombatResult SwitchStance()
	{
		LowerGuard();
		var gate = ActionGate();
		if (gate != null)
		{
			return gate;
		}

		if (!IsActionReady("stance_switch"))
		{
			return CooldownFailure("stance_switch");
		}

		Stance = Stance == Stance.Guard ? Stance.Flow : Stance.Guard;
		StartCooldown("stance_switch");
		if (ComboWindowLeft > 0f && Stance == Stance.Flow)
		{
			return Result(true, "stance_combo_ready");
		}

		return Result(true, "stance_switched");
	}

	public void OpenCounterWindow(float duration = CounterWindowDuration)
	{
		if (CanAct())
		{
			CounterWindowLeft = Mathf.Max(CounterWindowLeft, duration);
		}
	}

	// --- player actions -----------------------------------------------------

	public CombatResult TryDodge()
	{
		LowerGuard();
		if (!CanAct())
		{
			return Result(false, "unavailable");
		}

		if (IsCommitted())
		{
			return Result(false, "committed", CommitAction);
		}

		if (!IsActionReady("dodge"))
		{
			return CooldownFailure("dodge");
		}

		CancelCommit();
		DodgeTimeLeft = DodgeDuration;
		StartCooldown("dodge");
		return Result(true, "dodge");
	}

	public CombatResult TryJump()
	{
		LowerGuard();
		if (!CanAct() || IsCommitted())
		{
			return Result(false, "unavailable");
		}

		if (!IsActionReady("jump"))
		{
			return CooldownFailure("jump");
		}

		JumpTimeLeft = JumpDuration;
		StartCooldown("jump");
		return Result(true, "jump");
	}

	public bool IsJumping() => JumpTimeLeft > 0f;

	public float JumpProgress() =>
		JumpTimeLeft <= 0f ? 0f : Mathf.Clamp(1f - (JumpTimeLeft / JumpDuration), 0f, 1f);

	public CombatResult TryDash()
	{
		LowerGuard();
		if (!CanAct() || IsDodging())
		{
			return Result(false, "unavailable");
		}

		if (IsCommitted())
		{
			return Result(false, "committed", CommitAction);
		}

		if (!IsActionReady("dash"))
		{
			return CooldownFailure("dash");
		}

		CancelCommit();
		DashTimeLeft = DashDuration;
		StartCooldown("dash");
		return Result(true, "dash");
	}

	// Availability never depends on having a target: any allowed swing commits
	// and simply whiffs when the active window resolves with nothing in range.
	/// <summary>
	/// LMB = left jab, RMB = right jab. Both share the one basic-attack cooldown
	/// and the same tuning, timing, whiff and Focus rules; only the side differs.
	/// </summary>
	public CombatResult TryBasicAttack(Vector3 forward, JabSide side = JabSide.Left)
	{
		LowerGuard();
		var gate = ActionGate();
		if (gate != null)
		{
			return gate;
		}

		if (!IsActionReady("basic_attack"))
		{
			return CooldownFailure("basic_attack");
		}

		CommitSide = side;
		BeginCommit("basic_attack", forward);
		StartCooldown("basic_attack");
		var result = Result(true, "basic_attack_started", "basic_attack");
		result.Side = (int)side;
		return result;
	}

	/// <summary>Key 3: a committed low sweep that knocks the target down briefly.</summary>
	public CombatResult TrySweep(Vector3 forward)
	{
		LowerGuard();
		var gate = ActionGate();
		if (gate != null)
		{
			return gate;
		}

		if (!IsActionReady("sweep"))
		{
			return CooldownFailure("sweep");
		}

		BeginCommit("sweep", forward);
		StartCooldown("sweep");
		return Result(true, "sweep_started", "sweep");
	}

	public CombatResult TrySpender(Vector3 forward)
	{
		LowerGuard();
		var gate = ActionGate();
		if (gate != null)
		{
			return gate;
		}

		if (!IsActionReady("spender"))
		{
			return CooldownFailure("spender");
		}

		if (Stance != Stance.Flow)
		{
			return Result(false, "requires_flow");
		}

		if (Focus < 2)
		{
			return Result(false, "not_enough_focus");
		}

		Focus -= 2;
		BeginCommit("spender", forward);
		StartCooldown("spender");
		return Result(true, "spender_started", "spender");
	}

	/// <summary>F is contextual: a fresh press grabs, a press inside the hold window throws.</summary>
	public CombatResult TryGrab(Vector3 forward)
	{
		LowerGuard();
		var gate = ActionGate();
		if (gate != null)
		{
			return gate;
		}

		if (Stance != Stance.Flow)
		{
			return Result(false, "requires_flow");
		}

		if (GrabWindowLeft > 0f)
		{
			if (!IsActionReady("throw"))
			{
				return CooldownFailure("throw");
			}

			BeginCommit("throw", forward);
			StartCooldown("throw");
			return Result(true, "throw_started", "throw");
		}

		if (!IsActionReady("grab"))
		{
			return CooldownFailure("grab");
		}

		BeginCommit("grab", forward);
		StartCooldown("grab");
		return Result(true, "grab_started", "grab");
	}

	/// <summary>C is contextual: Guard launches, Flow finishes an already airborne target.</summary>
	public CombatResult TryLauncher(Vector3 forward)
	{
		LowerGuard();
		var gate = ActionGate();
		if (gate != null)
		{
			return gate;
		}

		if (TargetAirborne)
		{
			if (Stance != Stance.Flow)
			{
				return Result(false, "requires_flow");
			}

			if (!IsActionReady("aerial"))
			{
				return CooldownFailure("aerial");
			}

			BeginCommit("aerial", forward);
			StartCooldown("aerial");
			return Result(true, "aerial_started", "aerial");
		}

		if (Stance != Stance.Guard)
		{
			return Result(false, "requires_guard");
		}

		if (!IsActionReady("launcher"))
		{
			return CooldownFailure("launcher");
		}

		BeginCommit("launcher", forward);
		StartCooldown("launcher");
		return Result(true, "launcher_started", "launcher");
	}

	public CombatResult TryContext(Vector3 forward)
	{
		LowerGuard();
		if (PlayerHp <= 0 || DummyHp <= 0)
		{
			return Result(false, "unavailable");
		}

		if (Grabbed)
		{
			if (GrabbedElapsed < GrabEscapeDelay)
			{
				return Result(false, "escape_not_ready");
			}

			if (!IsActionReady("grab_escape"))
			{
				return CooldownFailure("grab_escape");
			}

			StartCooldown("grab_escape");
			ReleaseGrab("grab_escape");
			return Result(true, "grab_escape");
		}

		if (KnockedDown)
		{
			if (KnockdownElapsed < KnockdownEscapeDelay)
			{
				return Result(false, "escape_not_ready");
			}

			if (!IsActionReady("knockdown_escape"))
			{
				return CooldownFailure("knockdown_escape");
			}

			StartCooldown("knockdown_escape");
			RecoverFromKnockdown("escape");
			return Result(true, "escape");
		}

		if (IsCommitted())
		{
			return Result(false, "committed", CommitAction);
		}

		if (CounterWindowLeft > 0f)
		{
			if (!IsActionReady("riposte"))
			{
				return CooldownFailure("riposte");
			}

			BeginCommit("riposte", forward);
			StartCooldown("riposte");
			return Result(true, "riposte_started", "riposte");
		}

		if (ComboWindowLeft > 0f)
		{
			if (!IsActionReady("finisher"))
			{
				return CooldownFailure("finisher");
			}

			BeginCommit("finisher", forward);
			StartCooldown("finisher");
			return Result(true, "finisher_started", "finisher");
		}

		return Result(false, "no_context_action");
	}

	// --- resolution ---------------------------------------------------------

	public CombatResult ResolveAttack(Vector3 toTarget)
	{
		if (!HitPending)
		{
			return Result(false, "no_pending_hit");
		}

		HitPending = false;
		string action = CommitAction;

		// The throw is the one follow-up that needs a live hold; if it lapsed
		// during start-up the motion still finishes and whiffs cleanly.
		if (action == "throw" && GrabWindowLeft <= 0f)
		{
			return Miss(action, "hold_lapsed");
		}

		if (!HitsTarget(action, CommitDirection, toTarget))
		{
			return Miss(action, "geometry");
		}

		CombatResult result = action switch
		{
			"basic_attack" => BasicHit(),
			"sweep" => SweepHit(),
			"spender" => SpenderHit(),
			"riposte" => RiposteHit(),
			"finisher" => FinisherHit(),
			"grab" => GrabHit(),
			"throw" => ThrowTarget(),
			"launcher" => LauncherHit(),
			"aerial" => AerialFollowUp(),
			_ => Result(false, "unknown_action"),
		};

		if (DummyHp <= 0)
		{
			CancelEnemyAttack();
		}

		return result;
	}

	// --- enemy attack commitment -------------------------------------------

	public void BeginEnemyAttack(AttackKind kind, Vector3 toPlayer)
	{
		if (PlayerHp <= 0 || DummyHp <= 0)
		{
			return;
		}

		EnemyKind = (int)kind;
		EnemyDirection = CombatArena.Flat(toPlayer).LengthSquared() > 0.000001f
			? CombatArena.Flat(toPlayer).Normalized()
			: Vector3.Forward;
		EnemyPhase = PhaseStartup;
		EnemyTimeLeft = Timing(EnemyActionKey(EnemyKind)).Startup;
		EnemyHitPending = false;
		CounterWindowOpened = false;
	}

	public void CancelEnemyAttack()
	{
		EnemyKind = -1;
		EnemyPhase = "";
		EnemyTimeLeft = 0f;
		EnemyHitPending = false;
		CounterWindowOpened = false;
	}

	/// <summary>The attack keeps the direction it locked when the telegraph started.</summary>
	public CombatResult ResolveEnemyAttack(Vector3 toPlayer, bool blockFacing)
	{
		if (!EnemyHitPending)
		{
			return Result(false, "no_enemy_hit");
		}

		EnemyHitPending = false;
		string action = EnemyActionKey(EnemyKind);
		if (!HitsTarget(action, EnemyDirection, toPlayer))
		{
			return Result(true, "avoided");
		}

		return ResolveIncoming((AttackKind)EnemyKind, true, blockFacing);
	}

	/// <summary>Effect resolution for one incoming attack that already passed its geometry check.</summary>
	public CombatResult ResolveIncoming(AttackKind kind, bool inRange, bool facing)
	{
		if (PlayerHp <= 0 || DummyHp <= 0)
		{
			return Result(false, "unavailable");
		}

		if (!inRange || IsDodging())
		{
			return Result(true, "avoided");
		}

		// Airborne beats the red unblockable attack completely: no damage, no
		// knockdown. Yellow, cyan and purple keep their normal rules.
		if (kind == AttackKind.Unblockable && IsJumping())
		{
			return Result(true, "avoided");
		}

		switch (kind)
		{
			case AttackKind.Blockable:
				if (Stance == Stance.Guard && Blocking && facing)
				{
					// Timed 1 s / 3 s guard: a blocked hit keeps the current active
					// window untouched and only asks the presentation for a
					// crossed-forearm deflection flash.
					var blocked = Result(true, "blocked");
					blocked.Blocked = true;
					return blocked;
				}

				DamagePlayer(1);
				return PlayerHp <= 0 ? Result(true, "defeat", damage: 1) : Result(true, "hit", damage: 1);
			case AttackKind.Counterable:
				CounterWindowLeft = 0f;
				DamagePlayer(1);
				return PlayerHp <= 0 ? Result(true, "defeat", damage: 1) : Result(true, "hit", damage: 1);
			case AttackKind.Unblockable:
				DamagePlayer(1);
				if (PlayerHp <= 0)
				{
					return Result(true, "defeat", damage: 1);
				}

				ApplyKnockdown();
				return Result(true, "knockdown", damage: 1);
			case AttackKind.Grab:
				ApplyGrab();
				return Result(true, "grabbed", damage: 0);
			default:
				return Result(false, "unknown_attack");
		}
	}

	// --- hints --------------------------------------------------------------

	public string GetContextHint()
	{
		if (PlayerHp <= 0)
		{
			return "Defeated - press R to reset";
		}

		if (DummyHp <= 0)
		{
			return "Dummy defeated - press R to reset";
		}

		if (Grabbed)
		{
			if (GrabbedElapsed < GrabEscapeDelay)
			{
				return $"Grabbed - E escape unlocks in {GrabEscapeDelay - GrabbedElapsed:0.0}s";
			}

			return IsActionReady("grab_escape")
				? "E: break free from the grab"
				: $"Grabbed - E grab escape recharging {CooldownLeft("grab_escape"):0.0}s";
		}

		if (KnockedDown)
		{
			if (KnockdownElapsed >= KnockdownEscapeDelay)
			{
				return IsActionReady("knockdown_escape")
					? "E: escape knockdown"
					: $"Knocked down - escape recharging {CooldownLeft("knockdown_escape"):0.0}s";
			}

			return "Knocked down - escape input unlocks shortly";
		}

		if (IsCommitted())
		{
			return $"Committed: {CommitLabel()} - finish the motion";
		}

		if (CommitPhase == PhaseRecovery)
		{
			return $"Recovering from {CommitLabel()}";
		}

		if (GrabWindowLeft > 0f)
		{
			return Stance == Stance.Flow
				? $"F: throw the grabbed target ({CooldownText("throw")}, window {GrabWindowLeft:0.0}s)"
				: $"Holding target - Q to Flow, then F throws (window {GrabWindowLeft:0.0}s)";
		}

		if (TargetAirborne)
		{
			return Stance == Stance.Flow
				? $"C: aerial follow-up {CooldownText("aerial")} (window {AerialWindowLeft:0.0}s, whiffs if out of reach)"
				: $"Q to Flow, then C: aerial follow-up (window {AerialWindowLeft:0.0}s)";
		}

		if (CounterWindowLeft > 0f)
		{
			return $"E: RIPOSTE now ({CooldownText("riposte")}, whiffs if nothing is in reach)";
		}

		if (ComboWindowLeft > 0f)
		{
			return Stance == Stance.Flow
				? $"E: stance-combo finisher ({CooldownText("finisher")})"
				: "E: finisher, or Q to Flow for a stronger combo";
		}

		return Stance == Stance.Guard
			? $"LMB/RMB jab | 1 guard {BlockStatus()} | 3 sweep {CooldownText("sweep")} | C launcher {CooldownText("launcher")}"
			: $"2 burst {CooldownText("spender")} | LMB/RMB jab | F grab {CooldownText("grab")} | 3 sweep {CooldownText("sweep")}";
	}

	public string BlockStatus()
	{
		if (Blocking)
		{
			return $"GUARD {BlockTimeLeft:0.0}s";
		}

		var downtime = BlockDowntimeLeft();
		return downtime > 0f ? $"GUARD DOWN {downtime:0.0}s" : "guard ready";
	}

	/// <summary>Name of the contextual E action right now ("" when none).</summary>
	public string ContextActionName()
	{
		if (PlayerHp <= 0 || DummyHp <= 0)
		{
			return "";
		}

		if (Grabbed)
		{
			return "ESCAPE GRAB";
		}

		if (KnockedDown)
		{
			return "ESCAPE KNOCKDOWN";
		}

		if (IsCommitted())
		{
			return "";
		}

		if (CounterWindowLeft > 0f)
		{
			return "RIPOSTE";
		}

		return ComboWindowLeft > 0f ? "FINISHER" : "";
	}

	/// <summary>True when E must act immediately (riposte or a ready escape).</summary>
	public bool IsContextUrgent()
	{
		switch (ContextActionName())
		{
			case "RIPOSTE":
				return true;
			case "ESCAPE GRAB":
				return GrabbedElapsed >= GrabEscapeDelay;
			case "ESCAPE KNOCKDOWN":
				return KnockdownElapsed >= KnockdownEscapeDelay;
			default:
				return false;
		}
	}

	/// <summary>Large HUD prompt for the contextual E action and its timing.</summary>
	public string ContextPromptText()
	{
		switch (ContextActionName())
		{
			case "RIPOSTE":
				return $"E  RIPOSTE · {CounterWindowLeft:0.0}s window";
			case "FINISHER":
				return $"E  FINISHER · {ComboWindowLeft:0.0}s window";
			case "ESCAPE KNOCKDOWN":
				if (!IsActionReady("knockdown_escape"))
				{
					return $"E  ESCAPE KNOCKDOWN · recharging {CooldownLeft("knockdown_escape"):0.0}s";
				}

				return KnockdownElapsed >= KnockdownEscapeDelay
					? "E  ESCAPE KNOCKDOWN · ready"
					: $"E  ESCAPE KNOCKDOWN · unlocks in {KnockdownEscapeDelay - KnockdownElapsed:0.0}s";
			case "ESCAPE GRAB":
				if (!IsActionReady("grab_escape"))
				{
					return $"E  ESCAPE GRAB · recharging {CooldownLeft("grab_escape"):0.0}s";
				}

				return GrabbedElapsed >= GrabEscapeDelay
					? "E  ESCAPE GRAB · ready"
					: $"E  ESCAPE GRAB · unlocks in {GrabEscapeDelay - GrabbedElapsed:0.0}s";
			default:
				return "E  no context action";
		}
	}

	private string CooldownText(string action)
	{
		var left = CooldownLeft(action);
		return left <= 0f ? "ready" : $"{left:0.0}s";
	}

	private string CommitLabel() => CooldownLabels.TryGetValue(CommitAction, out var label) ? label : CommitAction;

	// --- commitment internals -------------------------------------------------

	private void BeginCommit(string action, Vector3 direction)
	{
		var table = Timing(action);
		CommitAction = action;
		CommitPhase = PhaseStartup;
		CommitTimeLeft = table.Startup;
		CommitTotal = table.Total;
		CommitElapsed = 0f;
		var flat = CombatArena.Flat(direction);
		CommitDirection = flat.LengthSquared() > 0.000001f ? flat.Normalized() : Vector3.Forward;
		HitPending = false;
	}

	private void CancelCommit()
	{
		CommitAction = "";
		CommitPhase = "";
		CommitTimeLeft = 0f;
		CommitElapsed = 0f;
		CommitTotal = 0f;
		HitPending = false;
	}

	private void TickCommit(float delta)
	{
		if (CommitPhase.Length == 0)
		{
			return;
		}

		CommitElapsed += delta;
		CommitTimeLeft -= delta;
		while (CommitTimeLeft <= 0f && CommitPhase.Length > 0)
		{
			var table = Timing(CommitAction);
			switch (CommitPhase)
			{
				case PhaseStartup:
					CommitPhase = PhaseActive;
					HitPending = true;
					CommitTimeLeft += table.Active;
					break;
				case PhaseActive:
					CommitPhase = PhaseRecovery;
					HitPending = false;
					CommitTimeLeft += table.Recovery;
					break;
				default:
					CancelCommit();
					return;
			}
		}
	}

	private void TickEnemy(float delta)
	{
		if (EnemyPhase.Length == 0)
		{
			return;
		}

		EnemyTimeLeft -= delta;
		if (EnemyPhase == PhaseStartup && !CounterWindowOpened && EnemyKind == (int)AttackKind.Counterable
			&& EnemyTimeLeft <= CounterWindowDuration)
		{
			CounterWindowOpened = true;
			OpenCounterWindow(CounterWindowDuration);
		}

		while (EnemyTimeLeft <= 0f && EnemyPhase.Length > 0)
		{
			var table = Timing(EnemyActionKey(EnemyKind));
			switch (EnemyPhase)
			{
				case PhaseStartup:
					EnemyPhase = PhaseActive;
					EnemyHitPending = true;
					EnemyTimeLeft += table.Active;
					break;
				case PhaseActive:
					EnemyPhase = PhaseRecovery;
					EnemyHitPending = false;
					EnemyTimeLeft += table.Recovery;
					break;
				default:
					CancelEnemyAttack();
					return;
			}
		}
	}

	// --- hit handlers ---------------------------------------------------------

	private CombatResult BasicHit()
	{
		DummyHp = Mathf.Max(0, DummyHp - 1);
		Focus = Mathf.Min(MaxFocus, Focus + 1);
		var result = Result(true, "basic_hit", damage: 1);
		result.Side = (int)CommitSide;
		return result;
	}

	/// <summary>
	/// Sweep hit: damage plus a short knockdown window. An existing target-control
	/// window (held, airborne, already knocked down) is never extended or refreshed.
	/// </summary>
	private CombatResult SweepHit()
	{
		DummyHp = Mathf.Max(0, DummyHp - (int)SweepDamage);
		var result = Result(true, "sweep_hit", damage: (int)SweepDamage);
		if (DummyHp <= 0)
		{
			return result;
		}

		if (TargetControlLeft <= 0f)
		{
			// Same path as throw/launcher/aerial: taking control also cancels the
			// dummy's committed attack and its telegraph.
			BeginTargetControl("knockdown", SweepControlDuration);
			result.SweepKnockdown = true;
		}

		return result;
	}

	private CombatResult SpenderHit()
	{
		DummyHp = Mathf.Max(0, DummyHp - 2);
		return Result(true, "spender_hit", damage: 2);
	}

	private CombatResult RiposteHit()
	{
		CounterWindowLeft = 0f;
		ComboWindowLeft = ComboWindowDuration;
		Focus = Mathf.Min(MaxFocus, Focus + 1);
		return Result(true, "riposte");
	}

	private CombatResult FinisherHit()
	{
		int damage = Stance == Stance.Flow ? 3 : 2;
		DummyHp = Mathf.Max(0, DummyHp - damage);
		ComboWindowLeft = 0f;
		var result = Result(true, "finisher", damage: damage);
		result.StanceCombo = Stance == Stance.Flow;
		return result;
	}

	private CombatResult GrabHit()
	{
		GrabWindowLeft = GrabHoldDuration;
		BeginTargetControl("held", GrabHoldDuration);
		return Result(true, "grab");
	}

	private CombatResult ThrowTarget()
	{
		DummyHp = Mathf.Max(0, DummyHp - 2);
		GrabWindowLeft = 0f;
		BeginTargetControl("knockdown", TargetControlDuration);
		var result = Result(true, "throw", damage: 2);
		result.TargetKnockdown = true;
		return result;
	}

	private CombatResult LauncherHit()
	{
		AerialWindowLeft = AerialWindowDuration;
		TargetAirborne = true;
		BeginTargetControl("airborne", AerialWindowDuration);
		return Result(true, "launcher");
	}

	private CombatResult AerialFollowUp()
	{
		DummyHp = Mathf.Max(0, DummyHp - 3);
		AerialWindowLeft = 0f;
		TargetAirborne = false;
		BeginTargetControl("knockdown", TargetControlDuration);
		var result = Result(true, "aerial_hit", damage: 3);
		result.TargetKnockdown = true;
		return result;
	}

	private void BeginTargetControl(string kind, float duration)
	{
		TargetControlKind = kind;
		TargetControlLeft = duration;
		CancelEnemyAttack();
	}

	// --- state helpers --------------------------------------------------------

	private CombatResult ActionGate()
	{
		if (!CanAct())
		{
			return Result(false, "unavailable");
		}

		return IsCommitted() ? Result(false, "committed", CommitAction) : null;
	}

	private void StartCooldown(string action)
	{
		Cooldowns[action] = CooldownDurations.TryGetValue(action, out var duration) ? duration : 0f;
	}

	private CombatResult CooldownFailure(string action) =>
		Result(false, "cooldown", action, remaining: CooldownLeft(action));

	private void DamagePlayer(int amount) => PlayerHp = Mathf.Max(0, PlayerHp - amount);

	private void ApplyKnockdown()
	{
		KnockedDown = true;
		KnockdownElapsed = 0f;
		KnockdownTimeLeft = KnockdownDuration;
		Grabbed = false;
		GrabbedElapsed = 0f;
		GrabbedTimeLeft = 0f;
		JumpTimeLeft = 0f;
		DodgeTimeLeft = 0f;
		DashTimeLeft = 0f;
		CounterWindowLeft = 0f;
		ComboWindowLeft = 0f;
		GrabWindowLeft = 0f;
		AerialWindowLeft = 0f;
		TargetAirborne = false;
		TargetControlLeft = 0f;
		TargetControlKind = "";
		CancelCommit();
	}

	private void RecoverFromKnockdown(string eventName)
	{
		KnockedDown = false;
		KnockdownElapsed = 0f;
		KnockdownTimeLeft = 0f;
		Result(true, eventName);
	}

	private void ApplyGrab()
	{
		Grabbed = true;
		GrabbedElapsed = 0f;
		GrabbedTimeLeft = GrabbedDuration;
		KnockedDown = false;
		KnockdownElapsed = 0f;
		KnockdownTimeLeft = 0f;
		JumpTimeLeft = 0f;
		DodgeTimeLeft = 0f;
		DashTimeLeft = 0f;
		CounterWindowLeft = 0f;
		ComboWindowLeft = 0f;
		GrabWindowLeft = 0f;
		AerialWindowLeft = 0f;
		TargetAirborne = false;
		TargetControlLeft = 0f;
		TargetControlKind = "";
		CancelCommit();
	}

	private void ReleaseGrab(string eventName)
	{
		Grabbed = false;
		GrabbedElapsed = 0f;
		GrabbedTimeLeft = 0f;
		Result(true, eventName);
	}

	private CombatResult Miss(string action, string reason)
	{
		var result = Result(true, "attack_miss", action);
		result.MissReason = reason;
		result.Side = (int)CommitSide;
		return result;
	}

	private CombatResult Result(
		bool ok,
		string eventName,
		string action = "",
		float remaining = 0f,
		int damage = 0)
	{
		var result = new CombatResult
		{
			Ok = ok,
			Event = eventName,
			Action = action,
			Remaining = remaining,
			Damage = damage,
			DummyDefeated = DummyHp <= 0,
		};
		LastEvent = eventName;
		EventSerial++;
		return result;
	}
}
