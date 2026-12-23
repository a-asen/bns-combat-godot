using Godot;

namespace BnsCombat3D;

/// <summary>
/// Pooled procedural combat effects: slash trail, thrust beam, expanding rings
/// (shockwave / dust / break burst) and the grab tether. Every effect owns its
/// own lifetime and hides itself when it expires, so nothing lingers on screen.
/// </summary>
public partial class CombatFx : Node3D
{
	private const int RingCount = 4;

	private readonly MeshInstance3D[] _rings = new MeshInstance3D[RingCount];
	private readonly StandardMaterial3D[] _ringMaterials = new StandardMaterial3D[RingCount];
	private readonly float[] _ringLife = new float[RingCount];
	private readonly float[] _ringDuration = new float[RingCount];
	private readonly float[] _ringRadius = new float[RingCount];
	private int _nextRing;

	private MeshInstance3D _slash;
	private StandardMaterial3D _slashMaterial;
	private float _slashLife;
	private float _slashDuration;

	private MeshInstance3D _thrust;
	private StandardMaterial3D _thrustMaterial;
	private float _thrustLife;
	private float _thrustDuration;
	private float _thrustLength;
	private Vector3 _thrustFrom;
	private Vector3 _thrustDirection = Vector3.Forward;

	private MeshInstance3D _fistTrail;
	private StandardMaterial3D _fistTrailMaterial;
	private float _fistLife;
	private float _fistDuration;

	private MeshInstance3D _sweepArc;
	private StandardMaterial3D _sweepArcMaterial;
	private float _sweepLife;
	private float _sweepDuration;

	private MeshInstance3D _deflect;
	private StandardMaterial3D _deflectMaterial;
	private float _deflectLife;
	private float _deflectDuration;

	private Node3D _tetherRoot;
	private MeshInstance3D _tetherBeam;
	private StandardMaterial3D _tetherMaterial;

	public bool SlashVisible => _slash != null && _slash.Visible;
	public bool ThrustVisible => _thrust != null && _thrust.Visible;
	public bool DeflectVisible => _deflect != null && _deflect.Visible;
	public bool FistTrailVisible => _fistTrail != null && _fistTrail.Visible;
	public bool SweepArcVisible => _sweepArc != null && _sweepArc.Visible;
	public bool TetherVisible => _tetherRoot != null && _tetherRoot.Visible;
	public bool AnyRingVisible
	{
		get
		{
			foreach (var ring in _rings)
			{
				if (ring != null && ring.Visible)
				{
					return true;
				}
			}

			return false;
		}
	}

	/// <summary>Builds the effect nodes. Call before adding the node to the tree.</summary>
	public CombatFx Build()
	{
		_slashMaterial = Visuals.MakeMaterial(new Color(1f, 0.92f, 0.55f, 0.0f), unshaded: true, transparent: true);
		_slash = Visuals.MakeMesh("SlashTrail", Visuals.BuildArcRibbon(0.55f, 1.35f, 68f), _slashMaterial, Vector3.Zero);
		_slash.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_slash.Visible = false;
		AddChild(_slash);

		_fistTrailMaterial = Visuals.MakeMaterial(new Color(0.8f, 0.95f, 1f, 0f), unshaded: true, transparent: true);
		_fistTrail = Visuals.MakeMesh("FistTrail", Visuals.Box(0.1f, 0.1f, 0.8f), _fistTrailMaterial, Vector3.Zero);
		_fistTrail.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_fistTrail.Visible = false;
		AddChild(_fistTrail);

		_sweepArcMaterial = Visuals.MakeMaterial(new Color(1f, 0.88f, 0.6f, 0f), unshaded: true, transparent: true);
		_sweepArc = Visuals.MakeMesh("SweepArc", Visuals.BuildArcRibbon(0.7f, 1.7f, 55f), _sweepArcMaterial, Vector3.Zero);
		_sweepArc.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_sweepArc.Visible = false;
		AddChild(_sweepArc);

		_deflectMaterial = Visuals.MakeMaterial(new Color(0.5f, 0.95f, 1f, 0f), unshaded: true, transparent: true);
		_deflect = Visuals.MakeMesh("DeflectArc", Visuals.BuildArcRibbon(0.55f, 1.25f, 55f), _deflectMaterial, Vector3.Zero);
		_deflect.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_deflect.Visible = false;
		AddChild(_deflect);

		_thrustMaterial = Visuals.MakeMaterial(new Color(0.45f, 0.95f, 1f, 0f), unshaded: true, transparent: true);
		_thrust = Visuals.MakeMesh("ThrustLine", Visuals.Box(0.14f, 0.14f, 1f), _thrustMaterial, Vector3.Zero);
		_thrust.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_thrust.Visible = false;
		AddChild(_thrust);

		for (var i = 0; i < RingCount; i++)
		{
			_ringMaterials[i] = Visuals.MakeMaterial(Colors.White, unshaded: true, transparent: true);
			_rings[i] = Visuals.MakeMesh($"Ring{i}", Visuals.Ring(), _ringMaterials[i], Vector3.Zero);
			_rings[i].CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
			_rings[i].Visible = false;
			AddChild(_rings[i]);
		}

		_tetherRoot = new Node3D { Name = "Tether" };
		AddChild(_tetherRoot);
		_tetherMaterial = Visuals.MakeMaterial(new Color(0.78f, 0.42f, 1f, 0.85f), unshaded: true, transparent: true);
		_tetherBeam = Visuals.MakeMesh("TetherBeam", new CylinderMesh
			{
				TopRadius = 0.045f,
				BottomRadius = 0.045f,
				Height = 1f,
				RadialSegments = 8,
			},
			_tetherMaterial, Vector3.Zero);
		_tetherBeam.Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f);
		_tetherBeam.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_tetherRoot.AddChild(_tetherBeam);
		_tetherRoot.Visible = false;

		ResetAll();
		return this;
	}

	public void ResetAll()
	{
		for (var i = 0; i < RingCount; i++)
		{
			_ringLife[i] = 0f;
			if (_rings[i] != null)
			{
				_rings[i].Visible = false;
				_rings[i].Scale = Vector3.One;
			}
		}

		_slashLife = 0f;
		_thrustLife = 0f;
		_deflectLife = 0f;
		_fistLife = 0f;
		_sweepLife = 0f;
		if (_fistTrail != null)
		{
			_fistTrail.Visible = false;
		}

		if (_sweepArc != null)
		{
			_sweepArc.Visible = false;
		}

		if (_deflect != null)
		{
			_deflect.Visible = false;
		}

		if (_slash != null)
		{
			_slash.Visible = false;
		}

		if (_thrust != null)
		{
			_thrust.Visible = false;
		}

		if (_tetherRoot != null)
		{
			_tetherRoot.Visible = false;
		}
	}

	/// <summary>Expanding ground ring used for shockwaves, dust and break bursts.</summary>
	public void SpawnRing(Vector3 at, Color color, float maxRadius, float duration, float y = 0.05f)
	{
		var slot = _nextRing;
		_nextRing = (_nextRing + 1) % RingCount;
		_ringLife[slot] = Mathf.Max(0.05f, duration);
		_ringDuration[slot] = _ringLife[slot];
		_ringRadius[slot] = Mathf.Max(0.2f, maxRadius);
		var ring = _rings[slot];
		ring.Position = new Vector3(at.X, y, at.Z);
		ring.Scale = new Vector3(0.15f, 1f, 0.15f);
		ring.Visible = true;
		_ringMaterials[slot].AlbedoColor = new Color(color.R, color.G, color.B, 0.85f);
	}

	/// <summary>Weapon arc that follows a broad slash at chest height.</summary>
	public void SpawnSlash(Vector3 at, float yaw, Color color, float duration)
	{
		_slashLife = Mathf.Max(0.05f, duration);
		_slashDuration = _slashLife;
		_slash.Position = new Vector3(at.X, at.Y + 1.05f, at.Z);
		_slash.Rotation = new Vector3(0.18f, yaw, -0.5f);
		_slash.Scale = new Vector3(0.75f, 1f, 0.75f);
		_slash.Visible = true;
		_slashMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.55f);
	}

	/// <summary>Narrow beam for a lunging thrust.</summary>
	public void SpawnThrust(Vector3 from, Vector3 direction, float length, Color color, float duration)
	{
		var dir = CombatArena.Flat(direction);
		if (dir.LengthSquared() < 0.0001f)
		{
			dir = Vector3.Forward;
		}

		_thrustLife = Mathf.Max(0.05f, duration);
		_thrustDuration = _thrustLife;
		_thrustLength = Mathf.Clamp(length, 0.4f, 4f);
		_thrustFrom = from;
		_thrustDirection = dir.Normalized();
		_thrust.Visible = true;
		_thrustMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.65f);
		UpdateThrustTransform(0.35f);
	}

	/// <summary>Short straight-punch trail, offset to the jabbing side.</summary>
	public void SpawnFistTrail(Vector3 from, Vector3 direction, int side, Color color, float duration)
	{
		var dir = CombatArena.Flat(direction);
		if (dir.LengthSquared() < 0.0001f)
		{
			dir = Vector3.Forward;
		}

		var yaw = CombatArena.YawTowards(Vector3.Zero, dir);
		var right = CombatArena.RightOf(dir);
		_fistLife = Mathf.Max(0.05f, duration);
		_fistDuration = _fistLife;
		_fistTrail.Position = from + (right * (side == 0 ? -0.22f : 0.22f)) + (dir.Normalized() * 0.35f);
		_fistTrail.Rotation = new Vector3(0f, yaw, 0f);
		_fistTrail.Scale = new Vector3(1f, 1f, 0.6f);
		_fistTrail.Visible = true;
		_fistTrailMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.55f);
	}

	/// <summary>Low ground arc for the Key 3 sweep kick.</summary>
	public void SpawnSweepArc(Vector3 at, float yaw, Color color, float duration)
	{
		_sweepLife = Mathf.Max(0.05f, duration);
		_sweepDuration = _sweepLife;
		_sweepArc.Position = new Vector3(at.X, 0.16f, at.Z);
		_sweepArc.Rotation = new Vector3(0f, yaw, 0f);
		_sweepArc.Scale = new Vector3(0.8f, 1f, 0.8f);
		_sweepArc.Visible = true;
		_sweepArcMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.6f);
	}

	/// <summary>
	/// Block deflection: a curved spark arc across the incoming direction, drawn
	/// at chest height and centred on the attacker. Presentation only.
	/// </summary>
	public void SpawnDeflect(Vector3 at, Vector3 incomingDirection, Color color, float duration)
	{
		_deflectLife = Mathf.Max(0.05f, duration);
		_deflectDuration = _deflectLife;
		_deflect.Position = new Vector3(at.X, at.Y + 1.05f, at.Z);
		var yaw = CombatArena.YawTowards(Vector3.Zero, incomingDirection);
		_deflect.Rotation = new Vector3(0.12f, yaw, -0.9f);
		_deflect.Scale = new Vector3(0.9f, 1f, 0.9f);
		_deflect.Visible = true;
		_deflectMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.85f);
	}

	/// <summary>Continuous beam between two points while a grab holds.</summary>
	public void ShowTether(Vector3 from, Vector3 to)
	{
		var delta = to - from;
		var length = Mathf.Max(0.05f, delta.Length());
		_tetherRoot.Visible = true;
		var mid = (from + to) * 0.5f;
		var dir = delta.LengthSquared() > 0.0001f ? delta.Normalized() : Vector3.Forward;
		// LookAtFromPosition works even before the node enters the tree.
		_tetherRoot.LookAtFromPosition(mid, mid + dir, Vector3.Up);
		_tetherBeam.Scale = new Vector3(1f, length, 1f);
		_tetherMaterial.AlbedoColor = new Color(0.78f, 0.42f, 1f, 0.85f);
	}

	public void HideTether()
	{
		if (_tetherRoot != null)
		{
			_tetherRoot.Visible = false;
		}
	}

	public void Tick(float dt)
	{
		for (var i = 0; i < RingCount; i++)
		{
			if (_ringLife[i] <= 0f)
			{
				continue;
			}

			_ringLife[i] -= dt;
			var ring = _rings[i];
			if (_ringLife[i] <= 0f)
			{
				ring.Visible = false;
				continue;
			}

			var progress = 1f - (_ringLife[i] / _ringDuration[i]);
			var eased = Animation.Smooth(progress);
			var radius = Mathf.Lerp(0.15f, _ringRadius[i], eased);
			ring.Scale = new Vector3(radius, 1f, radius);
			var color = _ringMaterials[i].AlbedoColor;
			_ringMaterials[i].AlbedoColor = new Color(color.R, color.G, color.B, 0.85f * (1f - progress));
		}

		if (_slashLife > 0f)
		{
			_slashLife -= dt;
			if (_slashLife <= 0f)
			{
				_slash.Visible = false;
			}
			else
			{
				var progress = 1f - (_slashLife / _slashDuration);
				var eased = Animation.Smooth(progress);
				var scale = Mathf.Lerp(0.75f, 1.3f, eased);
				_slash.Scale = new Vector3(scale, 1f, scale);
				_slash.Rotation = new Vector3(0.18f, _slash.Rotation.Y + (dt * 5.5f), -0.5f);
				var color = _slashMaterial.AlbedoColor;
				_slashMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.55f * (1f - eased));
			}
		}

		if (_fistLife > 0f)
		{
			_fistLife -= dt;
			if (_fistLife <= 0f)
			{
				_fistTrail.Visible = false;
			}
			else
			{
				var progress = 1f - (_fistLife / _fistDuration);
				var scale = Mathf.Lerp(0.6f, 1.3f, Animation.Smooth(progress));
				_fistTrail.Scale = new Vector3(1f, 1f, scale);
				var color = _fistTrailMaterial.AlbedoColor;
				_fistTrailMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.55f * (1f - progress));
			}
		}

		if (_sweepLife > 0f)
		{
			_sweepLife -= dt;
			if (_sweepLife <= 0f)
			{
				_sweepArc.Visible = false;
			}
			else
			{
				var progress = 1f - (_sweepLife / _sweepDuration);
				var eased = Animation.Smooth(progress);
				var scale = Mathf.Lerp(0.8f, 1.35f, eased);
				_sweepArc.Scale = new Vector3(scale, 1f, scale);
				_sweepArc.Rotation = new Vector3(0f, _sweepArc.Rotation.Y + (dt * 4.5f), 0f);
				var color = _sweepArcMaterial.AlbedoColor;
				_sweepArcMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.6f * (1f - eased));
			}
		}

		if (_deflectLife > 0f)
		{
			_deflectLife -= dt;
			if (_deflectLife <= 0f)
			{
				_deflect.Visible = false;
			}
			else
			{
				var progress = 1f - (_deflectLife / _deflectDuration);
				var eased = Animation.Smooth(progress);
				var scale = Mathf.Lerp(0.9f, 1.35f, eased);
				_deflect.Scale = new Vector3(scale, 1f, scale);
				var color = _deflectMaterial.AlbedoColor;
				_deflectMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.85f * (1f - eased));
			}
		}

		if (_thrustLife > 0f)
		{
			_thrustLife -= dt;
			if (_thrustLife <= 0f)
			{
				_thrust.Visible = false;
			}
			else
			{
				var progress = 1f - (_thrustLife / _thrustDuration);
				UpdateThrustTransform(Animation.Smooth(Mathf.Min(1f, progress * 2.2f)));
				var color = _thrustMaterial.AlbedoColor;
				_thrustMaterial.AlbedoColor = new Color(color.R, color.G, color.B, 0.65f * (1f - progress));
			}
		}
	}

	private void UpdateThrustTransform(float extend)
	{
		var length = _thrustLength * Mathf.Clamp(extend, 0.05f, 1f);
		var mid = _thrustFrom + (_thrustDirection * (length * 0.5f));
		_thrust.Position = mid;
		if (_thrustDirection.LengthSquared() > 0.0001f)
		{
			_thrust.Rotation = new Vector3(0f, CombatArena.YawTowards(Vector3.Zero, _thrustDirection), 0f);
		}

		_thrust.Scale = new Vector3(1f, 1f, Mathf.Max(0.05f, length));
	}
}
