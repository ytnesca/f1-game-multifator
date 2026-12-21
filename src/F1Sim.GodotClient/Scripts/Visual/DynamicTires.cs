using System;
using F1SimCore.Physics.Config;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>One rotating rubber surface per corner. Mounted compound and manufacturer are independent.</summary>
internal sealed class DynamicTires
{
    private static readonly StringName Condition = "tire_condition";
    private static readonly StringName Stripe = "compound_color";
    private static readonly StringName Ink = "brand_color";
    private static readonly StringName Lettering = "lettering";
    private static readonly StringName Grooves = "grooves";
    private static readonly StringName Rain = "rain_tread";
    private static readonly ArrayMesh Rubber = CreateRubber(0.47f);
    private static readonly ArrayMesh TallRim = CreateRubber(0.63f);
    private static readonly ArrayMesh ClassicRim = CreateRubber(0.59f);
    private static readonly Variant[] Decals = LoadDecals();

    private readonly ShaderMaterial[] _materials = new ShaderMaterial[4];
    private readonly Vector3[] _wear = new Vector3[4];
    private bool _mounted;
    internal TireCompoundType Compound { get; private set; }
    internal TireSupplierType Supplier { get; private set; }
    internal uint StripeRgb { get; private set; }
    internal uint BrandRgb => TireSupplierSpec.Get(Supplier).BrandAccentHex;
    internal int GrooveCount => TireCompoundSpec.Get(Compound).GrooveCount;
    internal bool IsWetWeather => TireCompoundSpec.Get(Compound).IsWetWeather;
    internal bool HasDecal => Decals[(int)Supplier].VariantType != Variant.Type.Nil;
    internal Vector3 Wear(int i) => _wear[i];

    internal static float Width(EraPhysicsConfig era, int i) => era.FrontWheelDrive ? 0.225f :
        era.YearStart < 1966 ? 0.17f : i < 2 ? 0.31f : era.YearStart <= 1992 ? 0.43f : 0.39f;

    internal DynamicTires(Node3D[] spins, EraPhysicsConfig era, bool imported)
    {
        var rubber = era.YearStart >= 2022 || (imported && era.YearStart < 1960) ? TallRim :
            era.YearStart < (imported ? 1968 : 1966) ? ClassicRim : Rubber;
        var shader = GD.Load<Shader>("res://Shaders/DynamicTires.gdshader");
        for (int i = 0; i < 4; ++i)
        {
            float radius = i < 2 ? era.WheelRadiusFrontM : era.WheelRadiusRearM;
            float width = Width(era, i);
            Vector3 center = Vector3.Zero;
            // Retain the authored rim and hub. Measure the tire in wheel space, excluding the steering pose.
            if (imported)
            {
                if (WheelBounds(spins[i]) is Aabb box && box.Size.X > 0.05f && box.Size.Y > 0.2f && box.Size.Z > 0.2f)
                {
                    // Dedicated GLBs separate the tread from the hub. Legacy mods may
                    // bake both into one mesh, requiring a small offset to prevent flicker.
                    var authored = GlbAssetVehicleLoader.FindPart(spins[i], "tire_wheel_*");
                    authored?.Hide();
                    radius = MathF.Max(box.Size.Y, box.Size.Z) * 0.5f + (authored == null ? 0.002f : 0);
                    width = box.Size.X + (authored == null ? 0.005f : 0);
                    center = box.GetCenter();
                }
            }
            _materials[i] = new ShaderMaterial { Shader = shader };
            spins[i].AddChild(new MeshInstance3D
            {
                Name = "tire_surface", Mesh = rubber, MaterialOverride = _materials[i],
                Position = center, Scale = new Vector3(width * 0.5f, radius, radius)
            });
        }
    }

    internal static Aabb? WheelBounds(Node3D wheel)
    {
        Aabb? bounds = null;
        IncludeGeometry(wheel, Transform3D.Identity, ref bounds);
        return bounds;
    }

    private static void IncludeGeometry(Node node, Transform3D transform, ref Aabb? bounds)
    {
        if (node is MeshInstance3D { Mesh: not null } part)
        {
            var box = transform * part.GetAabb();
            bounds = bounds?.Merge(box) ?? box;
        }
        var children = node.GetChildren();
        foreach (Node child in children)
            IncludeGeometry(child, child is Node3D spatial ? transform * spatial.Transform : transform, ref bounds);
    }

    internal void Apply(TireCompoundType compound, TireSupplierType supplier, uint stripeRgb)
    {
        if ((int)compound >= TireCompoundSpec.CompoundCount) return;
        supplier = TireSupplierSpec.Get(supplier).Id;
        if (_mounted && Supplier == supplier && StripeRgb == stripeRgb && compound == Compound) return;
        Supplier = supplier;
        StripeRgb = stripeRgb;
        Compound = compound;
        _mounted = true;
        var ink = ProceduralCarNode3D.ColorFromRgbHex(BrandRgb);
        if (!HasDecal) ink.A = 0;
        var stripe = ProceduralCarNode3D.ColorFromRgbHex(stripeRgb);
        float rain = !IsWetWeather ? 0f : Compound == TireCompoundType.ExtremeWet ? 1f : 0.55f;
        foreach (var material in _materials)
        {
            material.SetShaderParameter(Grooves, (float)GrooveCount);
            material.SetShaderParameter(Rain, rain);
            material.SetShaderParameter(Stripe, stripe);
            material.SetShaderParameter(Ink, ink);
            material.SetShaderParameter(Lettering, Decals[(int)Supplier]);
        }
    }

    internal void SetWear(int i, float wear, float graining, float blistering)
    {
        var next = new Vector3(wear, graining, blistering).Clamp(Vector3.Zero, Vector3.One);
        // Skip uploads below display resolution, including four untouched tires every frame.
        if (next == _wear[i] || (next != Vector3.Zero && (_wear[i] - next).LengthSquared() < 0.000004f)) return;
        _wear[i] = next;
        _materials[i].SetShaderParameter(Condition, next);
    }

    private static Variant[] LoadDecals()
    {
        var decals = new Variant[TireSupplierSpec.SupplierCount];
        var assembly = typeof(DynamicTires).Assembly;
        for (int i = 1; i < decals.Length; ++i)
        {
            string name = ((TireSupplierType)i).ToString().ToLowerInvariant();
            using var source = assembly.GetManifestResourceStream($"Tires/sidewall_{name}.png");
            if (source == null) continue;
            var bytes = new byte[source.Length];
            source.ReadExactly(bytes);
            using var image = new Image();
            if (image.LoadPngFromBuffer(bytes) != Error.Ok) continue;
            image.GenerateMipmaps();
            decals[i] = ImageTexture.CreateFromImage(image);
        }
        return decals;
    }

    // Revolve a rounded shoulder about X. UV carries normalized width and angular phase.
    // UV2 projects the lettering on both sidewalls with the correct handedness.
    private static ArrayMesh CreateRubber(float rim)
    {
        Vector2[] profile =
        {
            new(-0.98f, rim), new(-1, 0.71f), new(-1, 0.89f), new(-0.985f, 0.95f),
            new(-0.94f, 0.986f), new(-0.84f, 1), new(0.84f, 1), new(0.94f, 0.986f),
            new(0.985f, 0.95f), new(1, 0.89f), new(1, 0.71f), new(0.98f, rim)
        };
        using var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        const int steps = 48;
        for (int ring = 0; ring < profile.Length; ++ring)
        {
            var point = profile[ring];
            var tangent = (profile[Math.Min(profile.Length - 1, ring + 1)] - profile[Math.Max(0, ring - 1)]).Normalized();
            for (int j = 0; j <= steps; ++j)
            {
                float u = (float)j / steps;
                (float z, float y) = MathF.SinCos(u * MathF.Tau);
                surface.SetUV(new Vector2(point.X, u));
                surface.SetUV2(new Vector2(-MathF.Sign(point.X) * z, -y) * (0.5f * point.Y) + Vector2.One * 0.5f);
                surface.SetNormal(new Vector3(-tangent.Y, y * tangent.X, z * tangent.X));
                surface.AddVertex(new Vector3(point.X, y * point.Y, z * point.Y));
                if (ring == 0 || j == 0) continue;
                int c = ring * (steps + 1) + j;
                int a = c - steps - 2;
                surface.AddIndex(a); surface.AddIndex(c - 1); surface.AddIndex(c);
                surface.AddIndex(a); surface.AddIndex(c); surface.AddIndex(a + 1);
            }
        }
        return surface.Commit();
    }
}
