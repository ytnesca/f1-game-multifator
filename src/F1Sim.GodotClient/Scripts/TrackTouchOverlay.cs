using System;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.InputMobile;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Draw the same regions used for hit testing. Driving pads never receive GUI focus.</summary>
public partial class TrackTouchOverlay : Control
{
    private const int MouseId = -2;
    public MultiSchemeInputAndCameraDirector Director { get; init; } = null!;
    private TrackTouchInput Touch => Director.Touch;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        FocusMode = FocusModeEnum.None;
        MouseFilter = MouseFilterEnum.Ignore;

        var bar = new HBoxContainer { Position = new Vector2(16, 225) };
        AddChild(bar);
        void Option(string label, Action change)
        {
            var button = new Button
            {
                Text = label, FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(120, 54)
            };
            button.Pressed += () => { change(); LayoutPads(); };
            bar.AddChild(button);
        }

        Option("Duas setas", () => Director.ActiveControlScheme = ControlInputTag.MobileCasual2Buttons);
        Option("Volante virtual", () => Director.ActiveControlScheme = ControlInputTag.MobileVirtualWheel);
        Option("Giroscópio", () => Director.ActiveControlScheme = ControlInputTag.MobileGyroscope);
        Option("Pedais +/-", () => Director.MobilePedalScale =
            Director.MobilePedalScale >= 1.25f ? 0.85f : Director.MobilePedalScale + 0.2f);
        Resized += LayoutPads;
        VisibilityChanged += LayoutPads;
        LayoutPads();
    }

    private void LayoutPads()
    {
        Touch.Layout(Size.X, Size.Y, Director.ActiveControlScheme, Director.AnalogSideThrottle,
            Director.MobilePedalScale, Director.MobilePedalHorizontalInsetPx);
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (Director != null && (long)what is NotificationApplicationFocusOut or NotificationWMWindowFocusOut
            or NotificationPaused or NotificationExitTree)
        {
            Touch.Reset();
            if (IsInsideTree()) QueueRedraw();
        }
    }

    public override void _Input(InputEvent e)
    {
        if (!IsVisibleInTree() || e.Device == InputEvent.DeviceIdEmulation) return;
        if (Touch.Analog != Director.AnalogSideThrottle) LayoutPads();

        bool Handle(int index, Vector2 screen, bool pressed, bool canceled, bool drag)
        {
            Vector2 pos = GetGlobalTransformWithCanvas().AffineInverse() * screen;
            if (drag) return Touch.Drag(index, pos.X, pos.Y);
            if (!pressed || canceled) return Touch.Release(index, canceled);
            return Touch.Press(index, pos.X, pos.Y);
        }

        bool handled = e switch
        {
            InputEventScreenTouch t => Handle(t.Index, t.Position, t.Pressed, t.Canceled, false),
            InputEventScreenDrag d => Handle(d.Index, d.Position, true, false, true),
            InputEventMouseButton b when b.ButtonIndex == MouseButton.Left =>
                Handle(MouseId, b.Position, b.Pressed, b.Canceled, false),
            InputEventMouseMotion m => Handle(MouseId, m.Position, true, false, true),
            _ => false
        };
        if (!handled) return;
        GetViewport().SetInputAsHandled();
        QueueRedraw();
    }

    // Run from the Godot smoke test. Send real viewport events without requiring a touchscreen.
    public static bool VerifyTouchOverlay(Control parent)
    {
        var overlay = new TrackTouchOverlay { Director = new MultiSchemeInputAndCameraDirector() };
        parent.AddChild(overlay);
        var viewport = parent.GetViewport();
        var focus = viewport.GuiGetFocusOwner();
        var input = overlay.Touch;
        Vector2 At(Pad pad)
        {
            var rect = input.Region(pad);
            return overlay.GetGlobalTransformWithCanvas() *
                new Vector2(rect.X + rect.Width * 0.5f, rect.Y + 6);
        }

        void Press(int index, Pad target)
        {
            using var e = new InputEventScreenTouch { Index = index, Position = At(target), Pressed = true };
            viewport.PushInput(e, true);
        }

        Press(0, Pad.Throttle);
        bool instant = input.Sample().Throttle01 == 1f;
        Press(1, Pad.Left);
        Press(2, Pad.Higher);
        var command = input.Sample();
        using var drag = new InputEventScreenDrag { Index = 1, Position = At(Pad.Right) };
        viewport.PushInput(drag, true);
        var afterDrag = input.Sample();
        bool success = instant && command.Throttle01 == 1f && command.SteerMinus1To1 == -1f &&
            command.UpshiftEdge && !afterDrag.UpshiftEdge && afterDrag.SteerMinus1To1 == 1f &&
            afterDrag.Throttle01 == 1f && overlay.FocusMode == FocusModeEnum.None &&
            viewport.GuiGetFocusOwner() == focus;
        overlay.Hide();
        var paused = input.Sample();
        overlay.QueueFree();
        success &= paused.Throttle01 == 0 && paused.SteerMinus1To1 == 0;
        GD.Print($"[SMOKE-TEST] Toques 0/1/2 + arraste, foco inalterado e pausa: {success}");
        return success;
    }

    public override void _Draw()
    {
        for (Pad pad = Pad.Left; pad <= Pad.Higher; pad++)
        {
            var bounds = Touch.Region(pad);
            if (bounds.Width == 0) continue;
            var rect = new Rect2(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            float level = Touch.Pressure(pad);
            Color accent = pad == Pad.Brake ? new Color("ff855e") : new Color("65f4df");
            DrawRect(rect, new Color("07151ede"));
            if (pad == Pad.Throttle && Touch.Analog)
            {
                var inner = rect.Grow(-12);
                float y = inner.End.Y - inner.Size.Y * level;
                DrawRect(new Rect2(inner.Position.X, y, inner.Size.X, inner.End.Y - y), accent with { A = 0.36f });
                DrawLine(new Vector2(inner.Position.X, y), new Vector2(inner.End.X, y), accent, 5);
            }
            else if (pad == Pad.Wheel)
            {
                float x = rect.GetCenter().X + level * (rect.Size.X * 0.5f - 12);
                DrawLine(new Vector2(x, rect.Position.Y + 8), new Vector2(x, rect.End.Y - 8), accent, 6);
            }
            else if (level != 0) DrawRect(rect, accent with { A = 0.38f });

            DrawRect(rect, level == 0 ? new Color("6e8d9a") : accent, false, 2);
            string label = pad switch
            {
                Pad.Left => "◄ ESQ", Pad.Right => "DIR ►", Pad.Wheel => "◄  DIREÇÃO  ►",
                Pad.Clutch => "BITE 50%", Pad.Ers => "ERS", Pad.Drs => "DRS / X",
                Pad.Brake => "FREIO", Pad.Higher => "+", Pad.Lower => "−",
                Pad.Throttle when Touch.Analog => $"{level * 100:0}%",
                _ => "ACEL."
            };
            int fontSize = pad is Pad.Higher or Pad.Lower ? 36 : 20;
            DrawString(ThemeDB.FallbackFont, new Vector2(bounds.X, rect.GetCenter().Y + fontSize * 0.36f),
                label, HorizontalAlignment.Center, bounds.Width, fontSize, Colors.White);
        }
    }
}
