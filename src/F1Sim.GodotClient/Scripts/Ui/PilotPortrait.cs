using System;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Vector preview for the paddock card. All measurements are relative to its centre.</summary>
internal partial class PilotPortrait : Control
{
    public PilotProfile Pilot { get; init; } = null!;
    public bool Helmet { get; init; }
    public string? Outfit { get; init; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        CustomMinimumSize = new(370, 286);
        Resized += QueueRedraw;
    }

    private void Poly(Color color, params Vector2[] pts) => DrawColoredPolygon(pts, color);
    private void Stroke(Color color, float width, params Vector2[] pts) => DrawPolyline(pts, color, width, true);

    public override void _Draw()
    {
        float scale = Math.Min(Size.X / 455f, Size.Y / 404f);
        DrawSetTransform(Size / 2f, 0, Vector2.One * scale);
        DrawCircle(Vector2.Zero, 188, new Color("18253B"), true, -1, true);
        for (int i = -6; i < 7; i++)
        {
            DrawLine(new(-197, 26 * i), new(-181, 26 * i), Broadcast.Line, 2);
            DrawLine(new(181, 26 * i), new(197, 26 * i), Broadcast.Line, 2);
        }
        DrawArc(Vector2.Zero, 188, -2.96f, -1.75f, 50, Broadcast.Red, 5, true);
        DrawArc(Vector2.Zero, 188, -1.6f, -0.22f, 50, Broadcast.Line, 3, true);
        if (Helmet) DrawHelmet();
        else DrawDriver();
    }

    private void DrawDriver()
    {
        var p = Pilot;
        var skin = new Color(p.SkinTone switch
        {
            "Claro" => "F6CCAA", "Moreno" => "B37551", "Escuro" => "73442E", "Retinto" => "47291F", _ => "DC9971"
        });
        var hair = new Color("1C1720");
        var suit = new Color(Outfit switch
        {
            "cloth_paddock_street" => "7E459E", "cloth_tailored_blazer" => "305C83",
            "cloth_monaco_yacht" => "C9DDDD", "cloth_gala_fia" => "202737", _ => "C91938"
        });
        float chin = p.FaceShape switch { "Quadrado" => 59, "Fino" => 29, _ => 44 };
        float width = p.FaceShape switch { "Redondo" => 94, "Fino" => 72, _ => 83 };
        float shoulder = 158 + (p.WeightKg - 72) * 0.75f;
        float collar = 107 - (p.HeightCm - 176) * 0.42f;
        bool longHair = p.Hair == "Longo";
        if (longHair) Poly(hair, new(-106, collar + 20), new(-93,-81), new(92,-81), new(106, collar + 20));
        Poly(suit, new(-shoulder,177), new(-shoulder + 5,collar + 38), new(-62,collar - 6),
            new(62,collar - 6), new(shoulder - 5,collar + 38), new(shoulder,177));
        Poly(skin.Darkened(.22f), new(-41,20), new(41,20), new(43,collar), new(0,collar + 22), new(-43,collar));
        Poly(Colors.White, new(-65,collar - 7), new(0,collar + 20), new(65,collar - 7), new(0,170));
        Stroke(suit.Darkened(.42f), 9, new(-65,collar - 7), new(0,170), new(65,collar - 7));
        if (Outfit == null)
        {
            DrawLine(new(0,collar + 18), new(0,177), Broadcast.Ink, 5);
            DrawString(Broadcast.Display, new(73,168), $"{p.PermanentRaceNumber}", fontSize: 37);
        }
        if (Outfit == "cloth_gala_fia")
        {
            Poly(hair, new(-32,collar + 10), new(28,collar + 39), new(30,collar + 12), new(0,collar + 26), new(-32,collar + 39));
        }
        float jaw = p.Gender == F1Sim.Career.DriverGender.Female ? chin * .84f : chin;
        foreach (int side in new[] {-1,1}) DrawCircle(new(width * side, -14), 16, skin.Darkened(.12f));
        Poly(skin, new(-width,-73), new(-59,-111), new(58,-111), new(width,-73), new(width - 4,11),
            new(jaw,58), new(17,78), new(-17,78), new(-jaw,58), new(4 - width,11));
        Poly(skin.Darkened(.09f), new(width,-73), new(width - 4,11), new(jaw,58), new(17,78), new(0,78), new(0,-84));
        if (p.Hair != "Raspado")
        {
            float crest = p.Hair == "Topete" ? -170 : -144;
            Poly(hair, new(-width,-42), new(-width - 10,-92), new(-37,crest), new(28,crest + 5), new(width + 12,-99),
                new(width,-35), new(width - 16,-72), new(19,-99), new(-width + 13,-82));
            if (p.Hair == "Cacheado")
                for (int i = -3; i <= 3; i++) DrawCircle(new(i * 23, -131 + i * i * 4), 27, hair);
            Stroke(hair.Lightened(.17f), 5, new(-63,-103), new(-31,crest + 16), new(21,crest + 17));
        }
        else DrawCircle(new(0,-85), 52, skin);
        Color iris = new(p.Eyes switch { "Azuis" => "4583B9", "Verdes" => "48856A", _ => "724021" });
        foreach (int sign in new[] {-1,1})
        {
            float x = sign * 38;
            float lift = p.Eyebrows == "Arqueadas" ? -8 : 0;
            Stroke(hair, p.Eyebrows == "Finas" ? 4 : 8, new(x - 21,-42), new(x,-42 + lift), new(x + 21,-42));
            Poly(Colors.White, new(x - 18,-20), new(x - 6,-29), new(x + 8,-29), new(x + 18,-20), new(x,-12));
            DrawCircle(new(x,-21), 9, iris);
            DrawCircle(new(x,-21), 5, hair);
            DrawCircle(new(x - 3,-24), 2.3f, Colors.White);
            if (Outfit == "cloth_monaco_yacht")
                DrawCircle(new(x,-21), 26, Broadcast.Ink);
        }
        if (Outfit == "cloth_monaco_yacht") DrawLine(new(-17,-24), new(17,-24), hair, 6);
        float nose = p.Nose switch { "Largo" => 16, "Fino" => 6, _ => 10 };
        Stroke(skin.Darkened(.32f), 4, new(3,-13), new(-nose,8), new(nose,10));
        if (p.Beard != "Sem barba")
        {
            if (p.Beard == "Cheia")
                Stroke(hair, 19, new(13-width,4), new(-jaw + 2,47), new(0,73), new(jaw - 2,47), new(width - 13,4));
            Stroke(hair, 9, new(-28,30), new(0,23), new(28,30));
        }
        float smile = p.Mouth switch { "Sorriso" => 9, "Discreta" => 4, _ => 0 };
        Stroke(skin.Darkened(.52f), 5, new(-24,35), new(0,35 + smile), new(24,35));
    }

    private void DrawHelmet()
    {
        var p = Pilot;
        Color Slot(int i) => new(p.Palette[Math.Clamp(i, 0, p.Palette.Count - 1)]);
        var baseColor = Slot(0);
        var rim = new Color("080D18");
        DrawCircle(new(0,-15), 159, rim);
        DrawCircle(new(0,-15), 152, baseColor);
        Poly(baseColor, new(-147,-50),new(147,-50),new(149,39),new(122,148),new(57,172),
            new(-57,172),new(-122,148),new(-149,39));
        // Even the top tier fits 24 stacked markings in the visible crown and chin.
        int count = p.Layers.Count;
        for (int i = 0; i < count; i++)
        {
            var layer = p.Layers[i];
            float y = i % 2 == 0 ? -105 + i / 2 * 3.9f : 130 - i / 2 * 3.8f;
            float w = i % 2 == 0 ? 103 + i / 2 * 2.45f : 109 + i / 2 * 1.25f;
            float thickness = Math.Clamp(54f / Math.Max(1, count / 2), 3f, 16f);
            float lift = layer.Design switch { "Chevron" => 15, "V invertido" => -15, _ => 0 };
            if (layer.Design == "Dupla")
            {
                DrawLine(new(-w,y), new(-12,y), Slot(layer.ColorSlot), thickness);
                DrawLine(new(12,y), new(w,y), Slot(layer.ColorSlot), thickness);
            }
            else Stroke(Slot(layer.ColorSlot), thickness, new(-w,y),new(0,y + lift),new(w,y));
        }
        if (p.HelmetFinish == "Carbono")
        {
            for (int i = 0; i < 18; i++)
                DrawLine(new(-112 + i * 12,124),new(-80 + i * 12,75),new Color("0C162968"),5);
        }
        if (p.HelmetFinish == "Metálico")
            Poly(new Color("FFFFFF55"), new(-85,-128), new(-40,-151), new(45,154), new(12,154));
        Poly(rim,new(-150,-55),new(-67,-79),new(67,-79),new(150,-55),new(136,35),
            new(75,64),new(-75,64),new(-136,35));
        Poly(new Color("204362"), new(-127,-39),new(-58,-64),new(58,-64),
            new(127,-39),new(107,32),new(62,46),new(-62,46),new(-107,32));
        Poly(new Color("48768C"),new(-119,-38),new(-56,-59),new(48,-59),new(-84,-8),new(-114,-3));
        Stroke(new Color("93CADB"), 6, new(-106,-33), new(-53,-52), new(-9,-52));
        foreach (int side in new[]{-1,1})
        {
            DrawCircle(new(139 * side,-21), 12, new Color("707E90"));
            DrawCircle(new(139 * side,-21), 7, rim);
        }
        DrawString(Broadcast.Display, new(-40, 12), $"{p.PermanentRaceNumber}", HorizontalAlignment.Center, 80, 52);
        Stroke(rim, 11, new(-120,146),new(-60,169),new(60,169),new(120,146));
    }
}
