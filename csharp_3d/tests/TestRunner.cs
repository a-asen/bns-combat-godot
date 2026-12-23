using Godot;

namespace BnsCombat3D.Tests;

/// <summary>
/// Headless test entry point. Run with:
///   godot --headless --path . scenes/TestRunner.tscn
/// Exits with a non-zero status when any check fails.
/// </summary>
public partial class TestRunner : Node
{
	public override void _Ready()
	{
		var checker = new Checker();
		ModelTests.Run(checker);
		ArenaTests.Run(checker);
		ControlBufferTests.Run(checker);
		SceneTests.Run(checker, this);
		GD.Print($"{checker.Checks} checks, {checker.Failures} failures");
		GetTree().Quit(checker.Failures == 0 ? 0 : 1);
	}
}
