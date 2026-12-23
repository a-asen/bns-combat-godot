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
			$"HP {Model.PlayerHp}/{CombatModel.MaxPlayerHp}   Focus {Model.Focus}/{CombatModel.MaxFocus}   Stance: {Model.StanceName()}   {Model.BlockStatus()}",
			HorizontalAlignment.Left, -1, 20, Ink);
		DrawString(font, new Vector2(panelLeft + 8f, 34f),
			$"Dummy HP {Model.DummyHp}/{CombatModel.MaxDummyHp}",
			HorizontalAlignment.Left, -1, 18, new Color(1f, 0.75f, 0.65f));
		DrawString(font, new Vector2(18f, 62f), Model.GetContextHint(), HorizontalAlignment.Left, -1, 17, Hint);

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

		var barWidth = 180f;
		DrawRect(new Rect2(18f, size.Y - 96f, barWidth, 10f), new Color(0.16f, 0.18f, 0.22f));
		DrawRect(new Rect2(18f, size.Y - 96f, barWidth * Model.BlockRatio(), 10f), new Color(0.3f, 0.85f, 1f));
		DrawString(font, new Vector2(206f, size.Y - 86f), "guard meter", HorizontalAlignment.Left, -1, 12, Dim);

		DrawString(font, new Vector2(18f, size.Y - 62f), Message, HorizontalAlignment.Left, -1, 16, Ink);
		DrawString(font, new Vector2(18f, size.Y - 34f),
			"WASD move | Mouse camera aim | Tab soft lock | LMB attack | RMB block in Guard / Focus burst in Flow",
			HorizontalAlignment.Left, -1, 13, Dim);
		DrawString(font, new Vector2(18f, size.Y - 14f),
			"Q stance | Space dodge | Shift dash | F grab / throw | C launcher / aerial | E context | R reset | Esc quit",
			HorizontalAlignment.Left, -1, 13, Dim);
	}
}
