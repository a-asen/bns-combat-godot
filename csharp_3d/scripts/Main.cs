using Godot;

namespace BnsCombat3D;

/// <summary>
/// Third-person 3D vertical slice. The scene owns positions and presentation;
/// every combat decision comes from <see cref="CombatModel"/>.
/// </summary>
public partial class Main : Node3D
{
	public const float MoveSpeed = 4.6f;
	public const float DodgeSpeed = 10.5f;
	public const float DashSpeed = 13.5f;
	public const float MouseSensitivity = 0.0032f;
	public const float BodyHeight = 0.9f;
	public const float AirborneLift = 1.35f;

	public CombatModel Model { get; } = new();
	public Vector3 PlayerPos { get; set; } = new(-3.2f, 0f, 0f);
	public Vector3 DummyPos { get; set; } = new(0.2f, 0f, 0f);
	public string Message { get; private set; } = "";

	private Camera3D _camera;
	private Node3D _cameraRig;
	private Node3D _playerRoot;
	private Node3D _playerBodyRoot;
	private Node3D _weaponPivot;
	private MeshInstance3D _playerBody;
	private MeshInstance3D _blockShield;
	private MeshInstance3D _blockFan;
	private MeshInstance3D _swingArc;
	private MeshInstance3D _telegraph;
	private MeshInstance3D _dummyBody;
	private MeshInstance3D _dummyShadow;
	private Label3D _dummyLabel;
	private Label3D _tellLabel;
	private StandardMaterial3D _playerMaterial;
	private StandardMaterial3D _dummyMaterial;
	private StandardMaterial3D _shieldMaterial;
	private StandardMaterial3D _swingMaterial;
	private StandardMaterial3D _telegraphMaterial;
	private StandardMaterial3D _blockFanMaterial;
	private Hud _hud;

	private float _cameraYaw;
	private float _cameraPitch = -0.22f;
	private bool _softLock;
	private Vector3 _dodgeDir = Vector3.Forward;
	private Vector3 _dashDir = Vector3.Forward;
	private float _dummyTimer = 0.9f;
	private string _dummyState = "idle";
	private int _attackIndex;
	private float _dummyFlash;
	private float _playerFlash;
	private float _blockFlash;
	private string _swingArcAction = "";
	private string _telegraphCacheKey = "";
	private float _airborneLift;

	public override void _Ready()
	{
		SetupInput();
		BuildWorld();
		ResetFight();
		Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
		{
			_cameraYaw -= motion.Relative.X * MouseSensitivity;
			_cameraPitch = Mathf.Clamp(_cameraPitch - (motion.Relative.Y * MouseSensitivity), -0.55f, 0.35f);
		}
	}

	public override void _Process(double delta)
	{
		var dt = (float)delta;
		if (Input.IsActionJustPressed("reset"))
		{
			ResetFight();
			return;
		}

		if (Input.IsActionJustPressed("ui_cancel"))
		{
			GetTree().Quit();
			return;
		}

		var serial = Model.EventSerial;
		Model.Tick(dt);
		if (Model.EventSerial != serial)
		{
			ShowResult(new CombatResult { Ok = true, Event = Model.LastEvent });
		}

		if (Model.HasPendingHit())
		{
			ShowResult(Model.ResolveAttack(DummyPos - PlayerPos));
		}

		if (Model.HasEnemyHit() && Model.PlayerHp > 0 && Model.DummyHp > 0)
		{
			var blockFacing = CombatModel.IsInBlockCone(FacingDirection(), DummyPos - PlayerPos);
			var result = Model.ResolveEnemyAttack(PlayerPos - DummyPos, blockFacing);
			ShowResult(result);
			if (result.Event is "hit" or "knockdown" or "grabbed" or "defeat")
			{
				_playerFlash = 0.2f;
			}
		}

		_dummyFlash = Mathf.Max(0f, _dummyFlash - dt);
		_playerFlash = Mathf.Max(0f, _playerFlash - dt);
		_blockFlash = Mathf.Max(0f, _blockFlash - dt);

		if (Model.PlayerHp > 0 && Model.DummyHp > 0)
		{
			HandlePlayerInput(dt);
			UpdateDummy(dt);
		}
		else
		{
			Model.SetBlocking(false);
		}

		UpdatePresentation(dt);
		_hud.Message = Message;
		_hud.QueueRedraw();
	}

	// --- input --------------------------------------------------------------

	private Vector3 FacingDirection()
	{
		var yaw = _softLock ? CombatArena.YawTowards(PlayerPos, DummyPos) : _cameraYaw;
		return CombatArena.ForwardFromYaw(yaw);
	}

	private void HandlePlayerInput(float dt)
	{
		_softLock = Input.IsActionPressed("soft_lock");
		var input = new Vector2(
			Input.GetAxis("move_left", "move_right"),
			Input.GetAxis("move_down", "move_up"));
		var direction = CombatArena.DesiredDirection(input, _cameraYaw);
		var facing = FacingDirection();

		if (Model.IsDodging())
		{
			PlayerPos = CombatArena.ClampToArena(PlayerPos + (_dodgeDir * DodgeSpeed * dt));
		}
		else if (Model.IsDashing())
		{
			PlayerPos = CombatArena.ClampToArena(PlayerPos + (_dashDir * DashSpeed * dt));
		}
		else
		{
			var scale = Model.MoveScale();
			if (direction != Vector3.Zero)
			{
				PlayerPos = CombatArena.MoveStep(PlayerPos, direction, MoveSpeed, scale, dt);
			}
		}

		Model.SetBlocking(Input.IsActionPressed("secondary"));

		if (Input.IsActionJustPressed("switch_stance"))
		{
			ShowResult(Model.SwitchStance());
		}

		if (Input.IsActionJustPressed("dodge"))
		{
			var result = Model.TryDodge();
			if (result.Ok)
			{
				_dodgeDir = direction != Vector3.Zero ? direction : facing;
			}

			ShowResult(result);
		}

		if (Input.IsActionJustPressed("dash"))
		{
			var result = Model.TryDash();
			if (result.Ok)
			{
				_dashDir = direction != Vector3.Zero ? direction : facing;
			}

			ShowResult(result);
		}

		if (Input.IsActionJustPressed("primary"))
		{
			ShowResult(Model.TryBasicAttack(facing));
		}

		if (Input.IsActionJustPressed("secondary") && Model.Stance == Stance.Flow)
		{
			ShowResult(Model.TrySpender(facing));
		}

		if (Input.IsActionJustPressed("grab"))
		{
			ShowResult(Model.TryGrab(facing));
		}

		if (Input.IsActionJustPressed("launcher"))
		{
			ShowResult(Model.TryLauncher(facing));
		}

		if (Input.IsActionJustPressed("context"))
		{
			var result = Model.TryContext(facing);
			ShowResult(result);
			if (result.Ok && result.Event == "riposte_started")
			{
				InterruptDummy();
			}
		}
	}

	// --- dummy AI -----------------------------------------------------------

	private void UpdateDummy(float dt)
	{
		if (Model.KnockedDown)
		{
			return;
		}

		if (Model.TargetControlLeft > 0f)
		{
			_dummyState = "controlled";
			return;
		}

		if (Model.EnemyPhase.Length > 0)
		{
			_dummyState = "attack";
			return;
		}

		if (_dummyState == "controlled")
		{
			// Target control ended (throw, launcher window or aerial finish).
			_dummyState = "recover";
			_dummyTimer = 0.8f;
			return;
		}

		if (_dummyState == "attack")
		{
			_dummyState = "idle";
			_dummyTimer = 0.35f;
		}

		if (Model.Grabbed)
		{
			_dummyState = "recover";
			_dummyTimer = 0.9f;
			return;
		}

		switch (_dummyState)
		{
			case "idle":
				_dummyTimer -= dt;
				if (_dummyTimer <= 0f)
				{
					BeginDummyAttack();
				}

				break;
			case "recover":
			case "stagger":
				_dummyTimer -= dt;
				if (_dummyTimer <= 0f)
				{
					_dummyState = "idle";
					_dummyTimer = 0.75f;
				}

				break;
		}
	}

	private void BeginDummyAttack()
	{
		var kind = (AttackKind)(_attackIndex % 4);
		Message = kind switch
		{
			AttackKind.Blockable => "Yellow tell: get in front and hold RMB in Guard.",
			AttackKind.Counterable => "Cyan tell: press E during the riposte window.",
			AttackKind.Unblockable => "Red tell: dodge with Space or step out of the cone.",
			_ => "Purple tell: grabs ignore block. Dodge or step out.",
		};
		Model.BeginEnemyAttack(kind, PlayerPos - DummyPos);
		_attackIndex++;
		_dummyState = "attack";
	}

	private void InterruptDummy()
	{
		Model.CancelEnemyAttack();
		_dummyState = "stagger";
		_dummyTimer = 1.1f;
	}

	// --- presentation -------------------------------------------------------

	private void UpdatePresentation(float dt)
	{
		var facingYaw = CombatArena.YawTowards(Vector3.Zero, FacingDirection());
		_playerRoot.Position = PlayerPos;
		_playerRoot.Rotation = new Vector3(0f, facingYaw, 0f);

		var lunge = 0f;
		var weaponSwing = 0f;
		if (Model.CommitAction.Length > 0)
		{
			var ratio = Model.CommitPhaseRatio();
			switch (Model.CommitPhase)
			{
				case CombatModel.PhaseStartup:
					lunge = -0.08f * ratio;
					weaponSwing = Mathf.Lerp(0f, 0.9f, ratio);
					break;
				case CombatModel.PhaseActive:
					lunge = 0.25f * ratio;
					weaponSwing = Mathf.Lerp(0.9f, -0.9f, ratio);
					break;
				case CombatModel.PhaseRecovery:
					lunge = 0.12f * (1f - ratio);
					weaponSwing = Mathf.Lerp(-0.9f, 0f, ratio);
					break;
			}
		}

		_playerBodyRoot.Position = new Vector3(0f, BodyHeight, -lunge);
		_weaponPivot.Rotation = new Vector3(-0.3f, weaponSwing, 0.25f);

		var playerColor = Model.Stance == Stance.Guard
			? new Color(0.25f, 0.55f, 1.0f)
			: new Color(0.25f, 0.85f, 0.55f);
		if (Model.KnockedDown)
		{
			playerColor = new Color(0.55f, 0.55f, 0.6f);
		}
		else if (Model.Grabbed)
		{
			playerColor = new Color(0.6f, 0.4f, 0.95f);
		}

		if (_playerFlash > 0f)
		{
			playerColor = Colors.White;
		}

		_playerMaterial.AlbedoColor = playerColor;

		var shieldVisible = Model.Blocking;
		_blockShield.Visible = shieldVisible;
		_blockFan.Visible = shieldVisible;
		if (shieldVisible)
		{
			var ratio = Model.BlockRatio();
			_blockShield.Scale = new Vector3(0.65f + (0.35f * ratio), 1f, 1f);
			_shieldMaterial.AlbedoColor = new Color(0.2f, 0.65f, 1f, 0.35f + (0.55f * ratio));
		}

		// The arc lives at the player's feet in both of its uses (committed swing
		// and the block-spent flash), so place it once before either branch.
		_swingArc.Position = PlayerPos + new Vector3(0f, 0.02f, 0f);
		if (_blockFlash > 0f)
		{
			_swingMaterial.AlbedoColor = new Color(1f, 0.45f, 0.4f, _blockFlash);
			_swingArc.Visible = true;
			_swingArc.Rotation = new Vector3(0f, facingYaw, 0f);
		}
		else if (Model.IsBusy())
		{
			if (_swingArcAction != Model.CommitAction)
			{
				RebuildSwingArc();
			}

			_swingArc.Visible = true;
			_swingArc.Rotation = new Vector3(0f, CombatArena.YawTowards(Vector3.Zero, Model.CommitDirection), 0f);
			var alpha = Model.CommitPhase == CombatModel.PhaseActive ? 0.4f : 0.18f;
			_swingMaterial.AlbedoColor = new Color(1f, 0.95f, 0.7f, alpha);
		}
		else
		{
			_swingArc.Visible = false;
		}

		UpdateTelegraph();

		_airborneLift = Mathf.Lerp(_airborneLift, Model.TargetAirborne ? AirborneLift : 0f, Mathf.Min(1f, dt * 12f));
		_dummyRoot.Position = DummyPos + new Vector3(0f, _airborneLift, 0f);
		var dummyYaw = Model.EnemyPhase.Length > 0
			? CombatArena.YawTowards(Vector3.Zero, Model.EnemyDirection)
			: CombatArena.YawTowards(DummyPos, PlayerPos);
		_dummyRoot.Rotation = new Vector3(0f, dummyYaw, 0f);

		var dummyColor = new Color(0.85f, 0.32f, 0.25f);
		if (_dummyState is "stagger" or "controlled" || Model.TargetControlKind.Length > 0)
		{
			dummyColor = new Color(0.65f, 0.45f, 0.9f);
		}

		if (_dummyFlash > 0f)
		{
			dummyColor = Colors.White;
		}

		if (Model.DummyHp <= 0)
		{
			dummyColor = new Color(0.28f, 0.3f, 0.34f);
		}

		_dummyMaterial.AlbedoColor = dummyColor;
		_dummyShadow.Position = new Vector3(0f, -_airborneLift + 0.02f, 0f);
		_dummyShadow.Scale = new Vector3(1f - (0.35f * (_airborneLift / AirborneLift)), 1f,
			1f - (0.35f * (_airborneLift / AirborneLift)));
		_dummyLabel.Text = Model.TargetAirborne ? "DUMMY (airborne)" : "DUMMY";
		_dummyLabel.Modulate = Model.DummyHp <= 0 ? new Color(0.7f, 0.7f, 0.7f) : Colors.White;

		UpdateCamera(dt);
	}

	private void RebuildSwingArc()
	{
		var tuning = CombatModel.Tuning(Model.CommitAction);
		_swingArc.Mesh = Visuals.BuildGroundFan(tuning.Range, tuning.ConeDegrees);
		// Key on the action, not its total duration: throw and launcher have equal
		// totals but different range and cone.
		_swingArcAction = Model.CommitAction;
	}

	private void UpdateTelegraph()
	{
		var visible = Model.EnemyPhase is CombatModel.PhaseStartup or CombatModel.PhaseActive;
		_telegraph.Visible = visible;
		_tellLabel.Visible = visible;
		if (!visible)
		{
			_telegraphCacheKey = "";
			return;
		}

		var key = $"{Model.EnemyKind}:{Model.EnemyPhase}";
		if (key != _telegraphCacheKey)
		{
			var tuning = Model.EnemyTuning();
			_telegraph.Mesh = Visuals.BuildGroundFan(tuning.Range, tuning.ConeDegrees);
			_telegraphCacheKey = key;
		}

		var color = TellColor((AttackKind)Model.EnemyKind);
		var striking = Model.EnemyPhase == CombatModel.PhaseActive;
		var pulse = striking ? 0.45f : 0.22f;
		_telegraphMaterial.AlbedoColor = new Color(color.R, color.G, color.B, pulse);
		_telegraph.Position = DummyPos + new Vector3(0f, 0.03f, 0f);
		_telegraph.Rotation = new Vector3(0f, CombatArena.YawTowards(Vector3.Zero, Model.EnemyDirection), 0f);
		_tellLabel.Position = DummyPos + new Vector3(0f, 2.5f, 0f);
		_tellLabel.Text = TellLabel((AttackKind)Model.EnemyKind);
		_tellLabel.Modulate = color;
	}

	private void UpdateCamera(float dt)
	{
		var targetYaw = _softLock ? CombatArena.YawTowards(PlayerPos, DummyPos) : _cameraYaw;
		_cameraYaw += CombatArena.ShortestAngleDelta(_cameraYaw, targetYaw) * Mathf.Min(1f, dt * 6f);
		_cameraRig.Position = _cameraRig.Position.Lerp(PlayerPos + new Vector3(0f, 1.5f, 0f), Mathf.Min(1f, dt * 14f));
		_cameraRig.Rotation = new Vector3(_cameraPitch, _cameraYaw, 0f);
		_camera.Fov = 62f;
	}

	private static Color TellColor(AttackKind kind) => kind switch
	{
		AttackKind.Blockable => new Color(1f, 0.85f, 0.25f),
		AttackKind.Counterable => new Color(0.25f, 0.85f, 1f),
		AttackKind.Grab => new Color(0.72f, 0.35f, 1f),
		_ => new Color(1f, 0.25f, 0.25f),
	};

	private static string TellLabel(AttackKind kind) => kind switch
	{
		AttackKind.Blockable => "YELLOW: block in front - cone is locked",
		AttackKind.Counterable => "CYAN: press E in the riposte window",
		AttackKind.Grab => "PURPLE GRAB: ignores block - dodge or step out",
		_ => "RED: dodge with Space or step out",
	};

	/// <summary>Compact state line for headless probes and manual debugging.</summary>
	public string DebugSummary() =>
		$"hp={Model.PlayerHp}/{Model.DummyHp} focus={Model.Focus} stance={Model.StanceName()} " +
		$"pos=({PlayerPos.X:0.00},{PlayerPos.Z:0.00}) dist={CombatArena.FlatLength(DummyPos - PlayerPos):0.00} " +
		$"dummy={_dummyState} enemy={Model.EnemyPhase} block={Model.Blocking} " +
		$"cd_basic={Model.CooldownLeft("basic_attack"):0.00} msg={Message}";

	// --- messaging ----------------------------------------------------------

	private void ShowResult(CombatResult result)
	{
		var eventName = result.Event ?? "";
		if (!result.Ok)
		{
			Message = FailureMessage(result);
			return;
		}

		Message = eventName switch
		{
			"basic_attack_started" => "Basic swing committed - you are locked in until the follow-through.",
			"spender_started" => "Focus burst committed.",
			"riposte_started" => "Riposte committed.",
			"finisher_started" => "Finisher committed.",
			"grab_started" => "Grab committed.",
			"throw_started" => "Throw committed.",
			"launcher_started" => "Launcher committed.",
			"aerial_started" => "Aerial follow-up committed.",
			"attack_miss" => result.MissReason == "hold_lapsed"
				? "Whiff: the target slipped out of the hold before the throw landed."
				: "Whiff: nothing was inside the cone and range when the swing landed.",
			"basic_hit" => $"Basic hit. Focus {Model.Focus}/{CombatModel.MaxFocus}.",
			"spender_hit" => $"Focus burst hits for {result.Damage} damage.",
			"blocked" => "Blocked. Guard dropped: release RMB before blocking again.",
			"block_expired" => ExpireGuardMessage(),
			"riposte" => "Riposte lands! Press Q for Flow, then E within the window.",
			"stance_combo_ready" => "Stance combo ready: press E to finish.",
			"finisher" => result.StanceCombo
				? $"Stance-combo finisher for {result.Damage} damage!"
				: $"Finisher for {result.Damage} damage.",
			"knockdown" => "Red slam hits. Press E after the short delay to escape.",
			"grabbed" => "Purple grab lands. Press E after the short delay to break free.",
			"grab_escape" => "Grab broken! Escape has its own cooldown.",
			"grab_auto_recover" => "Wrestled free from the grab.",
			"avoided" => "Attack avoided.",
			"escape" => "Escape successful.",
			"auto_recover" => "Recovered from knockdown.",
			"dodge" => "Dodge active: brief invulnerability.",
			"dash" => "Dash burst. Shift moves you; it does not dodge.",
			"grab" => "Grab! Press F again to throw the target.",
			"throw" => $"Throw for {result.Damage} damage. Target knocked down.",
			"launcher" => "Launcher! Press Q for Flow, then C for the aerial follow-up.",
			"aerial_hit" => $"Aerial follow-up for {result.Damage} bonus damage!",
			"grab_released" => "Throw window closed. The target broke free.",
			"target_landed" => "Aerial window closed. The dummy landed cleanly.",
			"stance_switched" => $"Stance: {Model.StanceName()}",
			"hit" => "Hit. Read the tell and use the matching defense.",
			"defeat" => "Defeated. Press R to reset.",
			_ => eventName.Replace('_', ' '),
		};
	}

	private string ExpireGuardMessage()
	{
		_blockFlash = 0.5f;
		return "Block duration spent. Release RMB and wait for the cooldown.";
	}

	private string FailureMessage(CombatResult result)
	{
		if (result.Event == "cooldown")
		{
			var label = CombatModel.CooldownLabels.TryGetValue(result.Action, out var known) ? known : result.Action;
			return $"{label} is on cooldown ({result.Remaining:0.0}s).";
		}

		if (result.Event == "committed")
		{
			var label = CombatModel.CooldownLabels.TryGetValue(result.Action, out var known) ? known : result.Action;
			return $"Committed to {label} - finish the motion first.";
		}

		return result.Event switch
		{
			"not_enough_focus" => "Focus burst needs 2 Focus. Use LMB basic attacks first.",
			"requires_flow" => "That action requires Flow stance. Press Q to switch.",
			"requires_guard" => "Launcher requires Guard stance. Press Q to switch.",
			"escape_not_ready" => "Escape input is not ready yet.",
			"no_context_action" => "No contextual action is available right now.",
			_ => "That action is unavailable right now.",
		};
	}

	// --- reset and world ----------------------------------------------------

	public void ResetFight()
	{
		Model.Reset();
		PlayerPos = new Vector3(-3.2f, 0f, 0f);
		DummyPos = new Vector3(0.2f, 0f, 0f);
		_cameraYaw = 0f;
		_cameraPitch = -0.22f;
		_dodgeDir = Vector3.Forward;
		_dashDir = Vector3.Forward;
		_dummyState = "idle";
		_dummyTimer = 1.0f;
		_attackIndex = 0;
		_dummyFlash = 0f;
		_playerFlash = 0f;
		_blockFlash = 0f;
		_swingArcAction = "";
		_telegraphCacheKey = "";
		_airborneLift = 0f;
		Message = "Move close. The dummy cycles yellow, cyan, red, then purple grab tells.";
		if (_swingArc != null)
		{
			_swingArc.Position = PlayerPos + new Vector3(0f, 0.02f, 0f);
			_swingArc.Visible = false;
		}

		if (_hud != null)
		{
			_hud.QueueRedraw();
		}
	}

	private void BuildWorld()
	{
		var environment = new WorldEnvironment
		{
			Environment = new Godot.Environment
			{
				BackgroundMode = Godot.Environment.BGMode.Color,
				BackgroundColor = new Color(0.05f, 0.07f, 0.1f),
				AmbientLightSource = Godot.Environment.AmbientSource.Color,
				AmbientLightColor = new Color(0.45f, 0.5f, 0.62f),
				AmbientLightEnergy = 0.55f,
				TonemapMode = Godot.Environment.ToneMapper.Filmic,
			},
		};
		AddChild(environment);

		var sun = new DirectionalLight3D
		{
			RotationDegrees = new Vector3(-52f, -38f, 0f),
			LightEnergy = 1.15f,
			ShadowEnabled = true,
		};
		AddChild(sun);

		var fill = new DirectionalLight3D
		{
			RotationDegrees = new Vector3(-25f, 140f, 0f),
			LightEnergy = 0.35f,
			LightColor = new Color(0.6f, 0.7f, 1f),
		};
		AddChild(fill);

		BuildArena();

		_playerRoot = new Node3D { Name = "PlayerRoot" };
		AddChild(_playerRoot);
		_playerMaterial = Visuals.MakeMaterial(new Color(0.25f, 0.55f, 1f));
		_playerBody = Visuals.MakeMesh("PlayerBody", Visuals.Capsule(0.34f, 1.7f), _playerMaterial, Vector3.Zero);
		_playerBodyRoot = new Node3D { Name = "PlayerBodyRoot", Position = new Vector3(0f, BodyHeight, 0f) };
		_playerBodyRoot.AddChild(_playerBody);
		_playerRoot.AddChild(_playerBodyRoot);
		_playerBodyRoot.AddChild(Visuals.MakeMesh("PlayerNose", Visuals.Box(0.16f, 0.16f, 0.4f),
			Visuals.MakeMaterial(new Color(0.95f, 0.97f, 1f)), new Vector3(0f, 1.35f, -0.4f)));

		_weaponPivot = new Node3D { Name = "WeaponPivot", Position = new Vector3(0.34f, 1.05f, -0.05f) };
		var weapon = Visuals.MakeMesh("Weapon", Visuals.Box(0.07f, 0.07f, 1.25f),
			Visuals.MakeMaterial(new Color(0.85f, 0.9f, 1f)), new Vector3(0f, 0f, -0.6f));
		_weaponPivot.AddChild(weapon);
		_playerRoot.AddChild(_weaponPivot);

		_shieldMaterial = Visuals.MakeMaterial(new Color(0.2f, 0.65f, 1f, 0.7f), unshaded: true, transparent: true);
		_blockShield = Visuals.MakeMesh("BlockShield", Visuals.Box(1.0f, 1.35f, 0.07f), _shieldMaterial,
			new Vector3(0f, 1.05f, -0.62f));
		_playerRoot.AddChild(_blockShield);

		_blockFanMaterial = Visuals.MakeMaterial(new Color(0.25f, 0.8f, 1f, 0.16f), unshaded: true, transparent: true);
		_blockFan = Visuals.MakeMesh("BlockCone", Visuals.BuildGroundFan(1.5f, 60f), _blockFanMaterial,
			new Vector3(0f, 0.02f, 0f));
		_playerRoot.AddChild(_blockFan);

		_swingMaterial = Visuals.MakeMaterial(new Color(1f, 0.95f, 0.7f, 0.2f), unshaded: true, transparent: true);
		_swingArc = Visuals.MakeMesh("SwingArc", Visuals.BuildGroundFan(2f, 60f), _swingMaterial, new Vector3(0f, 0.02f, 0f));
		_swingArc.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_swingArc.Visible = false;
		AddChild(_swingArc);

		var dummyRoot = new Node3D { Name = "DummyRoot" };
		AddChild(dummyRoot);
		_dummyMaterial = Visuals.MakeMaterial(new Color(0.85f, 0.32f, 0.25f));
		_dummyBody = Visuals.MakeMesh("DummyBody", Visuals.Capsule(0.36f, 1.75f), _dummyMaterial, new Vector3(0f, 0.9f, 0f));
		dummyRoot.AddChild(_dummyBody);
		_dummyShadow = Visuals.MakeMesh("DummyShadow", new CylinderMesh { TopRadius = 0.55f, BottomRadius = 0.55f, Height = 0.02f },
			Visuals.MakeMaterial(new Color(0.06f, 0.08f, 0.12f, 0.7f), unshaded: true, transparent: true),
			new Vector3(0f, 0.02f, 0f));
		_dummyShadow.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		dummyRoot.AddChild(_dummyShadow);
		_dummyLabel = new Label3D
		{
			Text = "DUMMY",
			FontSize = 48,
			Position = new Vector3(0f, 2.2f, 0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = false,
			Modulate = Colors.White,
			OutlineSize = 6,
		};
		dummyRoot.AddChild(_dummyLabel);
		_dummyRoot = dummyRoot;

		_telegraphMaterial = Visuals.MakeMaterial(new Color(1f, 0.85f, 0.25f, 0.22f), unshaded: true, transparent: true);
		_telegraph = Visuals.MakeMesh("Telegraph", Visuals.BuildGroundFan(2.4f, 55f), _telegraphMaterial, new Vector3(0f, 0.03f, 0f));
		_telegraph.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_telegraph.Visible = false;
		AddChild(_telegraph);

		_tellLabel = new Label3D
		{
			Text = "",
			FontSize = 44,
			Position = new Vector3(0f, 2.6f, 0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			OutlineSize = 8,
			Visible = false,
		};
		AddChild(_tellLabel);

		_cameraRig = new Node3D { Name = "CameraRig", Position = new Vector3(-3.2f, 1.5f, 0f) };
		AddChild(_cameraRig);
		_camera = new Camera3D
		{
			Name = "Camera",
			Position = new Vector3(0f, 0f, 5.4f),
			Current = true,
			Fov = 62f,
			Near = 0.05f,
		};
		_cameraRig.AddChild(_camera);

		var layer = new CanvasLayer { Name = "HudLayer" };
		AddChild(layer);
		_hud = new Hud { Name = "Hud", Model = Model };
		layer.AddChild(_hud);
	}

	private void BuildArena()
	{
		var arenaRoot = new Node3D { Name = "Arena" };
		AddChild(arenaRoot);

		var floorMaterial = Visuals.MakeMaterial(new Color(0.12f, 0.14f, 0.19f));
		var floor = Visuals.MakeMesh("Floor", Visuals.Box(CombatArena.HalfExtent * 2f, 0.2f, CombatArena.HalfExtent * 2f),
			floorMaterial, new Vector3(0f, -0.1f, 0f));
		arenaRoot.AddChild(floor);

		var gridMaterial = Visuals.MakeMaterial(new Color(0.19f, 0.23f, 0.3f), unshaded: true);
		for (var i = -3; i <= 3; i++)
		{
			arenaRoot.AddChild(Visuals.MakeMesh($"GridX{i}", Visuals.Box(CombatArena.HalfExtent * 2f, 0.01f, 0.04f),
				gridMaterial, new Vector3(0f, 0.005f, i * 2f)));
			arenaRoot.AddChild(Visuals.MakeMesh($"GridZ{i}", Visuals.Box(0.04f, 0.01f, CombatArena.HalfExtent * 2f),
				gridMaterial, new Vector3(i * 2f, 0.005f, 0f)));
		}

		var wallMaterial = Visuals.MakeMaterial(new Color(0.25f, 0.32f, 0.42f));
		var extent = CombatArena.HalfExtent;
		arenaRoot.AddChild(Visuals.MakeMesh("WallNorth", Visuals.Box(extent * 2f, 1.1f, 0.3f), wallMaterial,
			new Vector3(0f, 0.55f, -extent)));
		arenaRoot.AddChild(Visuals.MakeMesh("WallSouth", Visuals.Box(extent * 2f, 1.1f, 0.3f), wallMaterial,
			new Vector3(0f, 0.55f, extent)));
		arenaRoot.AddChild(Visuals.MakeMesh("WallEast", Visuals.Box(0.3f, 1.1f, extent * 2f), wallMaterial,
			new Vector3(extent, 0.55f, 0f)));
		arenaRoot.AddChild(Visuals.MakeMesh("WallWest", Visuals.Box(0.3f, 1.1f, extent * 2f), wallMaterial,
			new Vector3(-extent, 0.55f, 0f)));

		var pillarMaterial = Visuals.MakeMaterial(new Color(0.3f, 0.38f, 0.5f));
		foreach (var x in new[] { -extent, extent })
		{
			foreach (var z in new[] { -extent, extent })
			{
				arenaRoot.AddChild(Visuals.MakeMesh("Pillar", Visuals.Box(0.5f, 2.4f, 0.5f), pillarMaterial,
					new Vector3(x, 1.2f, z)));
			}
		}
	}

	private Node3D _dummyRoot;

	private void SetupInput()
	{
		AddKey("move_up", Key.W);
		AddKey("move_up", Key.Up);
		AddKey("move_down", Key.S);
		AddKey("move_down", Key.Down);
		AddKey("move_left", Key.A);
		AddKey("move_left", Key.Left);
		AddKey("move_right", Key.D);
		AddKey("move_right", Key.Right);
		AddKey("soft_lock", Key.Tab);
		AddKey("dodge", Key.Space);
		AddKey("dash", Key.Shift);
		AddKey("switch_stance", Key.Q);
		AddKey("context", Key.E);
		AddKey("grab", Key.F);
		AddKey("launcher", Key.C);
		AddKey("reset", Key.R);
		AddMouse("primary", MouseButton.Left);
		AddMouse("secondary", MouseButton.Right);
	}

	private static void AddKey(string action, Key key)
	{
		if (!InputMap.HasAction(action))
		{
			InputMap.AddAction(action);
		}

		InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
	}

	private static void AddMouse(string action, MouseButton button)
	{
		if (!InputMap.HasAction(action))
		{
			InputMap.AddAction(action);
		}

		InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
	}
}
