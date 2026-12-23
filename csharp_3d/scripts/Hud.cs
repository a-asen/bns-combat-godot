using Godot;

namespace BnsCombat3D;

/// <summary>Readable gray-box HUD drawn with plain Control primitives.</summary>
public partial class Hud : Control
{
	public CombatModel Model;
	public string Message = "";

	private static readonly Color Ink = new(0.92f, 0.94f, 1.0f);
	private static readonly Color Dim = new(0.62f, 0.7f, 0.8f);
	private static readonly Color Hint = new(1.0f, 0.85f, 0.4f);
	private static readonly Color ReadyColor = new(0.55f, 0.62f, 0.72f);
	private static readonly Color Cooling = new(1.0f, 0.82f, 0.38f);
	private static readonly Color GuardColor = new(0.35f, 0.85f, 1f);
	private static readonly Color ContextColor = new(1f, 0.92f, 0.45f);
	private static readonly Color IdleColor = new(0.6f, 0.66f, 0.76f);

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Ignore;
	}

	public override void _Draw()
	{
		if (Model == null)
		{
			return;
		}

		var font = GetThemeDefaultFont();
		var size = Size;
		var panelLeft = size.X - 252f;
		var panelTop = 104f;
		var rowHeight = 22f;

		DrawRect(new Rect2(panelLeft, panelTop, 240f, (rowHeight * CombatModel.ActionOrder.Length) + 40f),
			new Color(0.06f, 0.08f, 0.12f, 0.72f));
		DrawRect(new Rect2(panelLeft, panelTop, 240f, (rowHeight * CombatModel.ActionOrder.Length) + 40f),
			new Color(0.25f, 0.32f, 0.42f, 0.9f), false, 1f);

		DrawString(font, new Vector2(18f, 34f),
			$"HP {Model.PlayerHp}/{CombatModel.MaxPlayerHp}   Focus {Model.Focus}/{CombatModel.MaxFocus}   Stance: {Model.StanceName()}",
			HorizontalAlignment.Left, -1, 20, Ink);
		DrawString(font, new Vector2(panelLeft + 8f, 34f),
			$"Dummy HP {Model.DummyHp}/{CombatModel.MaxDummyHp}",
			HorizontalAlignment.Left, -1, 18, new Color(1f, 0.75f, 0.65f));
		DrawString(font, new Vector2(18f, 62f), Model.GetContextHint(), HorizontalAlignment.Left, -1, 17, Hint);

		// Timed guard badge: active window remaining or downtime remaining.
		var guardRect = new Rect2(18f, 74f, 170f, 24f);
		var guardUp = Model.Blocking;
		var guardColor = guardUp ? GuardColor : (Model.BlockDowntimeLeft() > 0f ? Cooling : Dim);
		DrawRect(guardRect, guardUp ? new Color(0.12f, 0.3f, 0.42f, 0.9f) : new Color(0.1f, 0.12f, 0.16f, 0.85f));
		DrawRect(guardRect, guardColor, false, 1f);
		DrawString(font, new Vector2(guardRect.Position.X + 8f, guardRect.Position.Y + 17f),
			$"1 {Model.BlockStatus()}", HorizontalAlignment.Left, -1, 13, guardColor);
		var guardBar = new Rect2(guardRect.Position.X + 4f, guardRect.Position.Y + 19f, guardRect.Size.X - 8f, 3f);
		DrawRect(guardBar, new Color(0.08f, 0.1f, 0.14f, 0.9f));
		var guardFill = guardUp ? Model.BlockActiveRatio() : 1f - Mathf.Clamp(Model.BlockDowntimeLeft() / CombatModel.BlockDowntimeDuration, 0f, 1f);
		DrawRect(new Rect2(guardBar.Position, new Vector2(guardBar.Size.X * guardFill, guardBar.Size.Y)), guardColor);

		DrawString(font, new Vector2(panelLeft + 8f, panelTop + 18f), "COOLDOWNS",
			HorizontalAlignment.Left, -1, 12, Dim);
		for (var i = 0; i < CombatModel.ActionOrder.Length; i++)
		{
			var action = CombatModel.ActionOrder[i];
			var left = Model.CooldownLeft(action);
			var ready = left <= 0f;
			var color = ready ? ReadyColor : Cooling;
			var y = panelTop + 40f + (rowHeight * i);
			DrawString(font, new Vector2(panelLeft + 8f, y), CombatModel.CooldownLabels[action],
				HorizontalAlignment.Left, -1, 13, color);
			DrawString(font, new Vector2(panelLeft + 8f, y), ready ? "ready" : $"{left:0.0}s",
				HorizontalAlignment.Right, 224f, 13, color);
		}

		// Prominent contextual E prompt so the action is readable at a glance.
		var prompt = Model.ContextPromptText();
		var promptName = Model.ContextActionName();
		var promptColor = promptName.Length == 0 ? IdleColor : ContextColor;
		var promptRect = new Rect2((size.X * 0.5f) - 210f, size.Y - 150f, 420f, 40f);
		DrawRect(promptRect, new Color(0.06f, 0.08f, 0.12f, 0.82f));
		DrawRect(promptRect, promptName.Length == 0 ? new Color(0.3f, 0.36f, 0.45f) : ContextColor, false, 1f);
		DrawString(font, new Vector2(promptRect.Position.X + 10f, promptRect.Position.Y + 27f), prompt,
			HorizontalAlignment.Center, 400f, 20, promptColor);

		DrawString(font, new Vector2(18f, size.Y - 62f), Message, HorizontalAlignment.Left, -1, 16, Ink);
		DrawString(font, new Vector2(18f, size.Y - 34f),
			"WASD move | Mouse aim | Tab soft lock | LMB left jab | RMB right jab | 1 guard (1s up / 3s down) | 2 Focus burst | 3 sweep",
			HorizontalAlignment.Left, -1, 13, Dim);
		DrawString(font, new Vector2(18f, size.Y - 14f),
			"Q stance (tap) / dodge-left (double tap) | E context (tap) / dodge-right (double tap) | Space jump | Shift dash | F grab/throw | C launcher/aerial | R reset | Esc quit",
			HorizontalAlignment.Left, -1, 13, Dim);
	}
}
