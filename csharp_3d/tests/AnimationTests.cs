using System.Collections.Generic;
using Godot;

namespace BnsCombat3D.Tests;

/// <summary>
/// Presentation assertions: rig structure, per-tell silhouettes, effect ownership
/// and lifecycles, knock-up arcs and grounded poses. These cannot judge beauty,
/// so they check transforms, visibility and bounds that would break visibly.
/// </summary>
public static class AnimationTests
{
	public static void Run(Checker c, Main main)
	{
		var player = main.PlayerRig;
		var enemy = main.EnemyRig;
		var fx = main.Fx;

		// --- rig structure ---------------------------------------------------
		c.Check(player != null && enemy != null, "both fighters own a procedural rig");
		c.Check(enemy.Rig != null && enemy.BodyPivot != null && enemy.Head != null && enemy.WeaponPivot != null,
			"the enemy rig has root, hip, head and weapon pivots");
		c.Check(enemy.ArmLeft != null && enemy.ArmRight != null && enemy.LegLeft != null && enemy.LegRight != null,
			"the enemy rig has limbs for readable silhouettes");
		c.Check(player.Head != null && player.ArmLeft != null && player.WeaponPivot != null,
			"the player rig has head, arms and a weapon pivot");
		c.Check(enemy.Weapon.Mesh != null && player.Weapon.Mesh != null, "both rigs own a weapon mesh");

		// --- effect nodes ----------------------------------------------------
		c.Check(main.GetNodeOrNull<MeshInstance3D>("Fx/SlashTrail") != null, "the scene builds the slash trail");
		c.Check(main.GetNodeOrNull<MeshInstance3D>("Fx/ThrustLine") != null, "the scene builds the thrust beam");
		c.Check(main.GetNodeOrNull<Node3D>("Fx/Tether") != null, "the scene builds the grab tether");
		c.Check(main.GetNodeOrNull<MeshInstance3D>("Fx/Ring0") != null, "the scene builds a pooled shockwave ring");

		// --- per-tell silhouettes -------------------------------------------
		var yellowWindup = Sample(main, AttackKind.Blockable, CombatModel.PhaseStartup);
		c.Check(yellowWindup.Weapon.X < -1.4f, "the yellow wind-up cocks the weapon overhead");
		var yellowStrike = Sample(main, AttackKind.Blockable, CombatModel.PhaseActive);
		c.Check(yellowStrike.Weapon.X > 0.2f, "the yellow slash sweeps the weapon down and across");
		c.Check(yellowStrike.Lunge < -0.2f, "the yellow slash lunges forward");
		c.Check(fx.SlashVisible, "the yellow strike spawns a weapon arc");
		c.Check(DistanceXZ(main.GetNode<MeshInstance3D>("Fx/SlashTrail").GlobalPosition, main.DummyPos) < 0.35f,
			"the slash arc follows the dummy");

		var cyanWindup = Sample(main, AttackKind.Counterable, CombatModel.PhaseStartup);
		c.Check(cyanWindup.Body.X > 0.2f, "the cyan wind-up crouches and coils");
		var cyanStrike = Sample(main, AttackKind.Counterable, CombatModel.PhaseActive);
		c.Check(cyanStrike.Lunge < -0.35f, "the cyan strike is a long forward lunge");
		c.Check(Mathf.Abs(cyanStrike.Lunge - yellowStrike.Lunge) > 0.1f, "cyan and yellow strikes use different motion");
		c.Check(fx.ThrustVisible, "the cyan strike spawns a thrust beam");
		c.Check(DistanceXZ(main.GetNode<MeshInstance3D>("Fx/ThrustLine").GlobalPosition, main.DummyPos) <=
			CombatModel.Tuning("enemy_counterable").Range + 0.3f, "the thrust beam stays inside the attack reach");

		var redWindup = Sample(main, AttackKind.Unblockable, CombatModel.PhaseStartup);
		c.Check(redWindup.Weapon.X < -2.2f, "the red wind-up raises the weapon fully overhead");
		c.Check(Mathf.Abs(redWindup.Weapon.X - yellowWindup.Weapon.X) > 0.3f, "yellow and red wind-ups differ");
		var redStrike = Sample(main, AttackKind.Unblockable, CombatModel.PhaseActive);
		c.Check(redStrike.Body.X > 0.35f && redStrike.Hip < enemy.HipHeight - 0.2f,
			"the red slam drops the body into the strike");
		c.Check(fx.AnyRingVisible, "the red slam spawns a ground shockwave");
		c.Check(NearAnyRing(main, main.DummyPos, 0.5f), "the shockwave is centred on the dummy");

		var purpleWindup = Sample(main, AttackKind.Grab, CombatModel.PhaseStartup);
		c.Check(purpleWindup.ArmX < -1.0f, "the purple wind-up reaches with both arms");
		var purpleStrike = Sample(main, AttackKind.Grab, CombatModel.PhaseActive);
		c.Check(purpleStrike.Lunge < -0.4f, "the purple grab lunges in for the hold");
		c.Check(Mathf.Abs(purpleStrike.Lunge - redStrike.Lunge) > 0.15f, "purple and red lunges differ");

		// Recovery must settle back towards the rest pose instead of snapping.
		var settle = Sample(main, AttackKind.Unblockable, CombatModel.PhaseRecovery, 0.99f);
		c.Check(Mathf.Abs(settle.Weapon.X - enemy.WeaponRestRotation.X) < 0.25f,
			"the recovery pose returns to the weapon rest angle");
		c.Check(Mathf.Abs(settle.Lunge) < 0.08f, "the recovery pose returns to the rest position");

		// --- riposte interrupt (normal and late window) ----------------------
		RiposteWindow(c, main, 0.30f, "normal riposte");
		RiposteWindow(c, main, 0.07f, "late-window riposte");

		// --- phase seams -----------------------------------------------------
		SeamTests(c, main);

		// --- knock-up arc ----------------------------------------------------
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.2f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		c.Check(main.Model.TryLauncher(Vector3.Right).Ok, "the launcher starts for the arc check");
		var peak = 0f;
		for (var i = 0; i < 70; i++)
		{
			main._Process(1.0f / 60f);
			peak = Mathf.Max(peak, main.EnemyRig.Rig.Position.Y);
		}

		c.Check(peak > 0.6f, "the launcher lifts the dummy along a rising arc");
		c.Check(main.Model.TargetAirborne, "the dummy is still airborne at the top of the arc");
		for (var i = 0; i < 220; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.EnemyRig.Rig.Position.Y < 0.06f, "the arc lands the dummy back on the ground");
		c.Check(!main.Model.TargetAirborne, "the airborne window has ended cleanly");

		// --- player knockdown pose ------------------------------------------
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.4f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		main.Model.BeginEnemyAttack(AttackKind.Unblockable, main.PlayerPos - main.DummyPos);
		for (var i = 0; i < 200 && !main.Model.KnockedDown; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.Model.KnockedDown, "the red slam knocks the player down");
		// Move the dummy out of reach so the following tells whiff while the
		// player is still rising; the pose assertions stay about the knockdown.
		main.DummyPos = new Vector3(6.0f, 0f, 0f);
		for (var i = 0; i < 30; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.PlayerRig.Rig.Rotation.X < -0.5f, "the player interpolates into a grounded pose");
		c.Check(main.PlayerRig.Rig.Position.Z > 0.1f, "the fall shifts the rig backwards");
		for (var i = 0; i < 200; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.PlayerRig.Rig.Rotation.X > -0.12f, "the player rises back out of the grounded pose");
		c.Check(Mathf.Abs(main.PlayerRig.Rig.Position.Y) < 0.06f, "the rise clears the vertical offset");

		// --- jump presentation ----------------------------------------------
		main.Model.Reset();
		main.PlayerPos = new Vector3(-3.2f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		c.Check(main.Model.TryJump().Ok, "the scene can start a jump");
		var jumpPeak = 0f;
		for (var i = 0; i < 120; i++)
		{
			if (i > 0 && !main.Model.IsJumping())
			{
				break;
			}

			main._Process(1.0f / 60f);
			jumpPeak = Mathf.Max(jumpPeak, main.PlayerRig.Rig.Position.Y);
		}

		c.Check(jumpPeak > 0.3f, "the jump lifts the player rig into the air");
		c.Check(!main.Model.IsJumping(), "the jump finishes");
		c.Check(main.Fx.AnyRingVisible, "the landing spawns a dust ring");
		for (var i = 0; i < 40; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.PlayerRig.Rig.Position.Y < 0.05f, "the rig lands back on the ground");

		// --- grabbed pose and tether ---------------------------------------
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.6f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		main.Model.ResolveIncoming(AttackKind.Grab, true, true);
		for (var i = 0; i < 25; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.PlayerRig.Rig.Position.Y > 0.15f, "the grabbed player is lifted off the ground");
		c.Check(main.Fx.TetherVisible, "the grab shows a tether between the fighters");
		for (var i = 0; i < 40; i++)
		{
			main._Process(1.0f / 60f);
		}

		main.Model.TryContext(Vector3.Right);
		for (var i = 0; i < 45; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.PlayerRig.Rig.Position.Y < 0.06f, "the grab pose clears after the escape");
		c.Check(!main.Fx.TetherVisible, "the tether hides as soon as the grab ends");

		// --- finite, bounded presentation -----------------------------------
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.2f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		for (var i = 0; i < 600; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(RigIsSane(main), "all rig transforms stay finite and inside sensible bounds");

		// --- kung-fu player vs armed enemy --------------------------------
		c.Check(!main.PlayerRig.Weapon.Visible && main.PlayerRig.Unarmed,
			"the player fights unarmed with the weapon hidden");
		c.Check(main.PlayerRig.FistLeft.Visible && main.PlayerRig.FistRight.Visible,
			"the player rig shows fists instead of a weapon");
		c.Check(main.EnemyRig.Weapon.Visible && !main.EnemyRig.Unarmed,
			"the enemy keeps his stick and its animations");

		var leftJab = JabPose(main, CombatModel.JabSide.Left);
		var rightJab = JabPose(main, CombatModel.JabSide.Right);
		c.Check(leftJab.Left.X < -0.8f && leftJab.Right.X > -1.0f,
			"the left jab extends the left arm while the right stays guarding");
		c.Check(rightJab.Right.X < -0.8f && rightJab.Left.X > -1.0f,
			"the right jab extends the right arm while the left stays guarding");
		c.Check(Mathf.Abs(leftJab.Left.X - rightJab.Left.X) > 0.5f,
			"the left and right jab poses differ");

		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.2f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		var sweepHp = main.Model.DummyHp;
		c.Check(main.Model.TrySweep(Vector3.Right).Ok, "the scene can start a sweep");
		var sweepFxSeen = false;
		var legSwing = 0f;
		for (var i = 0; i < 45; i++)
		{
			main._Process(1.0f / 60f);
			sweepFxSeen |= main.Fx.SweepArcVisible;
			legSwing = Mathf.Max(legSwing, Mathf.Abs(main.PlayerRig.LegRight.Rotation.X));
		}

		c.Check(sweepFxSeen, "the sweep spawns its low ground arc");
		c.Check(legSwing > 0.5f, "the sweep swings the leg for a low kick");
		c.Check(main.Model.DummyHp == sweepHp - 1, "the sweep damages the dummy in the scene");
		c.Check(main.Model.TargetControlKind == "knockdown", "the sweep drops the dummy");
		for (var i = 0; i < 220; i++)
		{
			main._Process(1.0f / 60f);
		}

		var resumedAfterSweep = false;
		for (var i = 0; i < 400 && !resumedAfterSweep; i++)
		{
			main._Process(1.0f / 60f);
			resumedAfterSweep = main.Model.EnemyPhase.Length > 0;
		}

		c.Check(resumedAfterSweep, "the dummy resumes its cycle after the sweep control expires");

		// --- reset clears the presentation ---------------------------------
		main.ResetFight();
		c.Check(!fx.AnyRingVisible && !fx.SlashVisible && !fx.ThrustVisible && !fx.TetherVisible,
			"reset clears every combat effect");
		c.Check(main.EnemyRig.Rig.Position.Length() < 0.01f && main.PlayerRig.Rig.Rotation.Length() < 0.01f,
			"reset returns both rigs to their neutral pose");
		c.Check(main.EnemyRig.BodyPivot.Position.Y > 0.5f, "the reset pose keeps the hip at standing height");
	}


	/// <summary>
	/// Drives one counterable tell, presses E with at most <paramref name="maxWindowLeft"/>
	/// seconds of riposte window left, and checks the strike was interrupted.
	/// </summary>
	private static void RiposteWindow(Checker c, Main main, float maxWindowLeft, string label)
	{
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.5f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		main.Model.BeginEnemyAttack(AttackKind.Counterable, main.PlayerPos - main.DummyPos);

		var reached = false;
		for (var i = 0; i < 300 && !reached; i++)
		{
			main._Process(1.0f / 60f);
			reached = main.Model.CounterWindowLeft > 0f && main.Model.CounterWindowLeft <= maxWindowLeft;
		}

		c.Check(reached, $"{label}: the counter window is reached with <= {maxWindowLeft:0.00}s left");
		var hpBefore = main.Model.PlayerHp;
		var press = main.Model.TryContext(Vector3.Right);
		c.Check(press.Ok && press.Event == "riposte_started", $"{label}: E starts the riposte");
		main._Process(1.0f / 60f);

		c.Check(main.Model.EnemyPhase.Length == 0,
			$"{label}: the enemy strike is cancelled as soon as the riposte starts");
		for (var i = 0; i < 30; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.Model.PlayerHp == hpBefore, $"{label}: no strike damage lands");
		c.Check(main.Model.KnockedDown == false && main.Model.Grabbed == false, $"{label}: no control lands");
		c.Check(main.Model.ComboWindowLeft > 0f, $"{label}: the riposte lands and opens the combo window");
		c.Check(Mathf.Abs(main.EnemyRig.Rig.Rotation.Y) > 0.2f, $"{label}: the stagger spin plays as a flourish");
		for (var i = 0; i < 120; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(Mathf.Abs(main.EnemyRig.Rig.Rotation.Y) < 0.2f, $"{label}: the stagger spin resolves back to neutral");
	}

	// --- phase seams -------------------------------------------------------

	private readonly struct RigPose
	{
		public readonly Vector3 WeaponRot;
		public readonly Vector3 WeaponPos;
		public readonly float Hip;
		public readonly float BodyPitch;
		public readonly float BodyYaw;
		public readonly float BodyScaleY;
		public readonly float Lunge;

		public RigPose(Main main)
		{
			var rig = main.EnemyRig;
			WeaponRot = rig.WeaponPivot.Rotation;
			WeaponPos = rig.WeaponPivot.Position;
			Hip = rig.BodyPivot.Position.Y;
			BodyPitch = rig.BodyPivot.Rotation.X;
			BodyYaw = rig.BodyPivot.Rotation.Y;
			BodyScaleY = rig.BodyPivot.Scale.Y;
			Lunge = rig.Rig.Position.Z;
		}
	}

	private readonly struct Seam
	{
		public readonly float Rot;
		public readonly float Pos;
		public readonly float Scale;

		public Seam(float rot, float pos, float scale)
		{
			Rot = rot;
			Pos = pos;
			Scale = scale;
		}
	}

	/// <summary>
	/// Samples one enemy phase transition at a 1 ms step. A coarse step would mix
	/// the new phase's own motion into the measurement; at 1 ms the remaining
	/// delta is the seam discontinuity itself.
	/// </summary>
	private static Seam Deltas(RigPose prev, RigPose current)
	{
		var rot = Mathf.Max(Mathf.Max(Mathf.Abs(current.WeaponRot.X - prev.WeaponRot.X),
			Mathf.Max(Mathf.Abs(current.WeaponRot.Y - prev.WeaponRot.Y),
				Mathf.Abs(current.WeaponRot.Z - prev.WeaponRot.Z))),
			Mathf.Max(Mathf.Abs(current.BodyPitch - prev.BodyPitch), Mathf.Abs(current.BodyYaw - prev.BodyYaw)));
		var pos = Mathf.Max(Mathf.Max(Mathf.Abs(current.Hip - prev.Hip),
				Mathf.Max(Mathf.Abs(current.Lunge - prev.Lunge),
					Mathf.Max(Mathf.Abs(current.WeaponPos.X - prev.WeaponPos.X),
						Mathf.Abs(current.WeaponPos.Y - prev.WeaponPos.Y)))),
			Mathf.Abs(current.WeaponPos.Z - prev.WeaponPos.Z));
		var scale = Mathf.Abs(current.BodyScaleY - prev.BodyScaleY);
		return new Seam(rot, pos, scale);
	}

	private static Seam MeasureEnemySeam(Main main, AttackKind kind, string from, string to)
	{
		main.Model.Reset();
		main.PlayerPos = new Vector3(-3.6f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		main.Model.BeginEnemyAttack(kind, new Vector3(-3.8f, 0f, 0f));

		var prev = new RigPose(main);
		var prevPhase = main.Model.EnemyPhase;
		var rot = 0f;
		var pos = 0f;
		var scale = 0f;
		for (var i = 0; i < 7000; i++)
		{
			main._Process(0.001f);
			var phase = main.Model.EnemyPhase;
			var current = new RigPose(main);
			if (prevPhase == from && phase == to)
			{
				rot = Mathf.Max(rot, Mathf.Max(Mathf.Abs(current.WeaponRot.X - prev.WeaponRot.X),
					Mathf.Max(Mathf.Abs(current.WeaponRot.Y - prev.WeaponRot.Y),
						Mathf.Max(Mathf.Abs(current.WeaponRot.Z - prev.WeaponRot.Z),
							Mathf.Max(Mathf.Abs(current.BodyPitch - prev.BodyPitch),
								Mathf.Abs(current.BodyYaw - prev.BodyYaw))))));
				pos = Mathf.Max(pos, Mathf.Max(Mathf.Abs(current.Hip - prev.Hip),
					Mathf.Max(Mathf.Abs(current.Lunge - prev.Lunge),
						Mathf.Max(Mathf.Abs(current.WeaponPos.X - prev.WeaponPos.X),
							Mathf.Max(Mathf.Abs(current.WeaponPos.Y - prev.WeaponPos.Y),
								Mathf.Abs(current.WeaponPos.Z - prev.WeaponPos.Z))))));
				scale = Mathf.Max(scale, Mathf.Abs(current.BodyScaleY - prev.BodyScaleY));
			}

			prev = current;
			prevPhase = phase;
			if (phase.Length == 0 && prevPhase.Length == 0)
			{
				break;
			}
		}

		return new Seam(rot, pos, scale);
	}

	/// <summary>Idle -> wind-up seam: the first tell frame must not jump the rig.</summary>
	private static Seam MeasureEntrySeam(Main main, AttackKind kind)
	{
		main.Model.Reset();
		main.PlayerPos = new Vector3(-3.6f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		main._Process(0.001f);
		var prev = new RigPose(main);
		main.Model.BeginEnemyAttack(kind, new Vector3(-3.8f, 0f, 0f));
		main._Process(0.001f);
		var current = new RigPose(main);
		return Deltas(prev, current);
	}

	/// <summary>Player commitment lunge at the start-up/active and active/recovery seams.</summary>
	private static (float StartupToActive, float ActiveToRecovery) MeasurePlayerLungeSeams(Main main)
	{
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.2f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		main.Model.TryBasicAttack(Vector3.Right);

		var prevPhase = main.Model.CommitPhase;
		var prevZ = main.PlayerRig.Rig.Position.Z;
		var first = 0f;
		var second = 0f;
		for (var i = 0; i < 1500; i++)
		{
			main._Process(0.001f);
			var phase = main.Model.CommitPhase;
			var z = main.PlayerRig.Rig.Position.Z;
			if (prevPhase == CombatModel.PhaseStartup && phase == CombatModel.PhaseActive)
			{
				first = Mathf.Max(first, Mathf.Abs(z - prevZ));
			}

			if (prevPhase == CombatModel.PhaseActive && phase == CombatModel.PhaseRecovery)
			{
				second = Mathf.Max(second, Mathf.Abs(z - prevZ));
			}

			prevPhase = phase;
			prevZ = z;
			if (phase.Length == 0 && prevPhase.Length == 0)
			{
				break;
			}
		}

		return (first, second);
	}

	private static void SeamTests(Checker c, Main main)
	{
		var yellowToActive = MeasureEnemySeam(main, AttackKind.Blockable, CombatModel.PhaseStartup, CombatModel.PhaseActive);
		c.Check(yellowToActive.Pos < 0.01f,
			$"yellow start-up -> active has no hip/pose pop (pos {yellowToActive.Pos:0.000})");
		var yellowToRecovery = MeasureEnemySeam(main, AttackKind.Blockable, CombatModel.PhaseActive, CombatModel.PhaseRecovery);
		c.Check(yellowToRecovery.Pos < 0.01f,
			$"yellow active -> recovery keeps the strike hip height (pos {yellowToRecovery.Pos:0.000})");

		var cyanToActive = MeasureEnemySeam(main, AttackKind.Counterable, CombatModel.PhaseStartup, CombatModel.PhaseActive);
		c.Check(cyanToActive.Scale < 0.005f,
			$"cyan start-up -> active keeps the crouch scale continuous (scale {cyanToActive.Scale:0.000})");
		var cyanToRecovery = MeasureEnemySeam(main, AttackKind.Counterable, CombatModel.PhaseActive, CombatModel.PhaseRecovery);
		c.Check(cyanToRecovery.Rot < 0.01f,
			$"cyan active -> recovery does not snap the weapon roll (rot {cyanToRecovery.Rot:0.000})");

		var redToRecovery = MeasureEnemySeam(main, AttackKind.Unblockable, CombatModel.PhaseActive, CombatModel.PhaseRecovery);
		c.Check(redToRecovery.Rot < 0.01f,
			$"red active -> recovery does not snap the weapon roll (rot {redToRecovery.Rot:0.000})");
		var purpleToRecovery = MeasureEnemySeam(main, AttackKind.Grab, CombatModel.PhaseActive, CombatModel.PhaseRecovery);
		c.Check(purpleToRecovery.Rot < 0.01f && purpleToRecovery.Pos < 0.01f,
			$"purple active -> recovery stays continuous (rot {purpleToRecovery.Rot:0.000}, pos {purpleToRecovery.Pos:0.000})");

		foreach (var kind in new[] { AttackKind.Blockable, AttackKind.Counterable, AttackKind.Unblockable, AttackKind.Grab })
		{
			var entry = MeasureEntrySeam(main, kind);
			c.Check(entry.Rot < 0.01f && entry.Pos < 0.01f && entry.Scale < 0.01f,
				$"{kind}: entering the wind-up from idle does not pop (rot {entry.Rot:0.000}, pos {entry.Pos:0.000})");
		}

		var lunge = MeasurePlayerLungeSeams(main);
		c.Check(lunge.StartupToActive < 0.01f,
			$"the player lunge is continuous from start-up into the active window ({lunge.StartupToActive:0.000})");
		c.Check(lunge.ActiveToRecovery < 0.01f,
			$"the player lunge eases out of the strike instead of snapping ({lunge.ActiveToRecovery:0.000})");
	}

	private readonly struct Pose
	{
		public readonly Vector3 Weapon;
		public readonly Vector3 Body;
		public readonly float Lunge;
		public readonly float Hip;
		public readonly float ArmX;

		public Pose(Vector3 weapon, Vector3 body, float lunge, float hip, float armX)
		{
			Weapon = weapon;
			Body = body;
			Lunge = lunge;
			Hip = hip;
			ArmX = armX;
		}
	}

	/// <summary>Runs one enemy tell to a phase ratio and samples the rig.</summary>
	private static Pose Sample(Main main, AttackKind kind, string phase, float ratio = 0.95f)
	{
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.6f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		main.Model.BeginEnemyAttack(kind, new Vector3(-1.8f, 0f, 0f));
		var timing = CombatModel.Timing(CombatModel.EnemyActionKey((int)kind));
		var duration = phase switch
		{
			CombatModel.PhaseStartup => timing.Startup,
			CombatModel.PhaseActive => timing.Active,
			_ => timing.Recovery,
		};

		for (var i = 0; i < 400; i++)
		{
			main._Process(1.0f / 60f);
			if (main.Model.EnemyPhase != phase)
			{
				continue;
			}

			var progress = 1f - (main.Model.EnemyTimeLeft / duration);
			if (progress >= ratio)
			{
				break;
			}
		}

		return new Pose(
			main.EnemyRig.WeaponPivot.Rotation,
			main.EnemyRig.BodyPivot.Rotation,
			main.EnemyRig.Rig.Position.Z,
			main.EnemyRig.BodyPivot.Position.Y,
			main.EnemyRig.ArmLeft.Rotation.X);
	}

	private static (Vector3 Left, Vector3 Right) JabPose(Main main, CombatModel.JabSide side)
	{
		main.Model.Reset();
		main.Model.TryBasicAttack(Vector3.Right, side);
		for (var i = 0; i < 40; i++)
		{
			main._Process(1.0f / 60f);
			if (main.Model.CommitPhase == CombatModel.PhaseActive && main.Model.CommitPhaseRatio() >= 0.7f)
			{
				break;
			}
		}

		return (main.PlayerRig.ArmLeft.Rotation, main.PlayerRig.ArmRight.Rotation);
	}

	private static float DistanceXZ(Vector3 a, Vector3 b)
	{
		var delta = new Vector3(a.X - b.X, 0f, a.Z - b.Z);
		return delta.Length();
	}

	private static bool NearAnyRing(Main main, Vector3 at, float radius)
	{
		foreach (var child in main.Fx.GetChildren())
		{
			if (child is MeshInstance3D mesh && mesh.Visible && mesh.Name.ToString().StartsWith("Ring"))
			{
				if (DistanceXZ(mesh.GlobalPosition, at) <= radius)
				{
					return true;
				}
			}
		}

		return false;
	}

	private static bool RigIsSane(Main main)
	{
		var nodes = new List<Node3D>
		{
			main.PlayerRig.Rig,
			main.PlayerRig.BodyPivot,
			main.PlayerRig.WeaponPivot,
			main.EnemyRig.Rig,
			main.EnemyRig.BodyPivot,
			main.EnemyRig.WeaponPivot,
		};

		foreach (var node in nodes)
		{
			if (!IsFinite(node.Position) || !IsFinite(node.Rotation) || !IsFinite(node.Scale))
			{
				return false;
			}

			if (node.Position.Length() > 4f || node.Scale.X < 0.05f || node.Scale.X > 3f)
			{
				return false;
			}
		}

		if (!IsFinite(main.PlayerPos) || !IsFinite(main.DummyPos))
		{
			return false;
		}

		return true;
	}

	private static bool IsFinite(Vector3 value) =>
		float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
