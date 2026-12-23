using Godot;

namespace BnsCombat3D;

/// <summary>
/// Procedural pose library. Every function only writes presentation transforms
/// under a rig root, so the logic position of the fighter never changes.
/// All curves are delta-time safe: no accumulation, only damped approaches.
/// </summary>
public static class Animation
{
	public static float Smooth(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp(t, 0f, 1f));

	/// <summary>Frame-rate independent damped approach.</summary>
	public static float Damp(float current, float target, float speed, float dt) =>
		Mathf.Lerp(current, target, 1f - Mathf.Exp(-speed * Mathf.Max(0f, dt)));

	public static Vector3 Damp(Vector3 current, Vector3 target, float speed, float dt) => new(
		Damp(current.X, target.X, speed, dt),
		Damp(current.Y, target.Y, speed, dt),
		Damp(current.Z, target.Z, speed, dt));

	// --- enemy attack poses -------------------------------------------------

	/// <summary>
	/// Wind-up / strike / recovery silhouette per tell. Each kind uses different
	/// joints (weapon pitch, weapon slide, hip height, torso twist, lunge) so the
	/// four attacks read differently even without colour.
	/// </summary>
	public static void EnemyPose(FighterRig rig, AttackKind kind, string phase, float ratio)
	{
		var restPos = rig.WeaponRestPosition;
		var restRot = rig.WeaponRestRotation;
		var t = Smooth(ratio);

		// Neutral targets.
		var hip = rig.HipHeight;
		var bodyPitch = 0f;
		var bodyYaw = 0f;
		var bodyScaleY = 1f;
		var lunge = 0f;
		var weaponPos = restPos;
		var weaponRot = restRot;
		var armReach = 0f;

		switch (kind)
		{
			case AttackKind.Blockable:
				// Broad diagonal slash: cock over the right shoulder, sweep across.
				if (phase == CombatModel.PhaseStartup)
				{
					weaponRot = new Vector3(Mathf.Lerp(restRot.X, -2.0f, t), Mathf.Lerp(0f, -0.9f, t), Mathf.Lerp(restRot.Z, 0.55f, t));
					bodyYaw = Mathf.Lerp(0f, -0.45f, t);
					bodyPitch = Mathf.Lerp(0f, 0.12f, t);
					hip += 0.03f * t;
					lunge = 0.07f * t;
				}
				else if (phase == CombatModel.PhaseActive)
				{
					weaponRot = new Vector3(Mathf.Lerp(-2.0f, 0.75f, t), Mathf.Lerp(-0.9f, 1.0f, t), Mathf.Lerp(0.55f, -0.25f, t));
					bodyYaw = Mathf.Lerp(-0.45f, 0.35f, t);
					bodyPitch = Mathf.Lerp(0.12f, -0.24f, t);
					hip = Mathf.Lerp(rig.HipHeight + 0.03f, rig.HipHeight - 0.05f, t);
					lunge = Mathf.Lerp(0.07f, -0.34f, t);
				}
				else if (phase == CombatModel.PhaseRecovery)
				{
					weaponRot = new Vector3(Mathf.Lerp(0.75f, restRot.X, t), Mathf.Lerp(1.0f, 0f, t), Mathf.Lerp(-0.25f, restRot.Z, t));
					bodyYaw = Mathf.Lerp(0.35f, 0f, t);
					bodyPitch = Mathf.Lerp(-0.24f, 0f, t);
					hip = Mathf.Lerp(rig.HipHeight - 0.05f, rig.HipHeight, t);
					lunge = Mathf.Lerp(-0.34f, 0f, t);
				}

				break;

			case AttackKind.Counterable:
				// Coiled crouch, then a narrow forward thrust.
				if (phase == CombatModel.PhaseStartup)
				{
					weaponPos = new Vector3(restPos.X, Mathf.Lerp(restPos.Y, restPos.Y - 0.05f, t), Mathf.Lerp(restPos.Z, 0.28f, t));
					weaponRot = new Vector3(Mathf.Lerp(restRot.X, 0.08f, t), Mathf.Lerp(0f, 1.25f, t), Mathf.Lerp(restRot.Z, 0.05f, t));
					bodyYaw = Mathf.Lerp(0f, 0.5f, t);
					bodyPitch = Mathf.Lerp(0f, 0.3f, t);
					hip -= 0.14f * t;
					bodyScaleY = Mathf.Lerp(1f, 0.94f, t);
				}
				else if (phase == CombatModel.PhaseActive)
				{
					weaponPos = new Vector3(Mathf.Lerp(restPos.X, 0.22f, t), restPos.Y - 0.05f, Mathf.Lerp(0.28f, -0.95f, t));
					weaponRot = new Vector3(Mathf.Lerp(0.08f, -0.05f, t), Mathf.Lerp(1.25f, 0.15f, t), 0.05f);
					bodyYaw = Mathf.Lerp(0.5f, -0.12f, t);
					bodyPitch = Mathf.Lerp(0.3f, 0.12f, t);
					hip = Mathf.Lerp(rig.HipHeight - 0.14f, rig.HipHeight - 0.02f, t);
					bodyScaleY = Mathf.Lerp(0.94f, 1f, t);
					lunge = Mathf.Lerp(0f, -0.5f, t);
				}
				else if (phase == CombatModel.PhaseRecovery)
				{
					weaponPos = new Vector3(Mathf.Lerp(0.22f, restPos.X, t), restPos.Y - 0.05f, Mathf.Lerp(-0.95f, restPos.Z, t));
					weaponRot = new Vector3(Mathf.Lerp(-0.05f, restRot.X, t), Mathf.Lerp(0.15f, 0f, t), Mathf.Lerp(0.05f, restRot.Z, t));
					bodyYaw = Mathf.Lerp(-0.12f, 0f, t);
					bodyPitch = Mathf.Lerp(0.12f, 0f, t);
					hip = Mathf.Lerp(rig.HipHeight - 0.02f, rig.HipHeight, t);
					bodyScaleY = 1f;
					lunge = Mathf.Lerp(-0.5f, 0f, t);
				}

				break;

			case AttackKind.Unblockable:
				// Overhead raise, committed slam with a body drop.
				if (phase == CombatModel.PhaseStartup)
				{
					weaponPos = new Vector3(restPos.X, Mathf.Lerp(restPos.Y, 0.62f, t), Mathf.Lerp(restPos.Z, 0.12f, t));
					weaponRot = new Vector3(Mathf.Lerp(restRot.X, -2.6f, t), 0f, Mathf.Lerp(restRot.Z, 0.05f, t));
					bodyPitch = Mathf.Lerp(0f, -0.2f, t);
					hip += 0.1f * t;
					armReach = -2.2f * t;
				}
				else if (phase == CombatModel.PhaseActive)
				{
					weaponPos = new Vector3(restPos.X, Mathf.Lerp(0.62f, 0.16f, t), Mathf.Lerp(0.12f, -0.2f, t));
					weaponRot = new Vector3(Mathf.Lerp(-2.6f, 0.62f, t), 0f, Mathf.Lerp(0.05f, -0.1f, t));
					bodyPitch = Mathf.Lerp(-0.2f, 0.46f, t);
					hip = Mathf.Lerp(rig.HipHeight + 0.1f, rig.HipHeight - 0.3f, t);
					bodyScaleY = Mathf.Lerp(1f, 0.86f, t);
					lunge = Mathf.Lerp(0f, -0.28f, t);
					armReach = Mathf.Lerp(-2.2f, -0.4f, t);
				}
				else if (phase == CombatModel.PhaseRecovery)
				{
					weaponPos = new Vector3(restPos.X, Mathf.Lerp(0.16f, restPos.Y, t), Mathf.Lerp(-0.2f, restPos.Z, t));
					weaponRot = new Vector3(Mathf.Lerp(0.62f, restRot.X, t), 0f, Mathf.Lerp(-0.1f, restRot.Z, t));
					bodyPitch = Mathf.Lerp(0.46f, 0f, t);
					hip = Mathf.Lerp(rig.HipHeight - 0.3f, rig.HipHeight, t);
					bodyScaleY = Mathf.Lerp(0.86f, 1f, t);
					lunge = Mathf.Lerp(-0.28f, 0f, t);
					armReach = Mathf.Lerp(-0.4f, 0f, t);
				}

				break;

			default:
				// Purple grab: crouched reach with both arms, then a long lunge.
				if (phase == CombatModel.PhaseStartup)
				{
					weaponRot = new Vector3(Mathf.Lerp(restRot.X, 0.9f, t), Mathf.Lerp(0f, 0.7f, t), restRot.Z);
					bodyPitch = Mathf.Lerp(0f, 0.3f, t);
					hip -= 0.1f * t;
					armReach = -1.5f * t;
				}
				else if (phase == CombatModel.PhaseActive)
				{
					weaponRot = new Vector3(Mathf.Lerp(0.9f, 0.5f, t), Mathf.Lerp(0.7f, 0.2f, t), restRot.Z);
					bodyPitch = Mathf.Lerp(0.3f, 0.36f, t);
					hip = Mathf.Lerp(rig.HipHeight - 0.1f, rig.HipHeight - 0.06f, t);
					lunge = Mathf.Lerp(0f, -0.55f, t);
					armReach = Mathf.Lerp(-1.5f, -2.0f, t);
				}
				else if (phase == CombatModel.PhaseRecovery)
				{
					weaponRot = new Vector3(Mathf.Lerp(0.5f, restRot.X, t), Mathf.Lerp(0.2f, 0f, t), restRot.Z);
					bodyPitch = Mathf.Lerp(0.36f, 0f, t);
					hip = Mathf.Lerp(rig.HipHeight - 0.06f, rig.HipHeight, t);
					lunge = Mathf.Lerp(-0.55f, 0f, t);
					armReach = Mathf.Lerp(-2.0f, 0f, t);
				}

				break;
		}

		rig.BodyPivot.Position = new Vector3(0f, hip, 0f);
		rig.BodyPivot.Rotation = new Vector3(bodyPitch, bodyYaw, 0f);
		rig.BodyPivot.Scale = new Vector3(1f, bodyScaleY, 1f);
		rig.Rig.Position = new Vector3(0f, 0f, lunge);
		rig.WeaponPivot.Position = weaponPos;
		rig.WeaponPivot.Rotation = weaponRot;
		rig.ArmLeft.Rotation = new Vector3(armReach, 0f, 0.45f);
		rig.ArmRight.Rotation = new Vector3(armReach, 0f, -0.45f);
	}

	/// <summary>Riposte stagger: a visible spin and off-balance lean.</summary>
	public static void EnemyStagger(FighterRig rig, float blend, float spin)
	{
		rig.Rig.Rotation = new Vector3(0.22f * blend, spin, 0.3f * blend);
		rig.Rig.Position = new Vector3(0.12f * blend, -0.04f * blend, 0.15f * blend);
		rig.ArmLeft.Rotation = new Vector3(-0.8f * blend, 0f, 0.45f + (0.7f * blend));
		rig.ArmRight.Rotation = new Vector3(-0.8f * blend, 0f, -0.45f - (0.7f * blend));
	}

	/// <summary>Grounded pose for a dummy that was thrown or finished in the air.</summary>
	public static void EnemyDown(FighterRig rig, float blend)
	{
		rig.Rig.Rotation = new Vector3(-1.4f * blend, 0f, 0f);
		rig.Rig.Position = new Vector3(0f, 0.28f * blend, 0.25f * blend);
		rig.BodyPivot.Rotation = new Vector3(-0.2f * blend, 0f, 0f);
	}

	/// <summary>Player knocked down: fall backwards, hold, then rise.</summary>
	public static void PlayerDown(FighterRig rig, float blend)
	{
		rig.Rig.Rotation = new Vector3(-1.45f * blend, 0f, 0.12f * blend);
		rig.Rig.Position = new Vector3(0f, 0.25f * blend, 0.4f * blend);
		rig.ArmLeft.Rotation = new Vector3(-0.3f * blend, 0f, 0.45f + (0.9f * blend));
		rig.ArmRight.Rotation = new Vector3(-0.3f * blend, 0f, -0.45f - (0.9f * blend));
	}

	/// <summary>Player grabbed: lifted, tilted, and shaking while the grab holds.</summary>
	public static void PlayerGrabbed(FighterRig rig, float blend, float shake, float time)
	{
		rig.Rig.Position = new Vector3(
			Mathf.Sin(time * 26f) * 0.05f * shake,
			0.32f * blend,
			Mathf.Sin(time * 19f) * 0.04f * shake);
		rig.Rig.Rotation = new Vector3(-0.3f * blend, 0f, Mathf.Sin(time * 22f) * 0.09f * shake);
		rig.BodyPivot.Rotation = new Vector3(0.12f * blend, 0f, 0f);
	}

	/// <summary>Smooth rising arc with hang time and a slow spin.</summary>
	public static void Airborne(FighterRig rig, float lift, float spinTurns, float tilt)
	{
		rig.Rig.Position = new Vector3(0f, lift, 0f);
		rig.Rig.Rotation = new Vector3(0f, spinTurns * Mathf.Tau, tilt);
	}

	// --- unarmed player poses -------------------------------------------------

	/// <summary>
	/// Unarmed commit pose. Jab (left/right straight punch), low sweep kick, and a
	/// generic strike for every other action. Continuous across phase seams.
	/// </summary>
	public static void PlayerCommit(FighterRig rig, string action, int side, string phase, float ratio)
	{
		var t = Smooth(ratio);
		switch (action)
		{
			case "basic_attack":
			{
				// side 0 = left straight punch, side 1 = right straight punch.
				var lead = side == 0 ? rig.ArmLeft : rig.ArmRight;
				var guard = side == 0 ? rig.ArmRight : rig.ArmLeft;
				var leadZ = side == 0 ? 0.4f : -0.4f;
				var guardZ = side == 0 ? -0.95f : 0.95f;
				var twist = side == 0 ? 0.28f : -0.28f;
				float armX;
				float bodyYaw;
				float lunge;
				if (phase == CombatModel.PhaseStartup)
				{
					armX = Mathf.Lerp(0f, 0.65f, t);
					bodyYaw = Mathf.Lerp(0f, twist * 0.6f, t);
					lunge = Mathf.Lerp(0f, -0.06f, t);
				}
				else if (phase == CombatModel.PhaseActive)
				{
					armX = Mathf.Lerp(0.65f, -1.65f, t);
					bodyYaw = Mathf.Lerp(twist * 0.6f, -twist, t);
					lunge = Mathf.Lerp(-0.06f, 0.22f, t);
				}
				else
				{
					armX = Mathf.Lerp(-1.65f, 0f, t);
					bodyYaw = Mathf.Lerp(-twist, 0f, t);
					lunge = Mathf.Lerp(0.22f, 0f, t);
				}

				lead.Rotation = new Vector3(armX, 0f, leadZ);
				guard.Rotation = new Vector3(-0.7f, 0f, guardZ);
				rig.BodyPivot.Rotation = new Vector3(0.08f * t, bodyYaw, 0f);
				rig.Rig.Position = new Vector3(0f, 0f, -lunge);
				break;
			}

			case "sweep":
			{
				// Crouch, turn the hips and whip the right leg around low.
				if (phase == CombatModel.PhaseStartup)
				{
					rig.BodyPivot.Position = new Vector3(0f, Mathf.Lerp(rig.HipHeight, rig.HipHeight - 0.3f, t), 0f);
					rig.BodyPivot.Rotation = new Vector3(Mathf.Lerp(0f, 0.25f, t), Mathf.Lerp(0f, 0.6f, t), 0f);
					rig.LegRight.Rotation = new Vector3(Mathf.Lerp(0f, -0.5f, t), 0f, Mathf.Lerp(0f, 0.4f, t));
					rig.LegLeft.Rotation = new Vector3(0f, 0f, Mathf.Lerp(0f, -0.35f, t));
					rig.ArmLeft.Rotation = new Vector3(-0.9f * t, 0f, 0.75f);
					rig.ArmRight.Rotation = new Vector3(-0.9f * t, 0f, -1.0f);
					rig.Rig.Position = new Vector3(0f, 0f, Mathf.Lerp(0f, -0.08f, t));
				}
				else if (phase == CombatModel.PhaseActive)
				{
					rig.BodyPivot.Position = new Vector3(0f, Mathf.Lerp(rig.HipHeight - 0.3f, rig.HipHeight - 0.42f, t), 0f);
					rig.BodyPivot.Rotation = new Vector3(Mathf.Lerp(0.25f, 0.35f, t), Mathf.Lerp(0.6f, -0.9f, t), 0f);
					rig.LegRight.Rotation = new Vector3(Mathf.Lerp(-0.5f, -1.15f, t), 0f, Mathf.Lerp(0.4f, 1.15f, t));
					rig.LegLeft.Rotation = new Vector3(0f, 0f, Mathf.Lerp(-0.35f, -0.15f, t));
					rig.ArmLeft.Rotation = new Vector3(-0.9f, 0f, 0.75f);
					rig.ArmRight.Rotation = new Vector3(-0.6f, 0f, -1.1f);
					rig.Rig.Position = new Vector3(0f, 0f, Mathf.Lerp(-0.08f, -0.24f, t));
				}
				else
				{
					rig.BodyPivot.Position = new Vector3(0f, Mathf.Lerp(rig.HipHeight - 0.42f, rig.HipHeight, t), 0f);
					rig.BodyPivot.Rotation = new Vector3(Mathf.Lerp(0.35f, 0f, t), Mathf.Lerp(-0.9f, 0f, t), 0f);
					rig.LegRight.Rotation = new Vector3(Mathf.Lerp(-1.15f, 0f, t), 0f, Mathf.Lerp(1.15f, 0f, t));
					rig.LegLeft.Rotation = Vector3.Zero;
					rig.ArmLeft.Rotation = new Vector3(Mathf.Lerp(-0.9f, 0f, t), 0f, Mathf.Lerp(0.75f, 0.45f, t));
					rig.ArmRight.Rotation = new Vector3(Mathf.Lerp(-0.6f, 0f, t), 0f, Mathf.Lerp(-1.1f, -0.45f, t));
					rig.Rig.Position = new Vector3(0f, 0f, Mathf.Lerp(-0.24f, 0f, t));
				}

				break;
			}

			default:
			{
				// Every other committed action keeps the old lunge/swing timing but
				// drives the arms instead of the (hidden) weapon.
				float lunge;
				float swing;
				float lean;
				if (phase == CombatModel.PhaseStartup)
				{
					lunge = Mathf.Lerp(0f, -0.08f, t);
					swing = Mathf.Lerp(0f, 0.95f, t);
					lean = Mathf.Lerp(0f, -0.1f, t);
				}
				else if (phase == CombatModel.PhaseActive)
				{
					lunge = Mathf.Lerp(-0.08f, 0.26f, t);
					swing = Mathf.Lerp(0.95f, -0.95f, t);
					lean = Mathf.Lerp(-0.1f, 0.2f, t);
				}
				else
				{
					lunge = Mathf.Lerp(0.26f, 0f, t);
					swing = Mathf.Lerp(-0.95f, 0f, t);
					lean = Mathf.Lerp(0.2f, 0f, t);
				}

				rig.Rig.Position = new Vector3(0f, 0f, -lunge);
				rig.BodyPivot.Rotation = new Vector3(lean * 1.1f, swing * 0.22f, 0f);
				rig.ArmLeft.Rotation = new Vector3(swing * 0.9f, 0f, 0.55f);
				rig.ArmRight.Rotation = new Vector3(swing * 0.9f, 0f, -0.75f);
				break;
			}
		}
	}

	/// <summary>Crossed-forearm kung-fu guard, blended in and out.</summary>
	public static void PlayerGuard(FighterRig rig, float blend)
	{
		if (blend <= 0.001f)
		{
			return;
		}

		rig.BodyPivot.Position = new Vector3(0f, rig.HipHeight - (0.06f * blend), 0f);
		rig.BodyPivot.Rotation = new Vector3(0.1f * blend, 0.3f * blend, 0f);
		rig.ArmLeft.Rotation = new Vector3(-1.35f * blend, 0f, Mathf.Lerp(0.45f, 1.05f, blend));
		rig.ArmRight.Rotation = new Vector3(-1.35f * blend, 0f, Mathf.Lerp(-0.45f, -1.05f, blend));
	}

	/// <summary>Jump pose: rig lift, tucked torso and pulled-up legs.</summary>
	public static void PlayerJump(FighterRig rig, float lift, float tuck)
	{
		rig.Rig.Position = new Vector3(0f, lift, 0f);
		rig.BodyPivot.Rotation = new Vector3(0.35f * tuck, 0f, 0f);
		rig.LegLeft.Rotation = new Vector3(0.55f * tuck, 0f, 0f);
		rig.LegRight.Rotation = new Vector3(0.55f * tuck, 0f, 0f);
	}

	/// <summary>Squash/stretch after an impact, decaying back to 1.</summary>
	public static Vector3 Squash(float amount)
	{
		var a = Mathf.Clamp(amount, 0f, 0.5f);
		return new Vector3(1f + a, 1f - a, 1f + a);
	}
}
