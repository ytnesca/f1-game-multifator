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

#if GODOT_MOBILE
    internal static bool Mobile => true;
#else
    internal static bool Mobile => OS.HasFeature("mobile") || OS.GetName() is "Android" or "iOS";
#endif

    // MSBuild's RecursiveDir uses host separators, even when cross-compiling.
    private static readonly Dictionary<string, string> Resources = IndexResources();

    private static Dictionary<string, string> IndexResources()
    {
        var resources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in typeof(GlbAssetVehicleLoader).Assembly.GetManifestResourceNames())
            if (name.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                resources.Add(name.Replace('\\', '/'), name);
        return resources;
    }

    // The cache lives for one grid build. Share mesh buffers but never share transforms,
    // livery overrides, damage or wheel pivots, and pick up changed mods on the next build.
    internal sealed class GridCache : IDisposable
    {
        private readonly Dictionary<string, Node3D> _templates = new(StringComparer.Ordinal);
        internal Node3D? Clone(string path) =>
            _templates.TryGetValue(path, out var template) ? (Node3D)template.Duplicate() : null;
        internal Node3D Store(string path, Node3D template)
        {
            _templates.Add(path, template);
            return (Node3D)template.Duplicate();
        }
        public void Dispose()
        {
            foreach (var template in _templates.Values) template.Free();
            _templates.Clear();
        }
    }

    // The caller takes ownership of a validated, unattached scene. Try the next candidate
    // if a loose file is incomplete (including a Git LFS pointer in a source checkout).
    internal static Node3D? TryLoad(EraPhysicsConfig era, string? assetPath, out string? resolvedPath,
        GridCache? cache = null)
    {
        resolvedPath = null;
        assetPath = assetPath?.Replace('\\', '/') ?? VehicleAppearance.CatalogPath(era.EraId);
        if (assetPath != null && !IsVehiclePath(assetPath)) return null;
        bool collection = assetPath?.StartsWith("assets/models_3d/collection_cars/", StringComparison.Ordinal)
            ?? era.FrontWheelDrive;
        bool mobile = Mobile;
        foreach (var (path, file) in Candidates(era, assetPath, collection, mobile))
        {
            if (cache?.Clone(path) is { } clone)
            {
                resolvedPath = path;
                return clone;
            }
            try
            {
                using var source = file != null ? File.OpenRead(file) : null;
                var root = source == null ? ImportBundled(path) : Import(source, mobile, collection);
                if (root == null) continue;
                resolvedPath = path;
                return cache?.Store(path, root) ?? root;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
                or ArgumentException or InvalidOperationException)
            {
                GD.PushWarning($"Modelo ignorado ({Path.GetFileName(path)}). {e.Message}");
            }
        }
        return null;
    }

    internal static Node3D? ImportBundled(string path)
    {
        bool collection = path.StartsWith("assets/models_3d/collection_cars/", StringComparison.Ordinal);
        if (Resources.TryGetValue(path, out var resource))
        {
            using var source = typeof(GlbAssetVehicleLoader).Assembly.GetManifestResourceStream(resource);
            return source == null ? null : Import(source, Mobile, collection);
        }
        byte[]? packed = F1AssetPackReader.TryReadEntry(F1AssetPackReader.MobileVehiclesPack, path);
        if (packed == null) return null;
        using var stream = new MemoryStream(packed, writable: false);
        return Import(stream, Mobile, collection);
    }

    private static Node3D? Import(Stream source, bool mobile, bool collection)
    {
        byte[]? glb = ReadModel(source, mobile);
        if (glb == null) return null;
        using var document = new GltfDocument();
        using var state = new GltfState();
        // The simulation owns the wheel, steering and aero transforms.
        state.Set(GltfState.PropertyName.CreateAnimations, false);
        if (document.AppendFromBuffer(glb, string.Empty, state) != Error.Ok) return null;
        Node? generated = document.GenerateScene(state);
        if (generated is Node3D root && IsVehicle(root, collection)) return root;
        generated?.Free();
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

    private static IEnumerable<(string Path, string? File)> Candidates(
        EraPhysicsConfig era, string? assetPath, bool collection, bool mobile)
    {
        var roots = new List<string> { ProjectSettings.GlobalizePath("user://") };
        if (!mobile)
        {
            if (Path.GetDirectoryName(OS.GetExecutablePath()) is { } exe) roots.Add(exe);
            roots.Add(System.Environment.CurrentDirectory);
            if (OS.HasFeature("editor"))
                roots.Add(Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..")));
        }
        // Legacy local replacements take precedence. ZIP overlays are independent of geometry.
        if (SafeComponent(era.EraId))
            foreach (string root in roots)
            {
                string mod = $"mods/{era.EraId}.glb";
                string file = Path.Combine(root, mod);
                if (File.Exists(file)) yield return (mod, file);
            }

        foreach (string path in ModelPaths(era.YearStart, assetPath, collection, mobile))
        {
            foreach (string root in roots)
            {
                string file = Path.Combine(root, path);
                if (File.Exists(file)) yield return (path, file);
            }
            if (Resources.ContainsKey(path) || F1AssetPackReader.Contains(F1AssetPackReader.MobileVehiclesPack, path))
                yield return (path, null);
        }
    }

    internal static IEnumerable<string> ModelPaths(int year, string? assetPath, bool collection, bool mobile)
    {
        string suffix = mobile ? "_mobile.glb" : ".glb";
        if (assetPath != null)
        {
            string variantSuffix = mobile ? "_mobile.glb" : "_pc.glb";
            if (assetPath.EndsWith(variantSuffix, StringComparison.OrdinalIgnoreCase))
            {
                // Constructor/chassis variants from art_manifest.json. No cross-team wildcard.
                yield return assetPath;
                string prefix = assetPath[..^variantSuffix.Length] + "_";
                foreach (string variant in mobile ? MobileVariants : PcVariants)
                {
                    string name = prefix + variant + ".glb";
                    if (name != assetPath) yield return name;
                    string lower = name.ToLowerInvariant();
                    if (lower != name && lower != assetPath) yield return lower;
                }
            }
            else
            {
                // Canonical reward and collection paths in the manifest refer to LOD0.
                if (mobile) yield return assetPath[..^4] + suffix;
                yield return assetPath;
            }
            if (!assetPath.StartsWith("assets/models_3d/f1/", StringComparison.Ordinal)) yield break;
        }
        if (collection || year is < 1950 or > 2026) yield break;

        string? annual = year switch
        {
            2008 => "f1_2008_aero_peak",
            2022 => "f1_2022_venturi_gen1",
            2025 => "f1_2025_venturi_final",
            2026 => "f1_2026_active_aero_xz",
            _ => null
        };
        if (annual != null) yield return $"assets/models_3d/f1/{year}/{annual}{suffix}";

        // Art epochs are not the physics catalog's era numbers (e.g. 2017 and 2018).
        string era = year switch
        {
            <= 1959 => "era_01_1950_1959",
            <= 1967 => "era_02_1960_1967",
            <= 1977 => "era_03_1968_1977",
            <= 1982 => "era_04_1978_1982",
            <= 1988 => "era_05_1983_1988",
            <= 1997 => "era_06_1989_1997",
            <= 2008 => "era_07_1998_2008",
            <= 2013 => "era_08_2009_2013",
            <= 2017 => "era_09_2014_2017",
            <= 2021 => "era_10_2018_2021",
            <= 2025 => "era_11_2022_2025",
            _ => "era_12_2026_active_aero"
        };
        yield return $"assets/models_3d/f1/eras/{era}{suffix}";
    }

    private static byte[]? ReadModel(Stream source, bool mobile)
    {
        // Limit the reader cache separately from the single contiguous, caller-owned
        // model buffer required by Godot 4.3's AppendFromBuffer. Never load an entire pack.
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
