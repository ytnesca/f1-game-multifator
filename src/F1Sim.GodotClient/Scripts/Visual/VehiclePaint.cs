using System;
using System.IO;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Per-instance paint. Imported meshes and their materials may be shared by other constructors.</summary>
internal sealed class VehiclePaint
{
    internal StandardMaterial3D Primary { get; }
    internal StandardMaterial3D Secondary { get; }
    internal StandardMaterial3D Accent { get; }
    internal StandardMaterial3D Carbon { get; }
    private readonly Texture2D? _overlay;
    private readonly int _number;

    internal VehiclePaint(VehicleAppearance skin, bool ghost)
    {
        _number = ghost ? 0 : skin.Number;
        _overlay = ghost ? null : LoadOverlay(skin.AlbedoPath);
        StandardMaterial3D Coat(uint rgb, float roughness) => new()
        {
            AlbedoColor = ghost ? new Color(0.25f, 0.88f, 1f, 0.38f) : ProceduralCarNode3D.ColorFromRgbHex(rgb),
            Metallic = ghost ? 0.1f : 0.33f,
            Roughness = roughness,
            ClearcoatEnabled = !ghost, Clearcoat = 0.86f, ClearcoatRoughness = 0.16f,
            Transparency = ghost ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled
        };
        Primary = Coat(skin.Primary, 0.23f);
        Secondary = Coat(skin.Secondary, 0.28f);
        Accent = Coat(skin.Accent, 0.21f);
        if (_overlay != null)
        {
            Primary.AlbedoTexture = _overlay;
            Primary.AlbedoColor = Colors.White;
        }
        Carbon = Coat(0x20232B, 0.48f);
        Carbon.Metallic = 0.12f;
        Carbon.Clearcoat = 0.18f;
    }

    private static Texture2D? LoadOverlay(string? path)
    {
        if (path == null || !File.Exists(path)) return null;
        string root = ProjectSettings.GlobalizePath(GameAppState.Testing ? "user://qa-mods/" : "user://mods/");
        var rel = Path.GetRelativePath(root, path);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return null;
        using var image = new Image();
        if (image.Load(path) != Error.Ok || image.IsEmpty()) return null;
        if (!image.IsCompressed() && !image.HasMipmaps()) image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // Named surfaces override node defaults. Unrelated surfaces (glass, driver, lamps, tires) retain their materials.
    internal void PaintScene(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } part)
        {
            for (int i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                Material? source = part.GetActiveMaterial(i);
                string name = (source?.ResourceName ?? "").ToLowerInvariant();
                string zone = part.Name.ToString().ToLowerInvariant();
                // A batched chassis can also hold glass, metal, lamps and other unpainted
                // surfaces. Fall back to node names only for unnamed legacy materials.
                var coat = string.IsNullOrEmpty(name) ? Select(zone) : Select(name);
                if (coat == null) continue;
                if (source is BaseMaterial3D existing)
                {
                    var painted = (BaseMaterial3D)existing.Duplicate();
                    painted.AlbedoColor = coat.AlbedoColor;
                    painted.Metallic = coat.Metallic;
                    painted.Roughness = coat.Roughness;
                    painted.ClearcoatEnabled = true;
                    painted.Clearcoat = coat.Clearcoat;
                    painted.ClearcoatRoughness = coat.ClearcoatRoughness;
                    // Imported livery surfaces share a single non-overlapping UV0 atlas.
                    if (_overlay != null && (coat == Primary || name is "livery_secondary" or "livery_accent"))
                    {
                        painted.AlbedoTexture = _overlay;
                        painted.AlbedoColor = Colors.White;
                    }
                    part.SetSurfaceOverrideMaterial(i, painted);
                }
                else part.SetSurfaceOverrideMaterial(i, coat);
            }
        }
        foreach (var child in node.GetChildren()) PaintScene(child);
    }

    private StandardMaterial3D? Select(string name)
    {
        if (name.Contains("carbon") || name.Contains("floor") || name.Contains("diffuser")) return Carbon;
        if (name.Contains("accent") || name.Contains("endplate")) return Accent;
        if (name.Contains("secondary") || name.Contains("trim")) return Secondary;
        if (name.Contains("primary") || name.Contains("livery") || name.Contains("body") ||
            name.Contains("chassis") || name.Contains("nose") || name.Contains("sidepod") ||
            name.Contains("engine_cover") || name.Contains("paint")) return Primary;
        return name.StartsWith("wing_", StringComparison.Ordinal) ? Carbon : null;
    }

    internal void AddNumber(Node3D root, Vector3 position, Vector3 angles)
    {
        if (_number <= 0) return;
        var plate = new Label3D
        {
            Name = "DriverNumber", Text = _number.ToString(), Font = GD.Load<Font>("res://ui/themes/Barlow-BlackItalic.ttf"),
            FontSize = 96, OutlineSize = 15, PixelSize = 0.0021f, Modulate = Colors.White,
            OutlineModulate = new Color("131721"), Position = position, Rotation = angles,
            DoubleSided = false, Shaded = true
        };
        root.AddChild(plate);
    }
}
