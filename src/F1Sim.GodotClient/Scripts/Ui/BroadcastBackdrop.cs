using System;
using Godot;

namespace F1Sim.GodotClient.Scripts;

// The front end is a 1600 x 900 composition. Extend the horizon on wide screens.
internal partial class BroadcastBackdrop : Control
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        if (Size.X <= 1 || Size.Y <= 1) return;
        DrawRect(new Rect2(Vector2.Zero, Size), Broadcast.Ink);
        for (int i = 0; i < 26; i++)
        {
            Vector2 p = new(Size.X - 22 * i, 0);
            DrawLine(p, p + new Vector2(-370, 580), new Color("192439"), 1);
        }
        DrawColoredPolygon([new(0, Size.Y * 0.45f), new(Size.X, 0), Size, new(0, Size.Y)], new Color("0C1321"));
        DrawColoredPolygon([new(0, Size.Y * 0.82f), new(Size.X, Size.Y * 0.64f), Size, new(0, Size.Y)], new Color("080D17"));
    }
}

internal partial class BroadcastHero : Control
{
    public bool Splash { get; init; }
    private Texture2D? _car;
    private bool _carLoaded;
    private readonly GradientTexture2D _glow = new()
    {
        Width = 640, Height = 400, Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
        Gradient = new Gradient { Colors = [new Color("C4213D95"), new Color("6B183A00")] }
    };

    public static void Install(Control parent, bool splash)
    {
        var art = new BroadcastHero { Splash = splash, MouseFilter = MouseFilterEnum.Ignore };
        parent.AddChild(art);
        if (parent.GetChildCount() > 1) parent.MoveChild(art, 1);
        art.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        art.Resized += art.QueueRedraw;
    }

    private Texture2D? EnsureCarTexture()
    {
        if (_carLoaded) return _car;
        _carLoaded = true;
        try { _car = GD.Load<Texture2D>("res://ui/themes/FormulaHero.svg"); }
        catch (Exception ex) { GD.PushWarning($"Hero texture indisponível: {ex.Message}"); }
        return _car;
    }

    public override void _Draw()
    {
        if (Size.X <= 1 || Size.Y <= 1) return;
        var center = new Vector2(Size.X * (Splash ? 0.5f : 0.69f), Size.Y * (Splash ? 0.535f : 0.51f));
        float width = Mathf.Min(Size.X * (Splash ? 0.77f : 0.63f), Size.Y * (Splash ? 1.38f : 1.34f));
        if (width <= 1) return;
        float horizon = center.Y + width * 0.13f;
        DrawTextureRect(_glow, new Rect2(center - new Vector2(width * 0.77f, width * 0.53f),
            new Vector2(width * 1.6f, width)), false);
        // Banked racing stripes, clipped by the horizon.
        float left = center.X - width * 0.16f;
        void Stripe(float x, float span, Color color)
        {
            float a = left + x * width, b = a + span * width, shift = horizon * 0.72f + (Splash ? width * 0.18f : 0);
            DrawColoredPolygon([new(a, horizon), new(a + shift, 0), new(b + shift, 0), new(b, horizon)], color);
        }
        Stripe(-0.086f, 0.007f, new Color("FF435B99"));
        Stripe(-0.063f, 0.031f, new Color("DA1434"));
        Stripe(-0.016f, 0.29f, new Color("AF102E"));
        Stripe(0.29f, 0.08f, new Color("F52340"));
        for (int i = 0; i < 24; i++) Stripe(0.386f + i * 0.008f, 0.002f, new Color(1, 0.22f, 0.32f, 0.56f - i * 0.022f));

        for (int i = 1; i <= 48; i++)
        {
            float run = width * (0.09f + i * 17 % 29 / 38f);
            Vector2 right = new(Size.X, center.Y + width * ((i * 41 % 53) - 34) * 0.006f);
            DrawLine(right - new Vector2(run, 0), right,
                i % 4 == 0 ? new Color("FF385D76") : new Color("98AFD036"), i % 5 == 0 ? 3 : 1);
        }
        DrawLine(new Vector2(0, horizon), new Vector2(Size.X, horizon), new Color("FF445988"), 2);
        for (int i = 1; i < 12; i++)
        {
            float y = horizon + i * i * width * 0.0026f;
            DrawLine(new Vector2(0, y), new Vector2(Size.X, y), new Color("8996B613"), 1);
        }
        var car = EnsureCarTexture();
        if (car != null && car.GetWidth() > 0 && car.GetHeight() > 0)
        {
            float h = width * car.GetHeight() / car.GetWidth();
            DrawTextureRect(car, new Rect2(center - new Vector2(width, h) * 0.5f, new Vector2(width, h)), false);
        }
    }
}

internal partial class Wordmark : Control
{
    public int Pixels { get; init; } = 92;
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Pixels * 3.9f, Pixels * 1.26f);
    }
    public override void _Draw()
    {
        if (Size.X <= 1 || Size.Y <= 1) return;
        Font font = Broadcast.Display;
        Font bold = Broadcast.Bold;
        if (font == null || bold == null) return;
        float a = font.GetStringSize("F1", fontSize: Pixels).X;
        float b = font.GetStringSize("SIM", fontSize: Pixels).X;
        float start = (Size.X - a - b) * 0.5f;
        float baseline = Pixels * 0.76f;
        DrawString(font, new Vector2(start, baseline), "F1", fontSize: Pixels, modulate: Broadcast.White);
        DrawString(font, new Vector2(start + a, baseline), "SIM", fontSize: Pixels, modulate: Broadcast.Red);
        int small = Mathf.RoundToInt(Pixels * 0.23f);
        float years = bold.GetStringSize("1950  –  2026", fontSize: small).X;
        float textX = (Size.X - years) * 0.5f;
        DrawString(bold, new Vector2(textX, Pixels * 1.09f), "1950  –  2026", fontSize: small);
        DrawLine(new(start, Pixels), new(textX - 15, Pixels), Broadcast.Red, 3);
        DrawLine(new(Size.X - textX + 15, Pixels), new(Size.X - start, Pixels), Broadcast.Red, 3);
    }
}
