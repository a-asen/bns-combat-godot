using Godot;

namespace BnsCombat3D;

public enum ControlIntent
{
	None,
	StanceSwitch,
	ContextAction,
	DodgeLeft,
	DodgeRight,
}

/// <summary>
/// Double-tap resolution for Q (dodge left) and E (dodge right / context action).
///
/// Single non-urgent presses are deferred by one short window so a second press
/// can turn them into a directional dodge. Urgent presses (a live riposte window
/// or a ready escape) always fire immediately, so reaction input never waits;
/// a second E after that urgent press is the right dodge.
/// </summary>
public sealed class ControlBuffer
{
	public float Window = CombatModel.DoubleTapWindow;

	private float _qWindow;
	private float _eWindow;
	private float _qPending;
	private float _ePending;

	public bool HasPending => _qPending > 0f || _ePending > 0f;

	public void Reset()
	{
		_qWindow = 0f;
		_eWindow = 0f;
		_qPending = 0f;
		_ePending = 0f;
	}

	/// <summary>Any other combat input drops deferred single taps.</summary>
	public void CancelPending()
	{
		_qWindow = 0f;
		_eWindow = 0f;
		_qPending = 0f;
		_ePending = 0f;
	}

	public ControlIntent PressQ()
	{
		if (_qWindow > 0f)
		{
			CancelPending();
			return ControlIntent.DodgeLeft;
		}

		// At most one intent may be pending: a Q press drops any deferred E.
		CancelPending();
		_qPending = Window;
		_qWindow = Window;
		return ControlIntent.None;
	}

	public ControlIntent PressE(bool urgent)
	{
		if (urgent)
		{
			// Reaction input is never delayed: act now and only arm the E window so a
			// follow-up E becomes the right dodge. Any deferred Q (and its window) is
			// dropped, otherwise a later Q could still fire a phantom dodge.
			CancelPending();
			_eWindow = Window;
			return ControlIntent.ContextAction;
		}

		if (_eWindow > 0f)
		{
			CancelPending();
			return ControlIntent.DodgeRight;
		}

		// At most one intent may be pending: an E press drops any deferred Q.
		CancelPending();
		_ePending = Window;
		_eWindow = Window;
		return ControlIntent.None;
	}

	/// <summary>Advances the windows; returns a deferred single action when it expires.</summary>
	public ControlIntent Tick(float dt)
	{
		_qWindow = Mathf.Max(0f, _qWindow - dt);
		_eWindow = Mathf.Max(0f, _eWindow - dt);

		var intent = ControlIntent.None;
		if (_qPending > 0f)
		{
			_qPending -= dt;
			if (_qPending <= 0f)
			{
				_qPending = 0f;
				_qWindow = 0f;
				intent = ControlIntent.StanceSwitch;
			}
		}

		if (_ePending > 0f)
		{
			_ePending -= dt;
			if (_ePending <= 0f)
			{
				_ePending = 0f;
				_eWindow = 0f;
				return ControlIntent.ContextAction;
			}
		}

		return intent;
	}
}
