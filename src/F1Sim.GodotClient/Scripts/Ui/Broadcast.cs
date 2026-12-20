using System;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Shared typography, safe margins and touch targets for the broadcast screens.</summary>
public static class Broadcast
{
    public static readonly Color Red = new("FF354A"), Ink = new("090E18"), Surface = new("161F30"),
        White = new("F5F8FF"), Muted = new("A2B2CA"), Line = new("35425A"), Green = new("5CE9B0");
    public static Font Bold => GD.Load<FontFile>("res://ui/themes/Barlow-Bold.ttf");
    public static Font Display => GD.Load<FontFile>("res://ui/themes/Barlow-BlackItalic.ttf");

    public static MarginContainer Mount(Control root)
    {
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var backdrop = new BroadcastBackdrop();
        root.AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var area = new MarginContainer { Name = "SafeArea" };
        root.AddChild(area);
        area.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        ApplySafeArea(area, 56, 36);
        return area;
    }

    public static void ApplySafeArea(MarginContainer area, int horizontal = 0, int vertical = 0)
    {
        void Update()
        {
            var bounds = DisplayServer.GetDisplaySafeArea();
            var window = DisplayServer.WindowGetSize();
            bool mobile = OS.HasFeature("mobile") && window.X > 0 && window.Y > 0 && bounds.HasArea();
            Vector2 scale = mobile ? area.GetViewportRect().Size / (Vector2)window : Vector2.Zero;
            int Margin(int inset, float factor, int min) => min + Mathf.CeilToInt(Mathf.Max(0, inset) * factor);
            area.AddThemeConstantOverride("margin_left", Margin(bounds.Position.X, scale.X, horizontal));
            area.AddThemeConstantOverride("margin_top", Margin(bounds.Position.Y, scale.Y, vertical));
            area.AddThemeConstantOverride("margin_right", Margin(window.X - bounds.End.X, scale.X, horizontal));
            area.AddThemeConstantOverride("margin_bottom", Margin(window.Y - bounds.End.Y, scale.Y, vertical));
        }
        void Bind()
        {
            Update();
            area.Resized += Update;
        }
        if (area.IsInsideTree()) Bind();
        else area.Ready += Bind;
    }

    public static Label Text(string text, int size = 24, Color? color = null, bool bold = false)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeColorOverride("font_color", color ?? White);
        label.AddThemeFontSizeOverride("font_size", size);
        if (bold) label.AddThemeFontOverride("font", Bold);
        return label;
    }

    public static StyleBoxFlat Box(Color color, int padding = 0, int radius = 9, Color? border = null)
    {
        var box = new StyleBoxFlat { BgColor = color };
        box.SetCornerRadiusAll(radius);
        box.SetContentMarginAll(padding);
        if (border.HasValue) { box.SetBorderWidthAll(1); box.BorderColor = border.Value; }
        return box;
    }

    public static Button Button(string text, Action? action = null, bool primary = false)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand, CustomMinimumSize = new Vector2(0, 62) };
        button.AddThemeFontSizeOverride("font_size", 24);
        button.AddThemeStyleboxOverride("normal", Box(primary ? new Color("DC1436") : Surface, 12, 8, primary ? null : Line));
        button.AddThemeStyleboxOverride("hover", Box(primary ? Red : new Color("293852"), 12, 8, primary ? null : Muted));
        button.AddThemeStyleboxOverride("pressed", Box(primary ? new Color("AD0F2E") : Line, 12, 8));
        button.AddThemeStyleboxOverride("disabled", Box(new Color("121A28"), 12, 8));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        button.AddThemeColorOverride("font_disabled_color", Muted);
        if (action != null) button.Pressed += action;
        return button;
    }

    public static PanelContainer Panel(int padding = 24)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Box(new Color("111B2BF5"), padding, 13, Line));
        return panel;
    }

    public static VBoxContainer VBox(int gap = 12)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", gap);
        return box;
    }

    public static HBoxContainer HBox(int gap = 12)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", gap);
        return box;
    }
}
