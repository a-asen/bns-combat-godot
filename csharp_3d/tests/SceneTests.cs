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

		// Timed guard: 1 s active window with a crossed-forearm pose and the cone,
		// then 3 s downtime. A blocked tell keeps the window and shows deflection.
		main.Model.Reset();
		main.PlayerPos = new Vector3(-5.5f, 0f, 4.5f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		var fan = main.GetNodeOrNull<MeshInstance3D>("PlayerRoot/BlockCone");
		var armRest = main.PlayerRig.ArmLeft.Rotation.X;
		c.Check(fan != null && !fan.Visible, "the guard cone is hidden while the guard is down");
		c.Check(main.Model.TryRaiseGuard(), "the timed guard can be raised");
		main._Process(1.0f / 60f);
		c.Check(main.Model.Blocking && fan.Visible, "the guard cone shows while guarding");
		for (var i = 0; i < 25; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.PlayerRig.ArmLeft.Rotation.X < armRest - 0.5f,
			"the player raises a crossed-forearm guard");
		for (var i = 0; i < 50; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(!main.Model.Blocking, "the guard window closes after 1 s");
		for (var i = 0; i < 40; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(!fan.Visible, "the guard cone hides once the pose blends out");
		c.Check(main.Model.BlockDowntimeLeft() > 1.5f, "the 3 s downtime is running");
		for (var i = 0; i < 200; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.Model.BlockDowntimeLeft() == 0f, "the downtime clears after 3 s");

		main.PlayerPos = new Vector3(-1.4f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		Input.ActionPress("soft_lock"); // face the dummy so the 120 degree cone covers it
		main._Process(1.0f / 60f);
		var readyToBlock = false;
		for (var i = 0; i < 1500 && !readyToBlock; i++)
		{
			main._Process(1.0f / 60f);
			readyToBlock = main.Model.EnemyKind == (int)AttackKind.Blockable
				&& main.Model.EnemyPhase == CombatModel.PhaseStartup
				&& main.Model.EnemyTimeLeft <= 0.5f;
		}

		c.Check(readyToBlock, "a blockable tell starts within the guard window");
		c.Check(main.Model.TryRaiseGuard(), "the guard can be raised in time for the tell");
		var blockedSeen = false;
		for (var i = 0; i < 120 && !blockedSeen; i++)
		{
			main._Process(1.0f / 60f);
			blockedSeen = main.Model.LastEvent == "blocked";
		}

		Input.ActionRelease("soft_lock");
		c.Check(blockedSeen, "the timed guard blocks the yellow tell");
		c.Check(main.Model.Blocking, "a blocked hit keeps the timed guard up");
		c.Check(main.Message.Contains("Guard stays up"), "the blocked message reflects the timed guard");
		c.Check(main.Fx.DeflectVisible, "a blocked hit spawns the deflection arc");
		c.Check(Distance(main.Fx.GetNode<Node3D>("DeflectArc").GlobalPosition, main.PlayerPos) < 1.5f,
			"the deflection arc is drawn at the player");

		// A sweep during a committed tell must cancel the telegraph (cone hidden),
		// stop the strike from landing, knock the dummy down and let it resume.
		main.Model.Reset();
		main.PlayerPos = new Vector3(-1.4f, 0f, 0f);
		main.DummyPos = new Vector3(0.2f, 0f, 0f);
		Input.ActionPress("soft_lock"); // face the dummy so the sweep cone connects
		main._Process(1.0f / 60f);
		var inTell = false;
		for (var i = 0; i < 1500 && !inTell; i++)
		{
			main._Process(1.0f / 60f);
			inTell = main.Model.EnemyKind == (int)AttackKind.Blockable
				&& main.Model.EnemyPhase == CombatModel.PhaseStartup
				&& main.Model.EnemyTimeLeft >= 0.45f;
		}

		c.Check(inTell && telegraph.Visible, "a yellow tell is committed with its cone showing");
		var hpBeforeSweep = main.Model.PlayerHp;
		c.Check(main.Model.TrySweep(Vector3.Right).Ok, "the sweep starts during the tell");
		var tellCancelled = false;
		for (var i = 0; i < 20; i++)
		{
			main._Process(1.0f / 60f);
			tellCancelled |= main.Model.EnemyPhase.Length == 0 && !telegraph.Visible;
		}

		Input.ActionRelease("soft_lock");
		c.Check(tellCancelled, "the sweep cancels the committed tell and hides its cone");
		c.Check(main.Model.TargetControlKind == "knockdown", "the sweep knocks the dummy down");
		for (var i = 0; i < 120; i++)
		{
			main._Process(1.0f / 60f);
		}

		c.Check(main.Model.PlayerHp == hpBeforeSweep, "the cancelled strike never lands");
		var resumedAfterSweep = false;
		for (var i = 0; i < 400 && !resumedAfterSweep; i++)
		{
			main._Process(1.0f / 60f);
			resumedAfterSweep = main.Model.EnemyPhase.Length > 0;
		}

		c.Check(resumedAfterSweep, "the dummy resumes its cycle after the sweep control expires");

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
