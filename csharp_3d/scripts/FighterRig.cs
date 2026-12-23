using Godot;

namespace BnsCombat3D;

/// <summary>
/// Primitive hierarchical rig. The node the game positions (<c>PlayerRoot</c> /
/// <c>DummyRoot</c>) stays authoritative; everything under <see cref="Rig"/> is
/// presentation only and can always be reset to a neutral pose.
/// </summary>
public partial class FighterRig : Node3D
{
	public const float DefaultHipHeight = 0.9f;

	public Node3D Rig { get; private set; }
	public Node3D BodyPivot { get; private set; }
	public Node3D WeaponPivot { get; private set; }
	public MeshInstance3D Torso { get; private set; }
	public MeshInstance3D Head { get; private set; }
	public MeshInstance3D ArmLeft { get; private set; }
	public MeshInstance3D ArmRight { get; private set; }
	public MeshInstance3D LegLeft { get; private set; }
	public MeshInstance3D LegRight { get; private set; }
	public MeshInstance3D Weapon { get; private set; }
	public MeshInstance3D FistLeft { get; private set; }
	public MeshInstance3D FistRight { get; private set; }
	public MeshInstance3D Shadow { get; private set; }
	public StandardMaterial3D BodyMaterial { get; private set; }
	public StandardMaterial3D AccentMaterial { get; private set; }

	public float HipHeight { get; private set; } = DefaultHipHeight;
	public bool Unarmed { get; private set; }
	public Vector3 WeaponRestRotation { get; private set; } = new(-0.25f, 0f, 0.22f);
	public Vector3 WeaponRestPosition { get; private set; } = new(0.4f, 0.3f, -0.05f);

	/// <summary>Builds root -> rig -> hip pivot -> torso/head/arms/legs/weapon.</summary>
	public static FighterRig Build(string name, Color bodyColor, Color accentColor, float hipHeight = DefaultHipHeight,
		bool unarmed = false)
	{
		var rig = new FighterRig { Name = name, HipHeight = hipHeight, Unarmed = unarmed };
		rig.BodyMaterial = Visuals.MakeMaterial(bodyColor);
		rig.AccentMaterial = Visuals.MakeMaterial(accentColor);

		rig.Rig = new Node3D { Name = "Rig" };
		rig.AddChild(rig.Rig);

		rig.BodyPivot = new Node3D { Name = "BodyPivot", Position = new Vector3(0f, hipHeight, 0f) };
		rig.Rig.AddChild(rig.BodyPivot);

		rig.Torso = Visuals.MakeMesh("Torso", Visuals.Capsule(0.32f, 1.05f), rig.BodyMaterial, new Vector3(0f, 0.18f, 0f));
		rig.BodyPivot.AddChild(rig.Torso);
		rig.Head = Visuals.MakeMesh("Head", Visuals.Sphere(0.22f), rig.AccentMaterial, new Vector3(0f, 0.78f, -0.02f));
		rig.BodyPivot.AddChild(rig.Head);

		rig.ArmLeft = Visuals.MakeMesh("ArmLeft", Visuals.Capsule(0.09f, 0.55f), rig.BodyMaterial,
			new Vector3(-0.34f, 0.22f, 0f));
		rig.ArmLeft.Rotation = new Vector3(0f, 0f, 0.45f);
		rig.BodyPivot.AddChild(rig.ArmLeft);
		rig.ArmRight = Visuals.MakeMesh("ArmRight", Visuals.Capsule(0.09f, 0.55f), rig.BodyMaterial,
			new Vector3(0.34f, 0.22f, 0f));
		rig.ArmRight.Rotation = new Vector3(0f, 0f, -0.45f);
		rig.BodyPivot.AddChild(rig.ArmRight);

		rig.LegLeft = Visuals.MakeMesh("LegLeft", Visuals.Capsule(0.11f, 0.85f), rig.BodyMaterial,
			new Vector3(-0.14f, -0.42f, 0f));
		rig.BodyPivot.AddChild(rig.LegLeft);
		rig.LegRight = Visuals.MakeMesh("LegRight", Visuals.Capsule(0.11f, 0.85f), rig.BodyMaterial,
			new Vector3(0.14f, -0.42f, 0f));
		rig.BodyPivot.AddChild(rig.LegRight);

		rig.WeaponPivot = new Node3D { Name = "WeaponPivot", Position = rig.WeaponRestPosition };
		rig.WeaponPivot.Rotation = rig.WeaponRestRotation;
		rig.BodyPivot.AddChild(rig.WeaponPivot);
		rig.Weapon = Visuals.MakeMesh("Weapon", Visuals.Box(0.07f, 0.07f, 1.25f), rig.AccentMaterial,
			new Vector3(0f, 0f, -0.62f));
		rig.WeaponPivot.AddChild(rig.Weapon);

		// The unarmed fighter drops the weapon and fights with fists/forearms.
		rig.Weapon.Visible = !unarmed;
		rig.FistLeft = Visuals.MakeMesh("FistLeft", Visuals.Sphere(0.13f), rig.AccentMaterial, new Vector3(0f, -0.3f, 0f));
		rig.FistLeft.Visible = unarmed;
		rig.ArmLeft.AddChild(rig.FistLeft);
		rig.FistRight = Visuals.MakeMesh("FistRight", Visuals.Sphere(0.13f), rig.AccentMaterial, new Vector3(0f, -0.3f, 0f));
		rig.FistRight.Visible = unarmed;
		rig.ArmRight.AddChild(rig.FistRight);

		rig.Shadow = Visuals.MakeMesh("Shadow", new CylinderMesh
			{
				TopRadius = 0.5f,
				BottomRadius = 0.5f,
				Height = 0.02f,
			},
			Visuals.MakeMaterial(new Color(0.05f, 0.07f, 0.1f, 0.6f), unshaded: true, transparent: true),
			new Vector3(0f, 0.02f, 0f));
		rig.Shadow.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		rig.AddChild(rig.Shadow);

		rig.ResetPose();
		return rig;
	}

	/// <summary>Zeroes every animation offset under the root.</summary>
	public void ResetPose()
	{
		Rig.Position = Vector3.Zero;
		Rig.Rotation = Vector3.Zero;
		Rig.Scale = Vector3.One;
		BodyPivot.Position = new Vector3(0f, HipHeight, 0f);
		BodyPivot.Rotation = Vector3.Zero;
		BodyPivot.Scale = Vector3.One;
		WeaponPivot.Position = WeaponRestPosition;
		WeaponPivot.Rotation = WeaponRestRotation;
		ArmLeft.Rotation = new Vector3(0f, 0f, 0.45f);
		ArmRight.Rotation = new Vector3(0f, 0f, -0.45f);
		Shadow.Scale = Vector3.One;
		Shadow.Visible = true;
	}

	/// <summary>Moves the shadow disc to the ground plane while the body is lifted.</summary>
	public void GroundShadow(float bodyLift)
	{
		Shadow.Position = new Vector3(0f, 0.02f - bodyLift, 0f);
		var shrink = Mathf.Clamp(1f - (0.35f * (bodyLift / 1.6f)), 0.55f, 1f);
		Shadow.Scale = new Vector3(shrink, 1f, shrink);
	}
}
