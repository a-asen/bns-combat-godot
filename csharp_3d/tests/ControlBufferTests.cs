using Godot;

namespace BnsCombat3D.Tests;

/// <summary>
/// Double-tap resolution: single Q/E stay available, a double tap becomes a
/// directional dodge, and urgent reaction input is never delayed.
/// </summary>
public static class ControlBufferTests
{
	public static void Run(Checker c)
	{
		var single = new ControlBuffer();
		c.Check(single.PressQ() == ControlIntent.None, "a single Q press is deferred, not acted on");
		c.Check(single.HasPending, "the single Q press is pending");
		c.Check(single.Tick(0.1f) == ControlIntent.None, "the deferred Q has not fired yet");
		c.Check(single.Tick(0.25f) == ControlIntent.StanceSwitch, "a single Q becomes a stance switch after the window");
		c.Check(single.Tick(1f) == ControlIntent.None, "the stance switch fires exactly once");

		var doubleQ = new ControlBuffer();
		doubleQ.PressQ();
		doubleQ.Tick(0.1f);
		c.Check(doubleQ.PressQ() == ControlIntent.DodgeLeft, "the second Q tap is the left dodge");
		c.Check(doubleQ.Tick(1f) == ControlIntent.None, "a double Q tap never also switches stance");

		var singleE = new ControlBuffer();
		c.Check(singleE.PressE(false) == ControlIntent.None, "a non-urgent E press is deferred");
		c.Check(singleE.Tick(0.31f) == ControlIntent.ContextAction, "a single E becomes the context action");

		var doubleE = new ControlBuffer();
		doubleE.PressE(false);
		doubleE.Tick(0.1f);
		c.Check(doubleE.PressE(false) == ControlIntent.DodgeRight, "the second E tap is the right dodge");
		c.Check(doubleE.Tick(1f) == ControlIntent.None, "a double E tap never also fires the context action");

		var urgent = new ControlBuffer();
		c.Check(urgent.PressE(true) == ControlIntent.ContextAction, "an urgent E fires immediately");
		c.Check(urgent.PressE(false) == ControlIntent.DodgeRight,
			"a second E after an urgent one is the right dodge");
		c.Check(urgent.Tick(1f) == ControlIntent.None, "an urgent E never leaves a deferred action behind");

		var mixed = new ControlBuffer();
		mixed.PressE(false);
		mixed.Tick(0.1f);
		c.Check(mixed.PressE(true) == ControlIntent.ContextAction,
			"an urgent second E is still handled immediately");
		c.Check(mixed.Tick(1f) == ControlIntent.None, "the deferred single action is dropped, not doubled");

		var cancelled = new ControlBuffer();
		cancelled.PressQ();
		cancelled.CancelPending();
		c.Check(cancelled.Tick(1f) == ControlIntent.None, "another combat input drops a deferred tap");
		c.Check(!cancelled.HasPending, "no pending action survives a cancel");

		var late = new ControlBuffer();
		c.Check(late.PressQ() == ControlIntent.None, "the first Q press is deferred");
		c.Check(late.Tick(0.35f) == ControlIntent.StanceSwitch, "the late single Q still switches stance");
		c.Check(late.PressQ() == ControlIntent.None, "a Q press after the window starts a new single tap");
		c.Check(late.Tick(0.35f) == ControlIntent.StanceSwitch, "and it switches stance once more");

		// Overlap regressions: at most one intent may ever be pending.
		var qThenUrgentE = new ControlBuffer();
		qThenUrgentE.PressQ();
		c.Check(qThenUrgentE.PressE(true) == ControlIntent.ContextAction, "urgent E fires while Q is pending");
		c.Check(qThenUrgentE.PressQ() == ControlIntent.None,
			"a Q press after an urgent E is a fresh single tap, not a phantom left dodge");
		c.Check(qThenUrgentE.Tick(0.31f) == ControlIntent.StanceSwitch,
			"that fresh Q press still becomes a stance switch");

		var qThenSoftE = new ControlBuffer();
		qThenSoftE.PressQ();
		c.Check(qThenSoftE.PressE(false) == ControlIntent.None, "a non-urgent E replaces the pending Q");
		c.Check(qThenSoftE.Tick(0.31f) == ControlIntent.ContextAction,
			"the pending E fires the context action once");
		c.Check(qThenSoftE.Tick(1f) == ControlIntent.None,
			"the dropped stance switch never fires afterwards");
		c.Check(!qThenSoftE.HasPending, "nothing stays pending after the overlap resolves");
		var qAfterSoftE = new ControlBuffer();
		qAfterSoftE.PressQ();
		qAfterSoftE.PressE(false);
		c.Check(qAfterSoftE.PressQ() == ControlIntent.None,
			"a Q press after a deferred E is a fresh single tap, not a phantom left dodge");
		c.Check(qAfterSoftE.Tick(0.31f) == ControlIntent.StanceSwitch,
			"and that fresh tap still switches stance");

		var reset = new ControlBuffer();
		reset.PressE(false);
		reset.Reset();
		c.Check(reset.Tick(1f) == ControlIntent.None, "Reset clears any buffered tap");
	}
}
