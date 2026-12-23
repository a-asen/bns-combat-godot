using Godot;

namespace BnsCombat3D;

/// <summary>
/// Small, testable helpers for the 3D slice's XZ plane math and bounds.
/// Everything here is pure: no nodes and no input polling.
/// </summary>
public static class CombatArena
{
	public const float HalfExtent = 7.0f;      // 14 m x 14 m floor
	public const float PlayerRadius = 0.4f;

	/// <summary>Drops Y so range and cones are measured on the ground plane.</summary>
	public static Vector3 Flat(Vector3 value) => new(value.X, 0f, value.Z);

	public static float FlatLength(Vector3 value) => Flat(value).Length();

	/// <summary>Godot's yaw convention: at yaw 0 a rotated node looks down -Z.</summary>
	public static Vector3 ForwardFromYaw(float yaw) => new(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));

	public static Vector3 RightFromYaw(float yaw) => new(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));

	/// <summary>Right vector for an arbitrary forward direction on the XZ plane.</summary>
	public static Vector3 RightOf(Vector3 forward)
	{
		var flat = Flat(forward);
		return flat.LengthSquared() < 0.000001f ? Vector3.Right : new Vector3(-flat.Z, 0f, flat.X).Normalized();
	}

	/// <summary>Camera-relative move direction from WASD input (x = right, y = forward).</summary>
	public static Vector3 DesiredDirection(Vector2 input, float cameraYaw)
	{
		if (input.LengthSquared() < 0.000001f)
		{
			return Vector3.Zero;
		}

		var direction = (RightFromYaw(cameraYaw) * input.X) + (ForwardFromYaw(cameraYaw) * input.Y);
		return direction.LengthSquared() < 0.000001f ? Vector3.Zero : direction.Normalized();
	}

	public static Vector3 ClampToArena(Vector3 position, float radius = PlayerRadius)
	{
		var limit = HalfExtent - radius;
		return new Vector3(Mathf.Clamp(position.X, -limit, limit), position.Y, Mathf.Clamp(position.Z, -limit, limit));
	}

	/// <summary>One clamped movement step; scale comes from the combat commitment.</summary>
	public static Vector3 MoveStep(Vector3 position, Vector3 direction, float speed, float scale, float delta)
	{
		var next = position + (Flat(direction) * speed * scale * delta);
		return ClampToArena(next);
	}

	public static float YawTowards(Vector3 from, Vector3 to)
	{
		var flat = Flat(to - from);
		return flat.LengthSquared() < 0.000001f ? 0f : Mathf.Atan2(-flat.X, -flat.Z);
	}

	public static float ShortestAngleDelta(float from, float to)
	{
		var delta = Mathf.Wrap(to - from, -Mathf.Pi, Mathf.Pi);
		return delta;
	}

	/// <summary>Point on the ground plane under a screen ray (used for 3D aim).</summary>
	public static bool TryGroundPoint(Vector3 rayOrigin, Vector3 rayDirection, float planeY, out Vector3 point)
	{
		point = Vector3.Zero;
		if (Mathf.Abs(rayDirection.Y) < 0.0001f)
		{
			return false;
		}

		var t = (planeY - rayOrigin.Y) / rayDirection.Y;
		if (t <= 0f)
		{
			return false;
		}

		point = rayOrigin + (rayDirection * t);
		return true;
	}
}
