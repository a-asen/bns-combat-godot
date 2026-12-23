using Godot;

namespace BnsCombat3D.Tests;

/// <summary>
/// Drives the real Main scene headlessly: world building, dummy AI cadence,
/// target-control resumption and the scene's own active-window resolution.
/// </summary>
public static class SceneTests
{
	public static void Run(Checker c, Node host)
	{
		var packed = GD.Load<PackedScene>("res://scenes/Main.tscn");
		c.Check(packed != null, "the main scene loads");
		var main = packed.Instantiate<Main>();
		host.AddChild(main);

		c.Check(main.Model != null, "the scene owns a combat model");
		c.Check(main.GetNodeOrNull<Hud>("HudLayer/Hud") != null, "the scene builds the HUD");
		c.Check(main.GetNodeOrNull<Camera3D>("CameraRig/Camera") != null, "the scene builds a third-person camera");
		c.Check(main.GetNodeOrNull<MeshInstance3D>("Telegraph") != null, "the scene builds a telegraph mesh");
		c.Check(main.GetNodeOrNull<MeshInstance3D>("SwingArc") != null, "the scene builds a swing arc mesh");
		c.Check(main.GetNodeOrNull<MeshInstance3D>("Arena/Floor") != null, "the scene builds a floor");

		var telegraph = main.GetNodeOrNull<MeshInstance3D>("Telegraph");
		var swingArc = main.GetNodeOrNull<MeshInstance3D>("SwingArc");
		c.Check(!telegraph.Visible && !swingArc.Visible, "the tell and swing meshes start hidden");

		// Advance until the dummy commits a tell, then check the telegraph is up.
		var sawTell = false;
		for (var i = 0; i < 240 && !sawTell; i++)
		{
			main._Process(1.0 / 60.0);
			sawTell = main.Model.EnemyPhase is CombatModel.PhaseStartup or CombatModel.PhaseActive;
		}

		c.Check(sawTell, "the dummy AI starts an attack after the idle delay");
		c.Check(telegraph.Visible, "the telegraph mesh shows during a tell");

		// Step into range and swing: the scene resolves the active window itself.
		main.PlayerPos = new Vector3(-1.2f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		var hpBefore = main.Model.DummyHp;
		main.Model.TryBasicAttack(Vector3.Right);
		main._Process(1.0 / 60.0);
		c.Check(swingArc.Visible, "the swing arc shows while the attack is committed");
		for (var i = 0; i < 60; i++)
		{
			main._Process(1.0 / 60.0);
		}

		c.Check(main.Model.DummyHp < hpBefore, "the scene lands the committed hit through its active window");

		// The swing arc must sit at the player's feet, not at the world origin.
		main.Model.Reset();
		main.PlayerPos = new Vector3(2.6f, 0f, -1.4f);
		main.DummyPos = new Vector3(4.0f, 0f, -1.4f);
		main.Model.TryBasicAttack(Vector3.Right);
		main._Process(1.0 / 60.0);
		c.Check(swingArc.Visible, "the swing arc shows while committed");
		c.Check(Distance(swingArc.GlobalPosition, main.PlayerPos) <= 0.1f,
			"the swing arc is drawn at the player, not at the world origin");

		// Throw and launcher share a commitment total (0.46 s), so the arc mesh must
		// key on the action instead of the duration. Start a throw, then a launcher
		// straight after it with no reset in between.
		c.Check(Mathf.IsEqualApprox(CombatModel.Timing("throw").Total, CombatModel.Timing("launcher").Total),
			"throw and launcher share an identical commitment total");
		main.Model.Reset();
		main.PlayerPos = new Vector3(2.6f, 0f, -1.4f);
		main.DummyPos = new Vector3(3.6f, 0f, -1.4f);
		main.Model.SwitchStance();
		main.Model.TryGrab(Vector3.Right);
		Advance(main, 40);
		main.Model.TryGrab(Vector3.Right);
		main._Process(1.0 / 60.0);
		c.Check(main.Model.CommitAction == "throw", "the second F commits a throw");
		var throwArc = swingArc.Mesh.GetAabb().Size;
		Advance(main, 40);
		main.Model.SwitchStance();
		main.Model.TryLauncher(Vector3.Right);
		main._Process(1.0 / 60.0);
		c.Check(main.Model.CommitAction == "launcher", "C commits a launcher straight after the throw");
		var launcherArc = swingArc.Mesh.GetAabb().Size;
		c.Check(Mathf.Abs(launcherArc.X - throwArc.X) > 0.1f && Mathf.Abs(launcherArc.Z - throwArc.Z) > 0.1f,
			"the swing arc mesh rebuilds for launcher after throw despite equal totals");

		// Toggle guard: raising it keeps the shield up with no duration limit, and a
		// blocked tell shows the deflection without lowering the guard.
		main.Model.Reset();
		main.PlayerPos = new Vector3(-5.5f, 0f, 4.5f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		var shield = main.GetNodeOrNull<MeshInstance3D>("PlayerRoot/BlockShield");
		c.Check(shield != null && !shield.Visible, "the shield is hidden while the guard is down");
		c.Check(main.Model.TryRaiseGuard(), "the toggle guard can be raised");
		main._Process(1.0f / 60f);
		c.Check(main.Model.Blocking && shield.Visible, "the shield shows while the toggle guard is up");
		for (var i = 0; i < 300; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.Model.Blocking && shield.Visible, "the shield stays up with no duration or lockout");

		main.PlayerPos = new Vector3(-1.4f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		Input.ActionPress("soft_lock"); // face the dummy so the 120 degree cone covers it
		main._Process(1.0f / 60f);
		main.Model.TryRaiseGuard();
		var blockedSeen = false;
		for (var i = 0; i < 600 && !blockedSeen; i++)
		{
			main._Process(1.0f / 60f);
			blockedSeen = main.Model.LastEvent == "blocked";
		}

		Input.ActionRelease("soft_lock");
		c.Check(blockedSeen, "a blockable tell is blocked by the toggle guard");
		c.Check(main.Message.Contains("Guard stays up"), "the blocked message reflects the toggle guard");
		c.Check(main.Model.Blocking && shield.Visible, "a blocked hit keeps the toggle guard raised");
		c.Check(main.Fx.DeflectVisible, "a blocked hit spawns the deflection arc");
		c.Check(Distance(main.Fx.GetNode<Node3D>("DeflectArc").GlobalPosition, main.PlayerPos) < 1.5f,
			"the deflection arc is drawn at the player");

		// Target control must pause and then resume the dummy's cycle.
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.2f, 0f, 0f);
		main.Model.SwitchStance();
		main.Model.TryGrab(Vector3.Right);
		Advance(main, 30);
		main.Model.TryGrab(Vector3.Right);
		Advance(main, 200);
		var resumed = false;
		for (var i = 0; i < 400 && !resumed; i++)
		{
			main._Process(1.0 / 60.0);
			resumed = main.Model.EnemyPhase.Length > 0;
		}

		c.Check(resumed, "the dummy resumes its attack cycle after target control ends");

		AnimationTests.Run(c, main);

		main.QueueFree();
	}

	private static float Distance(Vector3 a, Vector3 b) => (a - b).Length();

	private static void Advance(Main main, int frames)
	{
		for (var i = 0; i < frames; i++)
		{
			main._Process(1.0 / 60.0);
		}
	}
}
