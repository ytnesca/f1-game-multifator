using System;
using System.Collections.Generic;
using System.Text.Json;
using F1Sim.Core;
using F1SimCore.Physics.Config;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Build-time choices shared by the showroom and every slot on the grid.</summary>
internal sealed record VehicleAppearance(
    string? AssetPath, uint Primary, uint Secondary, uint Accent, int Number,
    string? AlbedoPath, SeasonTireAllocationProfile? Weekend)
{
    private sealed record Model(string Path, string? Constructor);
    private static readonly Dictionary<string, Model> Collection = ReadCollection();

    private static Dictionary<string, Model> ReadCollection()
    {
        var paths = new Dictionary<string, Model>(StringComparer.Ordinal);
        using var stream = typeof(VehicleAppearance).Assembly.GetManifestResourceStream("ArtManifest.json")!;
        using var doc = JsonDocument.Parse(stream);
        foreach (var group in doc.RootElement.GetProperty("collection_and_exclusive_vehicles").EnumerateObject())
            foreach (var vehicle in group.Value.EnumerateArray())
                paths.Add(vehicle.GetProperty("vehicle_id").GetString()!, new Model(
                    vehicle.GetProperty("asset_path").GetString()!,
                    vehicle.TryGetProperty("required_constructor_id", out var id) ? id.GetString() : null));
        return paths;
    }

    internal static string? CatalogPath(string id) => Collection.GetValueOrDefault(id)?.Path;

    internal static VehicleAppearance Default(EraPhysicsConfig era, uint? primary = null) =>
        new(null, primary ?? era.PrimaryLiveryHex, era.SecondaryLiveryHex, 0xE4E6EC, 0, null, null);

    internal static VehicleAppearance ForGrid(GameAppState app, EraPhysicsConfig era, string id,
        int teamIndex, int slot, int playerNumber, string circuitId, bool personalDriver)
    {
        var weekend = app.Repository.GetWeekendTireAllocation(era.YearStart, circuitId);
        if (id != "formula")
        {
            var model = Collection.GetValueOrDefault(id);
            // A gift keeps its own constructor and year even on a modern weekend.
            if (model?.Constructor is { } origin &&
                app.Repository.GetSeason(era.YearStart).Constructors.Find(c => c.ConstructorId == origin) is { } constructor)
            {
                var historic = app.Mods.ResolveSeasonTeamOverlay(era.YearStart, constructor);
                return new(model.Path, historic.PrimaryLiveryHex, historic.SecondaryLiveryHex, historic.AccentLiveryHex,
                    playerNumber, historic.CustomLiveryTexturePath, weekend);
            }
            return Default(era) with { AssetPath = model?.Path, Number = playerNumber, Weekend = weekend };
        }
        var teams = app.Repository.GetSeason(era.YearStart).Constructors;
        var team = teams[Math.Clamp(teamIndex, 0, teams.Count - 1)];
        var colors = app.Mods.ResolveSeasonTeamOverlay(era.YearStart, team);
        int number = playerNumber;
        if (team.Drivers.Count != 0)
        {
            var drivers = team.Drivers;
            int n = slot % drivers.Count;
            if (slot == 0) n = drivers.FindIndex(d => d.CarNumber == playerNumber);
            else if (slot == 1 && drivers.Count > 1 && drivers[n].CarNumber == playerNumber) n = 0;
            if (slot > 0) number = drivers[n].CarNumber;
            if (n >= 0 && (slot > 0 || !personalDriver))
                foreach (var mod in LocalModLibrary.Entries)
                {
                    if (!mod.Enabled) continue;
                    foreach (var change in mod.Manifest.DriverOverrides)
                        if (change.SeasonYear == era.YearStart && change.TargetDriverId == drivers[n].DriverId &&
                            change.DriverNumber is >= 1 and <= 999)
                            number = change.DriverNumber.Value;
                }
        }
        string variant = GlbAssetVehicleLoader.Mobile ? "mobile" : "pc";
        string code = team.ChassisCode.Replace('/', '_').Replace('\\', '_');
        string file = $"assets/models_3d/f1/{era.YearStart}/{team.ConstructorId}_{code}_{variant}.glb";
        return new(file, colors.PrimaryLiveryHex, colors.SecondaryLiveryHex, colors.AccentLiveryHex,
            number, colors.CustomLiveryTexturePath, weekend);
    }

    internal TireCompoundType Role(TireCompoundType compound) =>
        compound == Weekend?.WeekendSoftCompound ? TireCompoundType.Soft :
        compound == Weekend?.WeekendMediumCompound ? TireCompoundType.Medium :
        compound == Weekend?.WeekendHardCompound ? TireCompoundType.Hard : compound;

    internal uint Stripe(TireCompoundType compound) => TireCompoundSpec.Get(Role(compound)).SidewallColorHex;
}
