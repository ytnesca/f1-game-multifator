using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using F1Sim.Core;

namespace F1Sim.Mods;

public sealed class ModTeamIdentityOverrideDto
{
    [JsonPropertyName("season_year")] public int SeasonYear { get; set; }
    [JsonPropertyName("target_constructor_id")] public string TargetConstructorId { get; set; } = string.Empty;
    [JsonPropertyName("display_constructor_name")] public string? DisplayConstructorName { get; set; }
    [JsonPropertyName("display_chassis_name")] public string? DisplayChassisName { get; set; }
    [JsonPropertyName("display_engine_badge")] public string? DisplayEngineBadge { get; set; }
    [JsonPropertyName("historical_sponsor_title")] public string? HistoricalSponsorTitle { get; set; }
    [JsonPropertyName("primary_hex")] public uint? PrimaryHex { get; set; }
    [JsonPropertyName("secondary_hex")] public uint? SecondaryHex { get; set; }
    [JsonPropertyName("accent_hex")] public uint? AccentHex { get; set; }
    [JsonPropertyName("logo_texture_relpath")] public string? LogoTextureRelPath { get; set; }
    [JsonPropertyName("albedo_livery_relpath")] public string? AlbedoLiveryRelPath { get; set; }
}

public sealed class ModDriverIdentityOverrideDto
{
    [JsonPropertyName("season_year")] public int SeasonYear { get; set; }
    [JsonPropertyName("target_driver_id")] public string TargetDriverId { get; set; } = string.Empty;
    [JsonPropertyName("display_driver_name")] public string? DisplayDriverName { get; set; }
    [JsonPropertyName("driver_number")] public int? DriverNumber { get; set; }
    [JsonPropertyName("helmet_texture_relpath")] public string? HelmetTextureRelPath { get; set; }
}

public sealed class OneClickModManifestDto
{
    [JsonPropertyName("mod_id")] public string ModId { get; set; } = string.Empty;
    [JsonPropertyName("mod_name")] public string ModName { get; set; } = string.Empty;
    [JsonPropertyName("mod_version")] public string ModVersion { get; set; } = "1.0.0";
    [JsonPropertyName("author")] public string Author { get; set; } = string.Empty;
    [JsonPropertyName("compatible_schema_version")] public string CompatibleSchemaVersion { get; set; } = "1.0.0";
    [JsonPropertyName("season_scope")] public List<int> SeasonScope { get; set; } = new();
    [JsonPropertyName("sha256_files")] public Dictionary<string, string> Sha256Files { get; set; } = new();
    [JsonPropertyName("team_overrides")] public List<ModTeamIdentityOverrideDto> TeamOverrides { get; set; } = new();
    [JsonPropertyName("driver_overrides")] public List<ModDriverIdentityOverrideDto> DriverOverrides { get; set; } = new();
}

public sealed record ResolvedTeamPresentation(
    string ConstructorId,
    string DisplayConstructorName,
    string DisplayChassisCode,
    string DisplayEngineBadge,
    string? HistoricalSponsorTitle,
    uint PrimaryLiveryHex,
    uint SecondaryLiveryHex,
    uint AccentLiveryHex,
    string? CustomLogoPath,
    string? CustomLiveryTexturePath);

/// <summary>
/// 1-Click Non-Destructive Mod Importer &amp; Overlay Manager (<c>/src/Mods/ModManagerService.cs</c>):
/// Imports <c>.zip</c> packages conforming to <c>schemas/mods_manifest_schema.json</c>, blocks Zip-Slip
/// path traversal, verifies SHA-256 checksums, and overlays team names, logos, liveries, brands, and
/// historical sponsors (e.g., Ayrton Senna's 1988 McLaren Marlboro livery) WITHOUT modifying base game files.
/// </summary>
public sealed class ModManagerService
{
    public const string ManifestFileName = "mod_manifest.json";

    private readonly string _modsDirectory;
    private readonly Dictionary<string, (OneClickModManifestDto Manifest, string InstallFolder, bool Enabled)> _installed =
        new(StringComparer.OrdinalIgnoreCase);

    public string ModsDirectory => _modsDirectory;
    public int InstalledModCount => _installed.Count;

    public ModManagerService(string modsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modsDirectory);
        _modsDirectory = Path.GetFullPath(modsDirectory);
        Directory.CreateDirectory(_modsDirectory);
    }

    public OneClickModManifestDto ImportModZipOneClick(string zipFilePath)
    {
        if (!File.Exists(zipFilePath))
            throw new FileNotFoundException("Pacote .zip de mod não encontrado.", zipFilePath);

        using var archive = ZipFile.OpenRead(zipFilePath);
        var manifestEntry = archive.GetEntry(ManifestFileName)
            ?? throw new InvalidDataException($"O pacote .zip deve conter '{ManifestFileName}' na raiz.");

        OneClickModManifestDto manifest;
        using (var manifestStream = manifestEntry.Open())
        {
            manifest = JsonSerializer.Deserialize<OneClickModManifestDto>(manifestStream)
                ?? throw new InvalidDataException("Falha ao ler mod_manifest.json.");
        }

        if (string.IsNullOrWhiteSpace(manifest.ModId) || string.IsNullOrWhiteSpace(manifest.ModName))
            throw new InvalidDataException("Campos obrigatórios 'mod_id' e 'mod_name' ausentes no manifesto do mod.");

        string targetFolder = Path.GetFullPath(Path.Combine(_modsDirectory, SanitizeId(manifest.ModId)));
        if (!targetFolder.StartsWith(_modsDirectory, StringComparison.Ordinal))
            throw new InvalidDataException("Caminho de instalação de mod inválido.");

        if (Directory.Exists(targetFolder))
            Directory.Delete(targetFolder, recursive: true);
        Directory.CreateDirectory(targetFolder);

        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;

            string destinationPath = Path.GetFullPath(Path.Combine(targetFolder, entry.FullName));
            if (!destinationPath.StartsWith(targetFolder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                Directory.Delete(targetFolder, recursive: true);
                throw new InvalidDataException($"Bloqueio de segurança Zip-Slip: caminho ilegal '{entry.FullName}' no mod.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            entry.ExtractToFile(destinationPath, overwrite: true);
        }

        // Verify SHA-256 of every declared file in sha256_files
        foreach (var (relPath, expectedHex) in manifest.Sha256Files)
        {
            string fileOnDisk = Path.GetFullPath(Path.Combine(targetFolder, relPath));
            if (!fileOnDisk.StartsWith(targetFolder + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                !File.Exists(fileOnDisk))
            {
                Directory.Delete(targetFolder, recursive: true);
                throw new InvalidDataException($"Arquivo declarado no manifesto ausente: '{relPath}'.");
            }

            byte[] actualHash = SHA256.HashData(File.ReadAllBytes(fileOnDisk));
            string actualHex = Convert.ToHexString(actualHash);
            if (!string.Equals(actualHex, expectedHex.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                Directory.Delete(targetFolder, recursive: true);
                throw new InvalidDataException($"Falha de integridade SHA-256 no arquivo '{relPath}' do mod '{manifest.ModId}'.");
            }
        }

        _installed[manifest.ModId] = (manifest, targetFolder, Enabled: true);
        return manifest;
    }

    public void SetModEnabled(string modId, bool enabled)
    {
        if (!_installed.TryGetValue(modId, out var entry))
            throw new KeyNotFoundException($"Mod '{modId}' não está instalado.");
        _installed[modId] = (entry.Manifest, entry.InstallFolder, enabled);
    }

    /// <summary>
    /// Resolves a constructor's display identity, livery textures, and historical sponsors via non-destructive
    /// memory overlay (leaving <see cref="HistoricalConstructorDto"/> and base JSON files untouched on disk!).
    /// </summary>
    public ResolvedTeamPresentation ResolveSeasonTeamOverlay(int seasonYear, HistoricalConstructorDto baseTeam)
    {
        ArgumentNullException.ThrowIfNull(baseTeam);

        string name = baseTeam.ConstructorName;
        string chassis = baseTeam.ChassisCode;
        string engine = baseTeam.EngineSupplier;
        string? sponsor = null;
        uint pri = baseTeam.PrimaryLiveryHex;
        uint sec = baseTeam.SecondaryLiveryHex;
        uint acc = baseTeam.AccentLiveryHex;
        string? logoPath = null;
        string? liveryPath = null;

        foreach (var (manifest, folder, enabled) in _installed.Values)
        {
            if (!enabled) continue;
            foreach (var ov in manifest.TeamOverrides)
            {
                if (ov.SeasonYear != seasonYear ||
                    !string.Equals(ov.TargetConstructorId, baseTeam.ConstructorId, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!string.IsNullOrWhiteSpace(ov.DisplayConstructorName)) name = ov.DisplayConstructorName;
                if (!string.IsNullOrWhiteSpace(ov.DisplayChassisName)) chassis = ov.DisplayChassisName;
                if (!string.IsNullOrWhiteSpace(ov.DisplayEngineBadge)) engine = ov.DisplayEngineBadge;
                if (!string.IsNullOrWhiteSpace(ov.HistoricalSponsorTitle)) sponsor = ov.HistoricalSponsorTitle;
                if (ov.PrimaryHex.HasValue) pri = ov.PrimaryHex.Value;
                if (ov.SecondaryHex.HasValue) sec = ov.SecondaryHex.Value;
                if (ov.AccentHex.HasValue) acc = ov.AccentHex.Value;
                if (!string.IsNullOrWhiteSpace(ov.LogoTextureRelPath))
                    logoPath = Path.Combine(folder, ov.LogoTextureRelPath);
                if (!string.IsNullOrWhiteSpace(ov.AlbedoLiveryRelPath))
                    liveryPath = Path.Combine(folder, ov.AlbedoLiveryRelPath);
            }
        }

        return new ResolvedTeamPresentation(
            baseTeam.ConstructorId, name, chassis, engine, sponsor, pri, sec, acc, logoPath, liveryPath);
    }

    private static string SanitizeId(string id) =>
        new(id.Where(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-').ToArray());
}
