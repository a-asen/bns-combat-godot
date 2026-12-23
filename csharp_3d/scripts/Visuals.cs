using Godot;

namespace BnsCombat3D;

/// <summary>
/// Procedural mesh/material helpers: no external art assets are used.
/// </summary>
public static class Visuals
{
	public static StandardMaterial3D MakeMaterial(Color color, bool unshaded = false, bool transparent = false)
	{
		var material = new StandardMaterial3D
		{
			AlbedoColor = color,
			ShadingMode = unshaded
				? BaseMaterial3D.ShadingModeEnum.Unshaded
				: BaseMaterial3D.ShadingModeEnum.PerPixel,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};

		if (transparent)
		{
			material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
			material.NoDepthTest = false;
		}

		return material;
	}

	/// <summary>
	/// Ground fan centred on local -Z (Godot forward). The mesh lies on the XZ
	/// plane so a MeshInstance3D can be rotated by yaw to point it at anything.
	/// </summary>
	public static ArrayMesh BuildGroundFan(float radius, float halfAngleDegrees, int segments = 28)
	{
		var halfAngle = Mathf.DegToRad(Mathf.Min(halfAngleDegrees, 180f));
		var surface = new SurfaceTool();
		surface.Begin(Mesh.PrimitiveType.Triangles);
		for (var i = 0; i < segments; i++)
		{
			var a0 = -halfAngle + (2f * halfAngle * i / segments);
			var a1 = -halfAngle + (2f * halfAngle * (i + 1) / segments);
			var p0 = new Vector3(Mathf.Sin(a0) * radius, 0f, -Mathf.Cos(a0) * radius);
			var p1 = new Vector3(Mathf.Sin(a1) * radius, 0f, -Mathf.Cos(a1) * radius);
			AddVertex(surface, Vector3.Zero);
			AddVertex(surface, p0);
			AddVertex(surface, p1);
		}

		return surface.Commit();
	}

	/// <summary>
	/// Curved strip on the XZ plane used for slash trails: a thin band between two
	/// radii spanning the given half-angle around local -Z.
	/// </summary>
	public static ArrayMesh BuildArcRibbon(float innerRadius, float outerRadius, float halfAngleDegrees, int segments = 24)
	{
		var halfAngle = Mathf.DegToRad(Mathf.Min(halfAngleDegrees, 180f));
		var surface = new SurfaceTool();
		surface.Begin(Mesh.PrimitiveType.Triangles);
		for (var i = 0; i < segments; i++)
		{
			var a0 = -halfAngle + (2f * halfAngle * i / segments);
			var a1 = -halfAngle + (2f * halfAngle * (i + 1) / segments);
			var inner0 = new Vector3(Mathf.Sin(a0) * innerRadius, 0f, -Mathf.Cos(a0) * innerRadius);
			var inner1 = new Vector3(Mathf.Sin(a1) * innerRadius, 0f, -Mathf.Cos(a1) * innerRadius);
			var outer0 = new Vector3(Mathf.Sin(a0) * outerRadius, 0f, -Mathf.Cos(a0) * outerRadius);
			var outer1 = new Vector3(Mathf.Sin(a1) * outerRadius, 0f, -Mathf.Cos(a1) * outerRadius);
			AddVertex(surface, inner0);
			AddVertex(surface, outer0);
			AddVertex(surface, outer1);
			AddVertex(surface, inner0);
			AddVertex(surface, outer1);
			AddVertex(surface, inner1);
		}

		return surface.Commit();
	}

	private static void AddVertex(SurfaceTool surface, Vector3 vertex)
	{
		surface.SetNormal(Vector3.Up);
		surface.SetUV(new Vector2(vertex.X, vertex.Z));
		surface.AddVertex(vertex);
	}

	public static MeshInstance3D MakeMesh(string name, Mesh mesh, Material material, Vector3 position)
	{
		var instance = new MeshInstance3D
		{
			Name = name,
			Mesh = mesh,
			MaterialOverride = material,
			Position = position,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
		};
		return instance;
	}

	public static BoxMesh Box(float x, float y, float z) => new() { Size = new Vector3(x, y, z) };

	public static CapsuleMesh Capsule(float radius, float height) =>
		new() { Radius = radius, Height = height, RadialSegments = 16, Rings = 8 };

	public static SphereMesh Sphere(float radius) =>
		new() { Radius = radius, Height = radius * 2f, RadialSegments = 16, Rings = 8 };

	public static TorusMesh Ring() => new()
	{
		InnerRadius = 0.82f,
		OuterRadius = 1.0f,
		Rings = 32,
		RingSegments = 12,
	};
}
