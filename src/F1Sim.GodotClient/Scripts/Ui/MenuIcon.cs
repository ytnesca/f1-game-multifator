using Godot;

namespace F1Sim.GodotClient.Scripts;

internal partial class MenuIcon : Control
{
    public int Index { get; init; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        var white = Broadcast.White;
        Vector2 P(float x, float y) => new(39 + x, Size.Y * 0.5f + y);
        void L(float x, float y, float endX, float endY) => DrawLine(P(x, y), P(endX, endY), white, 2.6f, true);
        void Ring(float x, float y, float r) => DrawArc(P(x, y), r, 0, Mathf.Tau, 32, white, 2.4f, true);
        switch (Index)
        {
            case 0:
                DrawColoredPolygon([P(-8, -13), P(13, 0), P(-8, 13)], white);
                break;
            case 1:
                Ring(-4, -6, 6);
                DrawArc(P(-4, 12), 10, Mathf.Pi, Mathf.Tau, 20, white, 2.6f, true);
                DrawArc(P(6, -6), 6, -1.5f, 1.5f, 16, white, 2.6f, true);
                DrawArc(P(6, 12), 10, -1.4f, 0, 16, white, 2.6f, true);
                break;
            case 2:
                for (int i = -1; i <= 1; i++)
                {
                    float x = i == 0 ? 5 : -5, y = i * 10;
                    L(-14, y, x - 3, y); Ring(x, y, 3); L(x + 3, y, 14, y);
                }
                break;
            case 3:
                L(-9, -12, 9, -12); L(0, 5, 0, 12); L(-7, 12, 7, 12);
                DrawArc(P(0, -4), 9, 0, Mathf.Pi, 24, white, 2.6f, true);
                foreach (int s in new[] { -1, 1 })
                {
                    L(s * 9, -12, s * 9, -4); L(s * 9, -9, s * 15, -9);
                    L(s * 15, -9, s * 13, -3); L(s * 13, -3, s * 8, 0);
                }
                break;
            case 4:
                DrawRect(new Rect2(P(-11, -6), new Vector2(22, 18)), white, false, 2.5f);
                DrawArc(P(0, -6), 6, Mathf.Pi, Mathf.Tau, 18, white, 2.5f, true);
                break;
            case 5:
                Ring(0, 0, 13); DrawCircle(P(0, -6), 1.9f, white); L(0, -2, 0, 7);
                break;
        }
        float arrow = Size.X - 74;
        L(arrow, -7, arrow + 7, 0);
        L(arrow + 7, 0, arrow, 7);
    }
}
