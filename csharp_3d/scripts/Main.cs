using Godot;

namespace BnsCombat3D;

/// <summary>
/// Third-person 3D vertical slice. The scene owns positions and presentation;
/// every combat decision comes from <see cref="CombatModel"/>. All motion below
/// the fighter roots is procedural and presentation-only.
/// </summary>
public partial class Main : Node3D
{
	public const float MoveSpeed = 4.6f;
	public const float DodgeSpeed = 10.5f;
	public const float DashSpeed = 13.5f;
	public const float MouseSensitivity = 0.0032f;
	public const float AirborneLift = 1.45f;
	public const float JumpLift = 0.95f;

	public CombatModel Model { get; } = new();
	public FighterRig PlayerRig { get; private set; }
	public FighterRig EnemyRig { get; private set; }
	public CombatFx Fx { get; private set; }
	public Vector3 PlayerPos { get; set; } = new(-3.2f, 0f, 0f);
	public Vector3 DummyPos { get; set; } = new(0.2f, 0f, 0f);
	public string Message { get; private set; } = "";

	private Camera3D _camera;
	private Node3D _cameraRig;
	private Node3D _playerRoot;
	private Node3D _dummyRoot;
	private MeshInstance3D _blockFan;
	private MeshInstance3D _swingArc;
	private MeshInstance3D _telegraph;
	private Label3D _dummyLabel;
	private Label3D _tellLabel;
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
	private float _shieldFlash;
	private float _guardBlend;
	private string _lastCommitPhase = "";
	private readonly ControlBuffer _buffer = new();
	private float _jumpLift;
	private bool _wasJumping;
	private string _swingArcAction = "";
	private string _telegraphCacheKey = "";
	private string _lastEnemyPhase = "";

	// Presentation-only animation state (never read by the rules).
	private float _time;
	private float _playerDownBlend;
	private float _playerGrabBlend;
	private float _playerSquash;
	private float _dummyDownBlend;
	private float _dummyLift;
	private float _dummyLiftTarget;
	private float _dummySquash;
	private float _airborneSpin;
	private bool _wasAirborne;
	private float _enemyStagger;
	private float _enemyStaggerSpin;
	private float _cameraShake;
	private Vector3 _cameraRest = new(0f, 0f, 5.4f);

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
		var dt = Mathf.Clamp((float)delta, 0f, 0.1f);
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

		// A riposte interrupts the dummy's committed strike the moment it starts,
		// matching the 2D reference. This reacts to the model state so the scene
		// behaves the same whether E came from the input path or a direct call.
		if (Model.CommitAction == "riposte" && Model.EnemyPhase.Length > 0)
		{
			InterruptDummy();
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

		if (Model.PlayerHp > 0 && Model.DummyHp > 0)
		{
			HandlePlayerInput(dt);
			UpdateDummy(dt);
		}
		else
		{
			_buffer.Reset();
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

		// Key 1: timed guard. Key 2: Focus burst. Key 3: sweep.
		// LMB: left jab. RMB: right jab. Space: jump. Double-tap Q/E: dodges.
		if (Input.IsActionJustPressed("block"))
		{
			if (!Model.TryRaiseGuard() && Model.BlockDowntimeLeft() > 0f)
			{
				Message = $"Guard recharging {Model.BlockDowntimeLeft():0.0}s.";
			}
		}

		if (Input.IsActionJustPressed("burst"))
		{
			_buffer.CancelPending();
			ShowResult(Model.TrySpender(facing));
		}

		if (Input.IsActionJustPressed("sweep"))
		{
			_buffer.CancelPending();
			ShowResult(Model.TrySweep(facing));
		}

		if (Input.IsActionJustPressed("switch_stance"))
		{
			ApplyIntent(_buffer.PressQ());
		}

		if (Input.IsActionJustPressed("dash"))
		{
			_buffer.CancelPending();
			var result = Model.TryDash();
			if (result.Ok)
			{
				_dashDir = direction != Vector3.Zero ? direction : facing;
			}

			ShowResult(result);
		}

		if (Input.IsActionJustPressed("jump"))
		{
			_buffer.CancelPending();
			ShowResult(Model.TryJump());
		}

		ApplyIntent(_buffer.Tick(dt));

		if (Input.IsActionJustPressed("primary"))
		{
			_buffer.CancelPending();
			ShowResult(Model.TryBasicAttack(facing, CombatModel.JabSide.Left));
		}

		if (Input.IsActionJustPressed("secondary"))
		{
			_buffer.CancelPending();
			ShowResult(Model.TryBasicAttack(facing, CombatModel.JabSide.Right));
		}

		if (Input.IsActionJustPressed("grab"))
		{
			_buffer.CancelPending();
			ShowResult(Model.TryGrab(facing));
		}

		if (Input.IsActionJustPressed("launcher"))
		{
			_buffer.CancelPending();
			ShowResult(Model.TryLauncher(facing));
		}

		if (Input.IsActionJustPressed("context"))
		{
			ApplyIntent(_buffer.PressE(Model.IsContextUrgent()));
		}
	}

	/// <summary>Maps a buffered control intent onto the model.</summary>
	private void ApplyIntent(ControlIntent intent)
	{
		switch (intent)
		{
			case ControlIntent.StanceSwitch:
				ShowResult(Model.SwitchStance());
				break;
			case ControlIntent.ContextAction:
				ShowResult(Model.TryContext(FacingDirection()));
				break;
			case ControlIntent.DodgeLeft:
				DodgeDirectional(-1f);
				break;
			case ControlIntent.DodgeRight:
				DodgeDirectional(1f);
				break;
		}
	}

	/// <summary>Double-tap dodge: perpendicular to the current facing.</summary>
	private void DodgeDirectional(float side)
	{
		_buffer.CancelPending();
		var right = CombatArena.RightOf(FacingDirection());
		var result = Model.TryDodge();
		if (result.Ok)
		{
			_dodgeDir = (right * side).Normalized();
		}

		ShowResult(result);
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
			AttackKind.Unblockable => "Red tell: Space jump or step out of the cone.",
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
		_enemyStagger = 1.1f;
		_enemyStaggerSpin = 0f;
	}

	// --- presentation -------------------------------------------------------

	private void UpdatePresentation(float dt)
	{
		_time += dt;
		UpdatePlayerPresentation(dt);
		UpdateEnemyPresentation(dt);
		Fx.Tick(dt);
		UpdateCamera(dt);
	}

	private void UpdatePlayerPresentation(float dt)
	{
		var facingYaw = CombatArena.YawTowards(Vector3.Zero, FacingDirection());
		_playerRoot.Position = PlayerPos;
		_playerRoot.Rotation = new Vector3(0f, facingYaw, 0f);
		PlayerRig.ResetPose();

		// Committed action pose: jabs, the low sweep, or a generic unarmed strike.
		if (Model.CommitAction.Length > 0)
		{
			Animation.PlayerCommit(PlayerRig, Model.CommitAction, (int)Model.CommitSide, Model.CommitPhase,
				Model.CommitPhaseRatio());
			if (Model.CommitPhase == CombatModel.PhaseActive && _lastCommitPhase != CombatModel.PhaseActive)
			{
				SpawnCommitFx();
			}
		}

		_lastCommitPhase = Model.CommitPhase;

		// Grabbed: lifted and shaken while the hold lasts.
		_playerGrabBlend = Animation.Damp(_playerGrabBlend, Model.Grabbed ? 1f : 0f, 9f, dt);
		if (_playerGrabBlend > 0.001f)
		{
			var readiness = Mathf.Clamp(Model.GrabbedElapsed / CombatModel.GrabEscapeDelay, 0f, 1f);
			Animation.PlayerGrabbed(PlayerRig, _playerGrabBlend, 1f - (0.6f * readiness), _time);
		}

		// Knocked down: interpolate into the grounded pose and back out.
		var downTarget = Model.KnockedDown ? 1f : 0f;
		_playerDownBlend = Animation.Damp(_playerDownBlend, downTarget, downTarget > _playerDownBlend ? 9f : 5f, dt);
		if (_playerDownBlend > 0.001f)
		{
			Animation.PlayerDown(PlayerRig, _playerDownBlend);
		}

		// Jump: smooth rise/hang/land with a tuck, then a landing squash and dust.
		var jumpProgress = Model.JumpProgress();
		var jumpTarget = Model.IsJumping() ? JumpLift * Mathf.Sin(jumpProgress * Mathf.Pi) : 0f;
		_jumpLift = Animation.Damp(_jumpLift, jumpTarget, Model.IsJumping() ? 16f : 20f, dt);
		if (_jumpLift > 0.005f)
		{
			Animation.PlayerJump(PlayerRig, _jumpLift, Mathf.Sin(jumpProgress * Mathf.Pi));
		}

		if (_wasJumping && !Model.IsJumping())
		{
			Fx.SpawnRing(PlayerPos, new Color(0.85f, 0.88f, 0.95f), 1.4f, 0.4f);
			_playerSquash = 0.45f;
		}

		_wasJumping = Model.IsJumping();

		_playerSquash = Mathf.Max(0f, _playerSquash - (dt * 3.2f));
		if (_playerSquash > 0.001f)
		{
			PlayerRig.Rig.Scale = Animation.Squash(_playerSquash * 0.3f);
		}

		var bodyColor = Model.Stance == Stance.Guard
			? new Color(0.25f, 0.55f, 1.0f)
			: new Color(0.25f, 0.85f, 0.55f);
		var accentColor = new Color(0.82f, 0.9f, 1f);
		if (Model.KnockedDown)
		{
			bodyColor = new Color(0.55f, 0.55f, 0.6f);
			accentColor = new Color(0.75f, 0.75f, 0.8f);
		}
		else if (Model.Grabbed)
		{
			bodyColor = new Color(0.6f, 0.4f, 0.95f);
			accentColor = new Color(0.85f, 0.7f, 1f);
		}

		if (_playerFlash > 0f)
		{
			bodyColor = Colors.White;
			accentColor = Colors.White;
		}

		PlayerRig.BodyMaterial.AlbedoColor = bodyColor;
		PlayerRig.AccentMaterial.AlbedoColor = accentColor;
		PlayerRig.GroundShadow(PlayerRig.Rig.Position.Y);

		// Timed guard: crossed-forearm kung-fu stance plus the readable frontal
		// cone. The pose hides while the player is grounded or held, but the model
		// keeps the guard (and its timer) through crowd control.
		var guardVisible = Model.Blocking && !Model.KnockedDown && !Model.Grabbed;
		_guardBlend = Animation.Damp(_guardBlend, guardVisible ? 1f : 0f, guardVisible ? 14f : 9f, dt);
		if (_guardBlend > 0.001f)
		{
			Animation.PlayerGuard(PlayerRig, _guardBlend);
			var shimmer = 0.5f + (0.5f * Mathf.Sin(_time * 4.2f));
			var flash = Mathf.Clamp(_shieldFlash / 0.35f, 0f, 1f);
			PlayerRig.AccentMaterial.AlbedoColor = new Color(
				0.82f + (0.18f * flash),
				0.9f,
				Mathf.Min(1f, 1f + (0.2f * shimmer)),
				1f);
			_blockFanMaterial.AlbedoColor = new Color(0.25f, 0.8f, 1f, 0.1f + (0.08f * shimmer) + (0.25f * flash));
		}

		_blockFan.Visible = _guardBlend > 0.02f;
		_shieldFlash = Mathf.Max(0f, _shieldFlash - dt);

		// The arc lives at the player's feet for a committed swing.
		_swingArc.Position = PlayerPos + new Vector3(0f, 0.02f, 0f);
		if (Model.IsBusy())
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
	}

	private void UpdateEnemyPresentation(float dt)
	{
		_dummyRoot.Position = DummyPos;
		var enemyYaw = Model.EnemyPhase.Length > 0
			? CombatArena.YawTowards(Vector3.Zero, Model.EnemyDirection)
			: CombatArena.YawTowards(DummyPos, PlayerPos);
		_dummyRoot.Rotation = new Vector3(0f, enemyYaw, 0f);
		EnemyRig.ResetPose();

		var phase = Model.EnemyPhase;
		if (phase.Length > 0)
		{
			var key = CombatModel.EnemyActionKey(Model.EnemyKind);
			var timing = CombatModel.Timing(key);
			var duration = phase switch
			{
				CombatModel.PhaseStartup => timing.Startup,
				CombatModel.PhaseActive => timing.Active,
				_ => timing.Recovery,
			};
			var ratio = duration <= 0.0001f ? 0f : Mathf.Clamp(1f - (Model.EnemyTimeLeft / duration), 0f, 1f);
			Animation.EnemyPose(EnemyRig, (AttackKind)Mathf.Max(Model.EnemyKind, 0), phase, ratio);

			if (phase == CombatModel.PhaseActive && _lastEnemyPhase != CombatModel.PhaseActive)
			{
				SpawnEnemyStrikeFx((AttackKind)Mathf.Max(Model.EnemyKind, 0));
			}
		}

		_lastEnemyPhase = phase;

		_enemyStagger = Mathf.Max(0f, _enemyStagger - dt);
		if (_enemyStagger > 0f)
		{
			_enemyStaggerSpin += dt * 8.5f;
			Animation.EnemyStagger(EnemyRig, Mathf.Clamp(_enemyStagger / 1.1f, 0f, 1f), _enemyStaggerSpin);
		}

		// Airborne arc: rise, hang, then land; the lift is a rig offset only.
		if (Model.TargetAirborne && Model.AerialWindowLeft > 0f)
		{
			var t = Mathf.Clamp(1f - (Model.AerialWindowLeft / CombatModel.AerialWindowDuration), 0f, 1f);
			// Clamp the sine: a tiny negative value at the end of the window would
			// turn the fractional power into NaN.
			var arc = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Animation.Smooth(t) * Mathf.Pi)), 0.7f);
			_dummyLiftTarget = AirborneLift * arc * Animation.Smooth(Mathf.Min(1f, t * 5f));
			_airborneSpin += dt * 0.9f;
		}
		else
		{
			_dummyLiftTarget = 0f;
		}

		_dummyLift = Mathf.Max(0f, Animation.Damp(_dummyLift, Mathf.Max(0f, _dummyLiftTarget),
			Model.TargetAirborne ? 12f : 16f, dt));

		var downTarget = Model.TargetControlKind == "knockdown" ? 1f : 0f;
		_dummyDownBlend = Animation.Damp(_dummyDownBlend, downTarget, downTarget > _dummyDownBlend ? 9f : 5f, dt);
		if (_dummyDownBlend > 0.001f)
		{
			Animation.EnemyDown(EnemyRig, _dummyDownBlend);
		}

		if (_dummyLift > 0.005f)
		{
			Animation.Airborne(EnemyRig, _dummyLift, _airborneSpin, 0.1f * Mathf.Sin(_airborneSpin * Mathf.Pi));
		}

		if (_wasAirborne && !Model.TargetAirborne)
		{
			Fx.SpawnRing(DummyPos, new Color(0.9f, 0.82f, 0.65f), 1.9f, 0.5f);
			_dummySquash = 0.45f;
		}

		_wasAirborne = Model.TargetAirborne;

		_dummySquash = Mathf.Max(0f, _dummySquash - (dt * 3.2f));
		if (_dummySquash > 0.001f)
		{
			EnemyRig.Rig.Scale = Animation.Squash(_dummySquash * 0.32f);
		}

		var dummyColor = new Color(0.85f, 0.32f, 0.25f);
		var accent = new Color(0.98f, 0.78f, 0.62f);
		if (_dummyState is "stagger" or "controlled" || Model.TargetControlKind.Length > 0)
		{
			dummyColor = new Color(0.65f, 0.45f, 0.9f);
			accent = new Color(0.85f, 0.72f, 1f);
		}

		if (_dummyFlash > 0f)
		{
			dummyColor = Colors.White;
			accent = Colors.White;
		}

		if (Model.DummyHp <= 0)
		{
			dummyColor = new Color(0.28f, 0.3f, 0.34f);
			accent = new Color(0.4f, 0.42f, 0.46f);
		}

		EnemyRig.BodyMaterial.AlbedoColor = dummyColor;
		EnemyRig.AccentMaterial.AlbedoColor = accent;
		EnemyRig.GroundShadow(_dummyLift);

		_dummyLabel.Position = new Vector3(0f, 2.25f + _dummyLift, 0f);
		_dummyLabel.Text = Model.TargetAirborne ? "DUMMY (airborne)" : "DUMMY";
		_dummyLabel.Modulate = Model.DummyHp <= 0 ? new Color(0.7f, 0.7f, 0.7f) : Colors.White;

		if (Model.Grabbed)
		{
			var dir = CombatArena.Flat(PlayerPos - DummyPos);
			var arm = DummyPos + new Vector3(0f, 1.3f, 0f) + (dir.LengthSquared() > 0.0001f ? dir.Normalized() * 0.45f : Vector3.Zero);
			var chest = PlayerPos + new Vector3(0f, 1.0f + (0.3f * _playerGrabBlend), 0f);
			Fx.ShowTether(arm, chest);
		}
		else
		{
			Fx.HideTether();
		}
	}

	/// <summary>Presentation burst on the active frame of a committed action.</summary>
	private void SpawnCommitFx()
	{
		switch (Model.CommitAction)
		{
			case "basic_attack":
				Fx.SpawnFistTrail(PlayerPos + new Vector3(0f, 1.15f, 0f), Model.CommitDirection,
					(int)Model.CommitSide, new Color(0.8f, 0.95f, 1f), 0.18f);
				break;
			case "sweep":
				Fx.SpawnSweepArc(PlayerPos, CombatArena.YawTowards(Vector3.Zero, Model.CommitDirection),
					new Color(1f, 0.88f, 0.6f), 0.3f);
				Fx.SpawnRing(PlayerPos, new Color(0.85f, 0.8f, 0.7f), 1.7f, 0.4f);
				break;
		}
	}

	private void RebuildSwingArc()
	{
		var tuning = CombatModel.Tuning(Model.CommitAction);
		_swingArc.Mesh = Visuals.BuildGroundFan(tuning.Range, tuning.ConeDegrees);
		// Key on the action, not its total duration: throw and launcher have equal
		// totals but different range and cone.
		_swingArcAction = Model.CommitAction;
	}

	private void SpawnEnemyStrikeFx(AttackKind kind)
	{
		var tuning = Model.EnemyTuning();
		var color = TellColor(kind);
		switch (kind)
		{
			case AttackKind.Blockable:
				Fx.SpawnSlash(DummyPos, CombatArena.YawTowards(Vector3.Zero, Model.EnemyDirection), color, 0.3f);
				break;
			case AttackKind.Counterable:
				Fx.SpawnThrust(DummyPos + new Vector3(0f, 1.0f, 0f), Model.EnemyDirection, tuning.Range, color, 0.26f);
				break;
			case AttackKind.Unblockable:
				Fx.SpawnRing(DummyPos, color, 2.8f, 0.6f);
				_cameraShake = 0.35f;
				break;
			default:
				Fx.SpawnRing(DummyPos, color, 1.2f, 0.3f);
				break;
		}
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
		_tellLabel.Position = DummyPos + new Vector3(0f, 2.6f + _dummyLift, 0f);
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

		_cameraShake = Mathf.Max(0f, _cameraShake - (dt * 1.6f));
		var shake = _cameraShake * 0.16f;
		_camera.Position = _cameraRest + new Vector3(
			Mathf.Sin(_time * 63f) * shake,
			Mathf.Cos(_time * 47f) * shake * 0.8f,
			0f);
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
		_ => "RED: Space jump or step out",
	};

	/// <summary>Compact state line for headless probes and manual debugging.</summary>
	public string DebugSummary() =>
		$"hp={Model.PlayerHp}/{Model.DummyHp} focus={Model.Focus} stance={Model.StanceName()} " +
		$"pos=({PlayerPos.X:0.00},{PlayerPos.Z:0.00}) dist={CombatArena.FlatLength(DummyPos - PlayerPos):0.00} " +
		$"dummy={_dummyState} enemy={Model.EnemyPhase} commit={Model.CommitAction}:{Model.CommitPhase} block={Model.Blocking} " +
		$"lift={_dummyLift:0.00} down={_playerDownBlend:0.00} guard={Model.Blocking} guardT={Model.BlockTimeLeft:0.00} " +
		$"downtime={Model.BlockDowntimeLeft():0.00} jump={Model.JumpTimeLeft:0.00} side={(int)Model.CommitSide} " +
		$"counter={Model.CounterWindowLeft:0.00} dodge={Model.DodgeTimeLeft:0.00} tap={(_buffer.HasPending ? 1 : 0)} " +
		$"e='{Model.ContextPromptText()}' " +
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
			"basic_attack_started" => result.Side == 0
				? "Left jab committed."
				: "Right jab committed.",
			"sweep_started" => "Sweep committed - low kick, 4s cooldown.",
			"sweep_hit" => result.SweepKnockdown
				? $"Sweep hits for {result.Damage} and drops the dummy."
				: $"Sweep hits for {result.Damage}; the target is already controlled, nothing refreshed.",
			"guard_expired" => "Guard window spent - 3s downtime.",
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
			"basic_hit" => result.Side == 0
				? $"Left jab hits. Focus {Model.Focus}/{CombatModel.MaxFocus}."
				: $"Right jab hits. Focus {Model.Focus}/{CombatModel.MaxFocus}.",
			"spender_hit" => $"Focus burst hits for {result.Damage} damage.",
			"blocked" => "Blocked. Guard stays up.",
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
			"jump" => "Jump. Airborne beats the red slam entirely.",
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

		PlayEventFx(eventName);
		if (eventName == "riposte_started")
		{
			// Match the 2D reference: the riposte cancels the enemy strike the
			// moment it is committed, so a late-window press cannot be hit. The
			// stagger spin started here simply plays on as the landed flourish;
			// the resolved "riposte" event must not trigger a second interrupt.
			InterruptDummy();
		}
	}

	private void PlayEventFx(string eventName)
	{
		switch (eventName)
		{
			case "blocked":
				// Presentation only: a crossed-forearm flash plus a deflection arc
				// aimed at the attacker. The timed guard window keeps running.
				_shieldFlash = 0.35f;
				Fx.SpawnDeflect(PlayerPos, DummyPos - PlayerPos, new Color(0.45f, 0.9f, 1f), 0.35f);
				Fx.SpawnRing(PlayerPos, new Color(0.35f, 0.85f, 1f), 1.1f, 0.3f);
				_playerSquash = 0.25f;
				break;
			case "knockdown":
				Fx.SpawnRing(PlayerPos, new Color(1f, 0.32f, 0.26f), 2.2f, 0.5f);
				_cameraShake = 0.32f;
				_playerSquash = 0.5f;
				break;
			case "grabbed":
				Fx.SpawnRing(PlayerPos, new Color(0.72f, 0.35f, 1f), 1.4f, 0.4f);
				_playerSquash = 0.35f;
				break;
			case "grab_escape":
			case "grab_auto_recover":
				Fx.SpawnRing(PlayerPos, new Color(0.86f, 0.55f, 1f), 2.1f, 0.45f);
				_playerSquash = 0.3f;
				break;
			case "throw":
			case "aerial_hit":
				Fx.SpawnRing(DummyPos, new Color(0.92f, 0.8f, 0.6f), 1.7f, 0.45f);
				_dummySquash = 0.4f;
				break;
		}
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
		_shieldFlash = 0f;
		_buffer.Reset();
		_jumpLift = 0f;
		_wasJumping = false;
		_swingArcAction = "";
		_telegraphCacheKey = "";
		_lastEnemyPhase = "";
		_time = 0f;
		_playerDownBlend = 0f;
		_playerGrabBlend = 0f;
		_playerSquash = 0f;
		_dummyDownBlend = 0f;
		_dummyLift = 0f;
		_dummyLiftTarget = 0f;
		_dummySquash = 0f;
		_airborneSpin = 0f;
		_wasAirborne = false;
		_enemyStagger = 0f;
		_enemyStaggerSpin = 0f;
		_cameraShake = 0f;
		_buffer.Reset();
		_jumpLift = 0f;
		_wasJumping = false;
		Message = "Move close. The dummy cycles yellow, cyan, red, then purple grab tells.";

		if (PlayerRig != null)
		{
			PlayerRig.ResetPose();
			_playerRoot.Position = PlayerPos;
		}

		if (EnemyRig != null)
		{
			EnemyRig.ResetPose();
			_dummyRoot.Position = DummyPos;
		}

		if (Fx != null)
		{
			Fx.ResetAll();
		}

		if (_swingArc != null)
		{
			_swingArc.Position = PlayerPos + new Vector3(0f, 0.02f, 0f);
			_swingArc.Visible = false;
		}

		_guardBlend = 0f;
		_lastCommitPhase = "";
		if (_blockFan != null)
		{
			_blockFan.Visible = false;
		}

		if (_telegraph != null)
		{
			_telegraph.Visible = false;
		}

		if (_tellLabel != null)
		{
			_tellLabel.Visible = false;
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
		PlayerRig = FighterRig.Build("PlayerRig", new Color(0.25f, 0.55f, 1f), new Color(0.82f, 0.9f, 1f),
			FighterRig.DefaultHipHeight, unarmed: true);
		_playerRoot.AddChild(PlayerRig);

		_blockFanMaterial = Visuals.MakeMaterial(new Color(0.25f, 0.8f, 1f, 0.16f), unshaded: true, transparent: true);
		_blockFan = Visuals.MakeMesh("BlockCone", Visuals.BuildGroundFan(1.5f, 60f), _blockFanMaterial,
			new Vector3(0f, 0.02f, 0f));
		_playerRoot.AddChild(_blockFan);

		_swingMaterial = Visuals.MakeMaterial(new Color(1f, 0.95f, 0.7f, 0.2f), unshaded: true, transparent: true);
		_swingArc = Visuals.MakeMesh("SwingArc", Visuals.BuildGroundFan(2f, 60f), _swingMaterial, new Vector3(0f, 0.02f, 0f));
		_swingArc.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_swingArc.Visible = false;
		AddChild(_swingArc);

		_dummyRoot = new Node3D { Name = "DummyRoot" };
		AddChild(_dummyRoot);
		EnemyRig = FighterRig.Build("EnemyRig", new Color(0.85f, 0.32f, 0.25f), new Color(0.98f, 0.78f, 0.62f), 0.92f);
		EnemyRig.Weapon.Mesh = Visuals.Box(0.12f, 0.12f, 1.45f);
		EnemyRig.Weapon.Position = new Vector3(0f, 0f, -0.72f);
		_dummyRoot.AddChild(EnemyRig);
		_dummyLabel = new Label3D
		{
			Name = "DummyLabel",
			Text = "DUMMY",
			FontSize = 48,
			Position = new Vector3(0f, 2.25f, 0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = false,
			Modulate = Colors.White,
			OutlineSize = 6,
		};
		_dummyRoot.AddChild(_dummyLabel);

		_telegraphMaterial = Visuals.MakeMaterial(new Color(1f, 0.85f, 0.25f, 0.22f), unshaded: true, transparent: true);
		_telegraph = Visuals.MakeMesh("Telegraph", Visuals.BuildGroundFan(2.4f, 55f), _telegraphMaterial, new Vector3(0f, 0.03f, 0f));
		_telegraph.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_telegraph.Visible = false;
		AddChild(_telegraph);

		_tellLabel = new Label3D
		{
			Name = "TellLabel",
			Text = "",
			FontSize = 44,
			Position = new Vector3(0f, 2.6f, 0f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			OutlineSize = 8,
			Visible = false,
		};
		AddChild(_tellLabel);

		Fx = new CombatFx { Name = "Fx" }.Build();
		AddChild(Fx);

		_cameraRig = new Node3D { Name = "CameraRig", Position = new Vector3(-3.2f, 1.5f, 0f) };
		AddChild(_cameraRig);
		_camera = new Camera3D
		{
			Name = "Camera",
			Position = _cameraRest,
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
		AddKey("jump", Key.Space);
		AddKey("dash", Key.Shift);
		AddKey("block", Key.Key1);
		AddKey("burst", Key.Key2);
		AddKey("sweep", Key.Key3);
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
