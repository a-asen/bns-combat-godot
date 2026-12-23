using Godot;

namespace BnsCombat3D.Tests;

/// <summary>XZ plane geometry and bounds used by the 3D presentation.</summary>
public static class ArenaTests
{
	public static void Run(Checker c)
	{
		c.Check(CombatArena.Flat(new Vector3(1f, 5f, -2f)).IsEqualApprox(new Vector3(1f, 0f, -2f)),
			"Flatten drops the vertical axis");
		c.Check(Mathf.IsEqualApprox(CombatArena.FlatLength(new Vector3(3f, 12f, 4f)), 5f),
			"range is measured on the ground plane only");

		var forward = CombatArena.ForwardFromYaw(0f);
		var right = CombatArena.RightFromYaw(0f);
		c.Check(forward.IsEqualApprox(new Vector3(0f, 0f, -1f)), "yaw 0 faces -Z");
		c.Check(right.IsEqualApprox(new Vector3(1f, 0f, 0f)), "yaw 0 right is +X");
		c.Check(Mathf.IsEqualApprox(forward.Dot(right), 0f), "forward and right stay perpendicular");
		c.Check(CombatArena.ForwardFromYaw(Mathf.Pi / 2f).IsEqualApprox(new Vector3(-1f, 0f, 0f)),
			"yaw 90 degrees faces -X");
		c.Check(CombatArena.RightOf(new Vector3(0f, 0f, -1f)).IsEqualApprox(new Vector3(1f, 0f, 0f)),
			"the right of -Z is +X (dodge-right direction)");
		c.Check(CombatArena.RightOf(new Vector3(-1f, 0f, 0f)).IsEqualApprox(new Vector3(0f, 0f, -1f)),
			"the right of -X is -Z");
		c.Check(CombatArena.RightOf(Vector3.Zero).IsEqualApprox(Vector3.Right),
			"a degenerate facing falls back to +X");

		c.Check(CombatArena.DesiredDirection(new Vector2(0f, 0f), 0f) == Vector3.Zero,
			"no input means no movement");
		c.Check(CombatArena.DesiredDirection(new Vector2(0f, 1f), 0f).IsEqualApprox(new Vector3(0f, 0f, -1f)),
			"W at yaw 0 moves toward -Z");
		c.Check(CombatArena.DesiredDirection(new Vector2(1f, 0f), 0f).IsEqualApprox(new Vector3(1f, 0f, 0f)),
			"D at yaw 0 moves toward +X");
		c.Check(CombatArena.DesiredDirection(new Vector2(0f, 1f), Mathf.Pi / 2f)
				.IsEqualApprox(new Vector3(-1f, 0f, 0f)),
			"camera-relative movement follows the camera yaw");
		c.Check(Mathf.IsEqualApprox(CombatArena.DesiredDirection(new Vector2(1f, 1f), 0f).Length(), 1f),
			"diagonal movement is normalised");

		var clamped = CombatArena.ClampToArena(new Vector3(50f, 0f, -50f));
		c.Check(clamped.X <= CombatArena.HalfExtent && clamped.Z >= -CombatArena.HalfExtent,
			"movement is clamped inside the arena");
		c.Check(Mathf.IsEqualApprox(CombatArena.ClampToArena(new Vector3(0f, 0f, 0f)).Length(), 0f),
			"the arena centre is unchanged");

		var start = new Vector3(-3f, 0f, 0f);
		var rooted = CombatArena.MoveStep(start, Vector3.Right, 4f, 0f, 0.5f);
		c.Check(rooted.IsEqualApprox(start), "a rooted commitment cannot move");
		var moving = CombatArena.MoveStep(start, Vector3.Right, 4f, 1f, 0.5f);
		c.Check(moving.IsEqualApprox(new Vector3(-1f, 0f, 0f)), "a free step moves speed times time");
		var slowed = CombatArena.MoveStep(start, Vector3.Right, 4f, CombatModel.RecoveryMoveScale, 0.5f);
		c.Check(slowed.IsEqualApprox(new Vector3(-1.8f, 0f, 0f)), "recovery moves at the recovery scale");

		c.Check(Mathf.IsEqualApprox(CombatArena.YawTowards(Vector3.Zero, new Vector3(0f, 0f, -3f)), 0f),
			"yaw toward -Z is zero");
		c.Check(Mathf.IsEqualApprox(
				CombatArena.ShortestAngleDelta(3.0f, -3.0f), Mathf.Wrap(-6f, -Mathf.Pi, Mathf.Pi)),
			"angle deltas wrap across the seam");

		c.Check(CombatArena.TryGroundPoint(new Vector3(0f, 4f, 0f), new Vector3(0f, -1f, 0f), 0f, out var point)
				&& point.IsEqualApprox(Vector3.Zero), "a downward ray finds the floor");
		c.Check(!CombatArena.TryGroundPoint(new Vector3(0f, 4f, 0f), new Vector3(0f, 1f, 0f), 0f, out _),
			"an upward ray misses the floor");

		// Range and cones are XZ rules: height does not change what the model sees.
		c.Check(CombatModel.HitsTarget("basic_attack", Vector3.Right, new Vector3(1.6f, 0f, 0f)),
			"a target on the ground is in range");
		c.Check(CombatModel.HitsTarget("basic_attack", Vector3.Right, new Vector3(1.6f, 4f, 0f)),
			"vertical offset does not change hit geometry (XZ rules)");
		c.Check(!CombatModel.HitsTarget("basic_attack", Vector3.Right, new Vector3(0f, 0f, -1.6f)),
			"a target directly behind is out of the cone");
		c.Check(CombatModel.IsInBlockCone(CombatArena.ForwardFromYaw(Mathf.Pi), new Vector3(0f, 2f, 3f)),
			"the block cone works after a camera turn");
	}
}
