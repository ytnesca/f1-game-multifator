using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using F1Sim.Mods;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Retain the original archives so the domain service can recreate its in-memory overlays on boot.</summary>
internal static class LocalModLibrary
{
    internal sealed record Entry(OneClickModManifestDto Manifest, bool Enabled);
    private static string Flags => GameAppState.Testing ? "user://qa-mods.cfg" : "user://mods.cfg";
    private static string Archives => ProjectSettings.GlobalizePath(GameAppState.Testing ? "user://qa-archives" : "user://mod_archives");
    private static readonly Dictionary<string, Entry> Installed = new(StringComparer.OrdinalIgnoreCase);
    internal static IEnumerable<Entry> Entries => Installed.Values;

    public static void Restore(ModManagerService service)
    {
        Installed.Clear();
        if (!Directory.Exists(Archives)) return;
        using var flags = new ConfigFile();
        flags.Load(Flags);
        foreach (string path in Directory.GetFiles(Archives, "*.zip").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                string id = Validate(path);
                if (id != Path.GetFileNameWithoutExtension(path)) continue;
                bool enabled = flags.GetValue("enabled", id, true).AsBool();
                var manifest = service.ImportModZipOneClick(path);
                service.SetModEnabled(id, enabled);
                Installed[id] = new Entry(manifest, enabled);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"Mod ignorado ({Path.GetFileName(path)}). {ex.Message}");
            }
        }
    }

    private static string Validate(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var root = archive.GetEntry(ModManagerService.ManifestFileName);
        if (root == null || root.Length > 2_000_000)
            throw new InvalidDataException("Insira mod_manifest.json na raiz do ZIP com até 2 MB.");
        using var stream = root.Open();
        var mod = JsonSerializer.Deserialize<OneClickModManifestDto>(stream);
        if (mod == null || string.IsNullOrWhiteSpace(mod.ModId) || string.IsNullOrWhiteSpace(mod.ModName)
            || mod.ModId.Any(c => !(char.IsLetterOrDigit(c) || c is '_' or '-')))
            throw new InvalidDataException("Informe o nome e um ID válido com letras, números, hífen ou sublinhado.");
        if (mod.CompatibleSchemaVersion != "1.0.0" || mod.TeamOverrides == null || mod.DriverOverrides == null
            || mod.Sha256Files == null || mod.Sha256Files.Values.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Manifesto inválido ou versão incompatível.");

        // Validate before entering the service, which recreates the target directory on each import.
        static bool Safe(string value) => !string.IsNullOrWhiteSpace(value) && !value.Contains('\\')
            && !value.Contains(':') && value.Split('/').All(s => s is not ("" or "." or "..") && s == s.TrimEnd(' ', '.'));
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = 512_000_000;
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith('/') && entry.Length == 0) continue;
            if (!Safe(entry.FullName) || !files.Add(entry.FullName))
                throw new InvalidDataException("Caminho inválido ou duplicado no ZIP.");
            if (entry.Length > remaining || entry.Length > 128_000_000)
                throw new InvalidDataException("O limite de extração é 512 MB por mod e 128 MB por arquivo.");
            remaining -= entry.Length;
        }
        void CheckAsset(string? asset)
        {
            if (!string.IsNullOrWhiteSpace(asset) && (!Safe(asset) || !files.Contains(asset)))
                throw new InvalidDataException("O manifesto aponta para um recurso fora do pacote.");
        }
        foreach (var asset in mod.Sha256Files.Keys) CheckAsset(asset);
        foreach (var team in mod.TeamOverrides)
        {
            if (team == null || team.PrimaryHex > 0xFFFFFF || team.SecondaryHex > 0xFFFFFF || team.AccentHex > 0xFFFFFF)
                throw new InvalidDataException("Identidade de equipe inválida. Use cores RGB de 24 bits.");
            CheckAsset(team.LogoTextureRelPath);
            CheckAsset(team.AlbedoLiveryRelPath);
        }
        foreach (var driver in mod.DriverOverrides)
        {
            if (driver == null) throw new InvalidDataException("Identidade de piloto inválida.");
            CheckAsset(driver.HelmetTextureRelPath);
        }
        return mod.ModId;
    }

    internal static string Import(ModManagerService service, string file)
    {
        if (!Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Escolha um arquivo .zip.");
        Directory.CreateDirectory(Archives);
        string staging = Path.Combine(Archives, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(file, staging);
            string id = Validate(staging);
            string target = Path.Combine(Archives, $"{id}.zip");
            if (Installed.ContainsKey(id) || File.Exists(target) || Directory.Exists(Path.Combine(service.ModsDirectory, id)))
                throw new InvalidDataException("Este ID já está instalado. Remova a versão anterior para substituí-la.");
            var manifest = service.ImportModZipOneClick(staging);
            File.Move(staging, target);
            Installed[id] = new Entry(manifest, true);
            SaveFlags();
            return manifest.ModName;
        }
        finally { File.Delete(staging); }
    }

    internal static void SetEnabled(ModManagerService service, string id, bool value)
    {
        service.SetModEnabled(id, value);
        Installed[id] = Installed[id] with { Enabled = value };
        SaveFlags();
    }

    internal static void RestoreDefaults(ModManagerService service)
    {
        foreach (string id in Installed.Keys.ToArray())
        {
            service.SetModEnabled(id, false);
            Installed[id] = Installed[id] with { Enabled = false };
        }
        SaveFlags();
    }

    internal static void Remove(ModManagerService service, string id)
    {
        if (!Installed.ContainsKey(id)) return;
        service.SetModEnabled(id, false);
        string folder = Path.Combine(service.ModsDirectory, id);
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        File.Delete(Path.Combine(Archives, id + ".zip"));
        Installed.Remove(id);
        SaveFlags();
    }

    private static void SaveFlags()
    {
        using var file = new ConfigFile();
        foreach (var (id, entry) in Installed) file.SetValue("enabled", id, entry.Enabled);
        if (file.Save(Flags) != Error.Ok) throw new IOException("Falha ao salvar preferências de mods.");
    }
}
