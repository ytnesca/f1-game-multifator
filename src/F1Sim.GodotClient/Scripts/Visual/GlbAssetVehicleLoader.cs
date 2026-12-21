using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Streaming;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Imports a self-contained glTF 2.0 vehicle at grid/garage construction time only.</summary>
internal static class GlbAssetVehicleLoader
{
    private static readonly string[] Shared = ["chassis_root", "wheel_fl", "wheel_fr", "wheel_rl", "wheel_rr", "steering_wheel", "driver_seat"];
    private static readonly string[] Formula = ["wing_front", "wing_rear", "halo"];
    private static readonly string[] Collection = ["headlights_emissive", "taillights_emissive"];
    private static readonly string[] PcVariants = ["pc_ultra", "pc", "default", "base", "lod0"];
    private static readonly string[] MobileVariants = ["mobile_modular", "mobile", "default", "base", "lod0"];

    internal static Node3D? FindPart(Node3D root, string name) =>
        root.Name == name ? root : root.FindChild(name, recursive: true, owned: false) as Node3D;

    // The caller takes ownership of a validated, unattached scene. A missing/incomplete asset
    // must leave no nodes behind and must not prevent the procedural car from being built.
    internal static Node3D? TryLoad(EraPhysicsConfig era, string? assetPath)
    {
        assetPath = assetPath?.Replace('\\', '/');
        if (assetPath != null && !IsVehiclePath(assetPath)) return null;
        bool collection = assetPath?.StartsWith("assets/models_3d/collection_cars/", StringComparison.Ordinal) ??
            (era.FrontWheelDrive || era.EraId is "stuttgart_gt_clubsport" or "hyperion_valkyrie_track_pro" or "milano_tipo_159_oro_edition");
        bool mobile = OS.HasFeature("mobile") || OS.GetName() is "Android" or "iOS";
        foreach (string path in Candidates(era.EraId, assetPath, mobile))
        {
            if (!File.Exists(path)) continue;
            try
            {
                byte[]? glb = ReadModel(path, mobile);
                if (glb == null) continue;
                using var document = new GltfDocument();
                using var state = new GltfState();
                // The simulation owns the wheel, steering and aero transforms.
                state.Set(GltfState.PropertyName.CreateAnimations, false);
                if (document.AppendFromBuffer(glb, string.Empty, state) != Error.Ok) continue;
                Node? generated = document.GenerateScene(state);
                if (generated is Node3D root && IsVehicle(root, collection)) return root;
                generated?.Free();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
                or ArgumentException or InvalidOperationException)
            {
                GD.PushWarning($"Modelo ignorado ({Path.GetFileName(path)}). {e.Message}");
            }
        }
        return null;
    }

    private static bool IsVehicle(Node3D root, bool collection)
    {
        foreach (string name in Shared)
            if (FindPart(root, name) == null) return false;
        foreach (string name in collection ? Collection : Formula)
            if (FindPart(root, name) == null) return false;
        // A locator-only export is useful to an artist but would make the car invisible.
        if (root is MeshInstance3D { Mesh: not null }) return true;
        foreach (var node in root.FindChildren("*", "MeshInstance3D", recursive: true, owned: false))
            if (node is MeshInstance3D { Mesh: not null }) return true;
        return false;
    }

    private static bool IsVehiclePath(string path)
    {
        if (!path.StartsWith("assets/models_3d/", StringComparison.Ordinal) ||
            !path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (string part in path.Split('/'))
            if (!SafeComponent(part)) return false;
        return true;
    }

    private static bool SafeComponent(string part)
    {
        if (part.Length == 0 || part.EndsWith('.')) return false;
        foreach (char c in part)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) return false;
        return true;
    }

    private static IEnumerable<string> Candidates(string eraId, string? assetPath, bool mobile)
    {
        var roots = new List<string> { ProjectSettings.GlobalizePath("user://") };
        if (!mobile)
        {
            if (Path.GetDirectoryName(OS.GetExecutablePath()) is { } exe) roots.Add(exe);
            roots.Add(System.Environment.CurrentDirectory);
            if (OS.HasFeature("editor"))
                roots.Add(Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..")));
        }
        // Preserve legacy loose GLBs, ahead of stock models. ZIP livery overrides are
        // resolved independently and apply equally to imported and procedural vehicles.
        if (SafeComponent(eraId))
            foreach (string root in roots)
                yield return Path.Combine(root, "mods", eraId + ".glb");

        if (assetPath == null) yield break;
        foreach (string root in roots)
        {
            string path = Path.Combine(root, assetPath);
            yield return path;
            if (!assetPath.StartsWith("assets/models_3d/f1/", StringComparison.Ordinal)) continue;
            string directory = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(directory)) continue;
            // The manifest leaves {variant} open. Only consider variants of the same
            // constructor and chassis, never a different car or a team gift model.
            string file = Path.GetFileName(path);
            string suffix = mobile ? "_mobile.glb" : "_pc.glb";
            if (!file.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            string prefix = file[..^suffix.Length] + "_";
            foreach (string variant in mobile ? MobileVariants : PcVariants)
            {
                string name = prefix + variant + ".glb";
                if (name != file) yield return Path.Combine(directory, name);
                string lower = name.ToLowerInvariant();
                if (lower != name && lower != file) yield return Path.Combine(directory, lower);
            }
        }
    }

    private static byte[]? ReadModel(string path, bool mobile)
    {
        // Limit the reader cache separately from the single contiguous, caller-owned
        // model buffer required by Godot 4.3's AppendFromBuffer. Never load an entire pack.
        using var source = File.OpenRead(path);
        using var pages = new PagedAssetReader(source, mobile ? PagedAssetReader.MobileBudgetBytes :
            PagedAssetReader.DesktopBudgetBytes, leaveOpen: true);
        Span<byte> header = stackalloc byte[20];
        if (pages.Length < header.Length || pages.Length > Array.MaxLength) return null;
        pages.ReadExactly(0, header);
        uint jsonSize = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        if (!header[..4].SequenceEqual("glTF"u8) || BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != 2 ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[8..]) != pages.Length || !header[16..].SequenceEqual("JSON"u8) ||
            jsonSize == 0 || jsonSize % 4 != 0 || jsonSize > pages.Length - header.Length) return null;

        // Validate every chunk boundary before passing the file to Godot, even for
        // optional chunks that the importer may skip. No offset arithmetic in 32 bits.
        Span<byte> chunk = stackalloc byte[8];
        for (long offset = header.Length + (long)jsonSize; offset < pages.Length;)
        {
            if (pages.Length - offset < chunk.Length) return null;
            pages.ReadExactly(offset, chunk);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk);
            if (size % 4 != 0 || size > pages.Length - offset - chunk.Length) return null;
            offset += chunk.Length + (long)size;
        }

        byte[] bytes = GC.AllocateUninitializedArray<byte>((int)pages.Length);
        header.CopyTo(bytes);
        pages.ReadExactly(header.Length, bytes.AsSpan(header.Length));
        // Reject files referencing paths or URLs before the native importer can follow them.
        var json = new Utf8JsonReader(bytes.AsSpan(header.Length, (int)jsonSize));
        while (json.Read())
        {
            if (json.TokenType != JsonTokenType.PropertyName || !json.ValueTextEquals("uri"u8)) continue;
            if (!json.Read() || json.TokenType != JsonTokenType.String || !json.ValueSpan.StartsWith("data:"u8)) return null;
        }
        return bytes;
    }
}
