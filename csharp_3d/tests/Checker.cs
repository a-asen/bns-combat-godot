using Godot;

namespace BnsCombat3D.Tests;

/// <summary>Minimal check counter shared by the C# test suites.</summary>
public sealed class Checker
{
	public int Checks { get; private set; }
	public int Failures { get; private set; }

	public void Check(bool condition, string description)
	{
		Checks++;
		if (condition)
		{
			return;
		}

		Failures++;
		GD.PushError($"FAIL: {description}");
	}
}
