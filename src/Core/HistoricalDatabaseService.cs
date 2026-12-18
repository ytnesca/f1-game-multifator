using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Contracts;
using F1SimCore.Physics.Streaming;
using F1SimCore.Physics.Weather;

namespace F1Sim.Core;

public static class OfficialCreditsMetadata
{
    public const string ProducerFullName = "Ruan Matheus Gleydson Correia de Moraes (Ruan Moraes)";
    public const string ProducerShortName = "Ruan Moraes";
    public const string RolePtBr = "Produtor";

    public static IReadOnlyList<string> GetAuthorizedCreditsLines() =>
        new[] { $"{RolePtBr}: {ProducerFullName}" };
}

public sealed class AnnualRegulationSpecDto
{
    [JsonPropertyName("baseEraIndex")] public int BaseEraIndex { get; set; }
    [JsonPropertyName("baseEraId")] public string BaseEraId { get; set; } = string.Empty;
    [JsonPropertyName("chassis3DArchetype")] public string Chassis3DArchetype { get; set; } = string.Empty;
    [JsonPropertyName("regulationHighlightPtBr")] public string RegulationHighlightPtBr { get; set; } = string.Empty;
    [JsonPropertyName("minWeightKg")] public float MinWeightKg { get; set; }
    [JsonPropertyName("wheelbaseM")] public float WheelbaseM { get; set; }
    [JsonPropertyName("chassisWidthM")] public float ChassisWidthM { get; set; } = 1.90f;
    [JsonPropertyName("wheelRimInches")] public int WheelRimInches { get; set; }
    [JsonPropertyName("tireGrooves")] public int TireGrooves { get; set; }
    [JsonPropertyName("tireChangeAllowedInRace")] public bool TireChangeAllowedInRace { get; set; } = true;
    [JsonPropertyName("hasHalo")] public bool HasHalo { get; set; }
    [JsonPropertyName("hasActiveSuspension")] public bool HasActiveSuspension { get; set; }
    [JsonPropertyName("hasRefueling")] public bool HasRefueling { get; set; }
    [JsonPropertyName("hasKers")] public bool HasKers { get; set; }
    [JsonPropertyName("hasDrs")] public bool HasDrs { get; set; }
    [JsonPropertyName("has2026ActiveAeroXZ")] public bool Has2026ActiveAeroXZ { get; set; }
    [JsonPropertyName("engineCylinders")] public int EngineCylinders { get; set; }
    [JsonPropertyName("maxRpm")] public int MaxRpm { get; set; }
    [JsonPropertyName("combinedPeakPowerKw")] public float CombinedPeakPowerKw { get; set; }
    [JsonPropertyName("icePeakPowerKw")] public float IcePeakPowerKw { get; set; }
    [JsonPropertyName("ersPowerKw")] public float ErsPowerKw { get; set; }
    [JsonPropertyName("annualAeroClMultiplier")] public float AnnualAeroClMultiplier { get; set; } = 1f;
    [JsonPropertyName("annualAeroCdMultiplier")] public float AnnualAeroCdMultiplier { get; set; } = 1f;
    [JsonPropertyName("annualPorpoisingSensitivity")] public float AnnualPorpoisingSensitivity { get; set; }
}

public sealed class HistoricalDriverEntryDto
{
    [JsonPropertyName("driverId")] public string DriverId { get; set; } = string.Empty;
    [JsonPropertyName("fullName")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("carNumber")] public int CarNumber { get; set; }
    [JsonPropertyName("driverPoints")] public float DriverPoints { get; set; }
}

public sealed class MeritGiftCarSpecDto
{
    [JsonPropertyName("giftCarId")] public string GiftCarId { get; set; } = string.Empty;
    [JsonPropertyName("displayName")] public string DisplayName { get; set; } = string.Empty;
    [JsonPropertyName("modelOriginYear")] public int ModelOriginYear { get; set; }
    [JsonPropertyName("minAwardSeason")] public int MinAwardSeason { get; set; }
    [JsonPropertyName("eligibleConstructorId")] public string EligibleConstructorId { get; set; } = string.Empty;
}

public sealed class HistoricalConstructorDto
{
    [JsonPropertyName("championshipPosition")] public int ChampionshipPosition { get; set; }
    [JsonPropertyName("constructorId")] public string ConstructorId { get; set; } = string.Empty;
    [JsonPropertyName("constructorName")] public string ConstructorName { get; set; } = string.Empty;
    [JsonPropertyName("engineSupplier")] public string EngineSupplier { get; set; } = string.Empty;
    [JsonPropertyName("tireSupplier")] public string TireSupplier { get; set; } = string.Empty;
    [JsonPropertyName("tireHeatGenerationScale")] public float TireHeatGenerationScale { get; set; } = 1.0f;
    [JsonPropertyName("frontRearThermalBias")] public float FrontRearThermalBias { get; set; }
    [JsonPropertyName("tireCoolingDuctEfficiency")] public float TireCoolingDuctEfficiency { get; set; } = 1.0f;
    [JsonPropertyName("chassisCode")] public string ChassisCode { get; set; } = string.Empty;
    [JsonPropertyName("constructorPoints")] public float ConstructorPoints { get; set; }
    [JsonPropertyName("seasonWins")] public int SeasonWins { get; set; }
    [JsonPropertyName("proportionalPerformanceIndex")] public float ProportionalPerformanceIndex { get; set; }
    [JsonPropertyName("performanceDeficitToLeaderPct")] public float PerformanceDeficitToLeaderPct { get; set; }
    [JsonPropertyName("rookieOfferProbabilityWeight")] public float RookieOfferProbabilityWeight { get; set; }
    [JsonPropertyName("primaryLiveryHex")] public uint PrimaryLiveryHex { get; set; }
    [JsonPropertyName("secondaryLiveryHex")] public uint SecondaryLiveryHex { get; set; }
    [JsonPropertyName("accentLiveryHex")] public uint AccentLiveryHex { get; set; }
    [JsonPropertyName("drivers")] public List<HistoricalDriverEntryDto> Drivers { get; set; } = new();
    [JsonPropertyName("meritGiftCar")] public MeritGiftCarSpecDto? MeritGiftCar { get; set; }
}

public sealed class WorldDriversChampionDto
{
    [JsonPropertyName("driverId")] public string DriverId { get; set; } = string.Empty;
    [JsonPropertyName("fullName")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("constructorId")] public string ConstructorId { get; set; } = string.Empty;
    [JsonPropertyName("constructorName")] public string ConstructorName { get; set; } = string.Empty;
    [JsonPropertyName("permanentNumber")] public int PermanentNumber { get; set; }
    [JsonPropertyName("points")] public float Points { get; set; }
}

public sealed class WorldConstructorsChampionDto
{
    [JsonPropertyName("constructorId")] public string ConstructorId { get; set; } = string.Empty;
    [JsonPropertyName("constructorName")] public string ConstructorName { get; set; } = string.Empty;
    [JsonPropertyName("points")] public float Points { get; set; }
}

public sealed class HistoricalSeasonDto
{
    [JsonPropertyName("seasonYear")] public int SeasonYear { get; set; }
    [JsonPropertyName("dataSource")] public string DataSource { get; set; } = string.Empty;
    [JsonPropertyName("calendarRef")] public string CalendarRef { get; set; } = string.Empty;
    [JsonPropertyName("totalRounds")] public int TotalRounds { get; set; }
    [JsonPropertyName("totalConstructors")] public int TotalConstructors { get; set; }
    [JsonPropertyName("annualRegulationSpec")] public AnnualRegulationSpecDto AnnualRegulationSpec { get; set; } = new();
    [JsonPropertyName("worldDriversChampion")] public WorldDriversChampionDto WorldDriversChampion { get; set; } = new();
    [JsonPropertyName("worldConstructorsChampion")] public WorldConstructorsChampionDto WorldConstructorsChampion { get; set; } = new();
    [JsonPropertyName("constructors")] public List<HistoricalConstructorDto> Constructors { get; set; } = new();
}

public sealed class CalendarRoundDto
{
    [JsonPropertyName("round")] public int Round { get; set; }
    [JsonPropertyName("gpId")] public string GpId { get; set; } = string.Empty;
    [JsonPropertyName("officialRaceName")] public string OfficialRaceName { get; set; } = string.Empty;
    [JsonPropertyName("circuitId")] public string CircuitId { get; set; } = string.Empty;
    [JsonPropertyName("circuitName")] public string CircuitName { get; set; } = string.Empty;
    [JsonPropertyName("locality")] public string Locality { get; set; } = string.Empty;
    [JsonPropertyName("country")] public string Country { get; set; } = string.Empty;
    [JsonPropertyName("latitudeDeg")] public float LatitudeDeg { get; set; }
    [JsonPropertyName("longitudeDeg")] public float LongitudeDeg { get; set; }
    [JsonPropertyName("altitudeMeters")] public float AltitudeMeters { get; set; }
    [JsonPropertyName("dateIso")] public string DateIso { get; set; } = string.Empty;
    [JsonPropertyName("month")] public int Month { get; set; }
    [JsonPropertyName("climateKey")] public string ClimateKey { get; set; } = string.Empty;
    [JsonPropertyName("rainDisabled")] public bool RainDisabled { get; set; }
    [JsonPropertyName("monthlyRainProbability01")] public float MonthlyRainProbability01 { get; set; }
    [JsonPropertyName("drizzleProbability01")] public float DrizzleProbability01 { get; set; }
    [JsonPropertyName("heavyRainProbability01")] public float HeavyRainProbability01 { get; set; }
    [JsonPropertyName("target3DTrackAssetId")] public string Target3DTrackAssetId { get; set; } = string.Empty;
    [JsonPropertyName("mapped3DTrackProfileId")] public string Mapped3DTrackProfileId { get; set; } = string.Empty;
}

public sealed class HistoricalCalendarDto
{
    [JsonPropertyName("seasonYear")] public int SeasonYear { get; set; }
    [JsonPropertyName("dataSource")] public string DataSource { get; set; } = string.Empty;
    [JsonPropertyName("totalRounds")] public int TotalRounds { get; set; }
    [JsonPropertyName("rounds")] public List<CalendarRoundDto> Rounds { get; set; } = new();
}

public sealed class CircuitClimateProfileDto
{
    [JsonPropertyName("circuit_id")] public string CircuitId { get; set; } = string.Empty;
    [JsonPropertyName("circuit_name")] public string CircuitName { get; set; } = string.Empty;
    [JsonPropertyName("locality")] public string Locality { get; set; } = string.Empty;
    [JsonPropertyName("country")] public string Country { get; set; } = string.Empty;
    [JsonPropertyName("climate_zone")] public string ClimateZone { get; set; } = string.Empty;
    [JsonPropertyName("latitude_deg")] public float LatitudeDeg { get; set; }
    [JsonPropertyName("longitude_deg")] public float LongitudeDeg { get; set; }
    [JsonPropertyName("altitude_m")] public float AltitudeM { get; set; }
    [JsonPropertyName("ambient_c")] public float AmbientC { get; set; }
    [JsonPropertyName("track_dry_c")] public float TrackDryC { get; set; }
    [JsonPropertyName("humidity")] public float Humidity { get; set; }
    [JsonPropertyName("peak_rain_mm_h")] public float PeakRainMmH { get; set; }
    [JsonPropertyName("drainage_per_s")] public float DrainagePerS { get; set; }
    [JsonPropertyName("ponding_factor")] public float PondingFactor { get; set; }
    [JsonPropertyName("rain_disabled")] public bool RainDisabled { get; set; }
    [JsonPropertyName("default_rain_probability_01")] public float DefaultRainProbability01 { get; set; }
    [JsonPropertyName("drizzle_share_when_wet_01")] public float DrizzleShareWhenWet01 { get; set; }
    [JsonPropertyName("heavy_rain_share_when_wet_01")] public float HeavyRainShareWhenWet01 { get; set; }
    [JsonPropertyName("monthly_rain_probability_01")] public Dictionary<string, float> MonthlyRainProbability01 { get; set; } = new();

    public float GetRainProbabilityForMonth(int month)
    {
        if (RainDisabled) return 0f;
        int clamped = Math.Clamp(month, 1, 12);
        return MonthlyRainProbability01.TryGetValue(clamped.ToString(), out float p) ? p : DefaultRainProbability01;
    }
}

public sealed class HistoricalClimatesCatalogDto
{
    [JsonPropertyName("schema_version")] public string SchemaVersion { get; set; } = "1.0.0";
    [JsonPropertyName("total_circuits")] public int TotalCircuits { get; set; }
    [JsonPropertyName("circuits")] public Dictionary<string, CircuitClimateProfileDto> Circuits { get; set; } = new();
}

/// <summary>
/// Central historical repository for all 77 Formula 1 seasons (1950–2026), exact Grand Prix calendars,
/// and geographic climate profiles. Uses <see cref="PagedAssetReader"/> and bounded LRU memory eviction
/// so full 77-season installations never inflate runtime RAM.
/// </summary>
public sealed class HistoricalSeasonRepository
{
    public const int FirstSeasonYear = 1950;
    public const int LastSeasonYear = 2026;
    public const int TotalSeasonsCount = 77;

    private readonly string _dataDirectory;
    private readonly int _maxCachedSeasonsInRam;
    private readonly bool _isMobileBudget;
    private readonly Dictionary<int, HistoricalSeasonDto> _seasonCache = new();
    private readonly Dictionary<int, HistoricalCalendarDto> _calendarCache = new();
    private readonly LinkedList<int> _lruYears = new();
    private HistoricalClimatesCatalogDto? _climates;

    public string DataDirectory => _dataDirectory;
    public int CachedSeasonCount => _seasonCache.Count;

    public HistoricalSeasonRepository(string? dataDirectory = null, int maxCachedSeasonsInRam = 4, bool isMobileBudget = false)
    {
        _dataDirectory = ResolveDataDirectory(dataDirectory);
        _maxCachedSeasonsInRam = Math.Max(1, maxCachedSeasonsInRam);
        _isMobileBudget = isMobileBudget;
    }

    public static string ResolveDataDirectory(string? explicitPath = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath) && Directory.Exists(explicitPath))
            return Path.GetFullPath(explicitPath);

        string? current = AppContext.BaseDirectory;
        for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(current); depth++)
        {
            string candidate = Path.Combine(current, "data");
            if (Directory.Exists(Path.Combine(candidate, "seasons")) &&
                File.Exists(Path.Combine(candidate, "climates.json")))
                return Path.GetFullPath(candidate);
            current = Directory.GetParent(current)?.FullName;
        }

        string cwdCandidate = Path.Combine(Directory.GetCurrentDirectory(), "data");
        if (Directory.Exists(cwdCandidate))
            return Path.GetFullPath(cwdCandidate);

        throw new DirectoryNotFoundException("Não foi possível localizar o diretório 'data/' com as 77 temporadas.");
    }

    public HistoricalSeasonDto GetSeason(int year)
    {
        ValidateYear(year);
        if (_seasonCache.TryGetValue(year, out var cached))
        {
            TouchLru(year);
            return cached;
        }

        string path = Path.Combine(_dataDirectory, "seasons", $"{year}.json");
        var loaded = ReadJsonViaPagedAssetReader<HistoricalSeasonDto>(path);
        if (loaded.SeasonYear != year)
            throw new InvalidDataException($"Inconsistência de ano em {path}: esperado {year}, lido {loaded.SeasonYear}.");

        EnforceLruCapBeforeInsert();
        _seasonCache[year] = loaded;
        _lruYears.AddLast(year);
        return loaded;
    }

    public HistoricalCalendarDto GetCalendar(int year)
    {
        ValidateYear(year);
        if (_calendarCache.TryGetValue(year, out var cached))
            return cached;

        string path = Path.Combine(_dataDirectory, "calendars", $"{year}.json");
        var loaded = ReadJsonViaPagedAssetReader<HistoricalCalendarDto>(path);
        if (loaded.SeasonYear != year)
            throw new InvalidDataException($"Inconsistência de calendário em {path}: esperado {year}, lido {loaded.SeasonYear}.");

        if (_calendarCache.Count >= _maxCachedSeasonsInRam)
        {
            int firstKey = _calendarCache.Keys.First();
            _calendarCache.Remove(firstKey);
        }
        _calendarCache[year] = loaded;
        return loaded;
    }

    public HistoricalClimatesCatalogDto GetClimates()
    {
        if (_climates != null) return _climates;
        string path = Path.Combine(_dataDirectory, "climates.json");
        _climates = ReadJsonViaPagedAssetReader<HistoricalClimatesCatalogDto>(path);
        return _climates;
    }

    public CircuitClimateProfileDto GetCircuitClimate(string circuitId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(circuitId);
        var catalog = GetClimates();
        if (catalog.Circuits.TryGetValue(circuitId.Trim().ToLowerInvariant(), out var profile))
            return profile;
        throw new KeyNotFoundException($"Perfil climático não encontrado para o circuito '{circuitId}'.");
    }

    public void EvictInactiveSeasonsFromRam(int? activeSeasonYearToKeep = null)
    {
        if (activeSeasonYearToKeep.HasValue && _seasonCache.TryGetValue(activeSeasonYearToKeep.Value, out var keepSeason))
        {
            _seasonCache.Clear();
            _lruYears.Clear();
            _seasonCache[activeSeasonYearToKeep.Value] = keepSeason;
            _lruYears.AddLast(activeSeasonYearToKeep.Value);

            if (_calendarCache.TryGetValue(activeSeasonYearToKeep.Value, out var keepCal))
            {
                _calendarCache.Clear();
                _calendarCache[activeSeasonYearToKeep.Value] = keepCal;
            }
            else
            {
                _calendarCache.Clear();
            }
            return;
        }

        _seasonCache.Clear();
        _calendarCache.Clear();
        _lruYears.Clear();
    }

    /// <summary>
    /// Bridges real historical constructor performance &amp; annual FIA regulations directly into
    /// Codex's <see cref="SeasonProfiles.Formula"/> and <see cref="EraPhysicsConfig"/> without altering
    /// the deterministic 240 Hz physics loop. Rejects anachronistic teams (e.g., Lotus in 2026, Mercedes constructor in 2004).
    /// </summary>
    public EraPhysicsConfig BuildAnnualConstructorCarConfig(
        EraCatalog baseEraCatalog,
        int seasonYear,
        string constructorId,
        float practiceUpgradeProgress01 = 0f)
    {
        ArgumentNullException.ThrowIfNull(baseEraCatalog);
        ArgumentException.ThrowIfNullOrWhiteSpace(constructorId);
        if (practiceUpgradeProgress01 < 0f || practiceUpgradeProgress01 > 1f)
            throw new ArgumentOutOfRangeException(nameof(practiceUpgradeProgress01));

        var season = GetSeason(seasonYear);
        var team = season.Constructors.FirstOrDefault(
            c => string.Equals(c.ConstructorId, constructorId.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(
                $"Anacronismo bloqueado: a equipe '{constructorId}' não atuou como construtora na temporada {seasonYear}.");

        var basisEra = baseEraCatalog.Eras.Single(e => seasonYear >= e.YearStart && seasonYear <= e.YearEnd);
        int maxSlots = SeasonProfiles.TeamCount(seasonYear);
        int mappedSlot = Math.Clamp(team.ChampionshipPosition, 1, maxSlots);

        var car = SeasonProfiles.Formula(basisEra, seasonYear, mappedSlot, practiceUpgradeProgress01);
        var reg = season.AnnualRegulationSpec;

        // Apply proportional performance index derived from real Constructors' Championship points
        // so teams separated by 1 point (e.g. 2026 Red Bull 485 vs McLaren 484) have near-identical speed!
        float slotRank = (mappedSlot - 1f) / Math.Max(1, maxSlots - 1);
        float genericPowerFactor = 1f - 0.067f * slotRank;
        float genericAeroFactor = 1f - 0.102f * slotRank;
        float genericGripFactor = 1f - 0.030f * slotRank;

        float deficit01 = Math.Clamp(1f - team.ProportionalPerformanceIndex, 0f, 0.15f) / 0.115f;
        float proportionalPowerFactor = 1f - 0.067f * deficit01;
        float proportionalAeroFactor = (1f - 0.102f * deficit01) * reg.AnnualAeroClMultiplier;
        float proportionalGripFactor = 1f - 0.030f * deficit01;

        float powerCorrection = proportionalPowerFactor / Math.Max(0.5f, genericPowerFactor);
        foreach (float[] pt in car.TorqueCurveRpmNm)
            pt[1] *= powerCorrection;

        car.BaseClFront *= proportionalAeroFactor / Math.Max(0.5f, genericAeroFactor);
        car.BaseClRear *= proportionalAeroFactor / Math.Max(0.5f, genericAeroFactor);
        car.BaseCd *= reg.AnnualAeroCdMultiplier;
        car.EraMechanicalGripScale *= proportionalGripFactor / Math.Max(0.5f, genericGripFactor);

        if (seasonYear >= 2022)
            car.PorpoisingSensitivity = reg.AnnualPorpoisingSensitivity;

        car.EraId = $"f1_{seasonYear}_{team.ConstructorId}";
        car.EraTitlePtBr = $"{seasonYear} • {team.ConstructorName} ({team.EngineSupplier})";
        car.IpSafeCarName = $"{team.ConstructorName} {team.ChassisCode}";
        car.IpSafeTeamInspiration = team.ConstructorName;
        car.HistoricalFichaPtBr = $"{reg.RegulationHighlightPtBr} Motor: {team.EngineSupplier}. Índice proporcional: {team.ProportionalPerformanceIndex:F4}.";
        car.PrimaryLiveryHex = team.PrimaryLiveryHex;
        car.SecondaryLiveryHex = team.SecondaryLiveryHex;
        car.HasActiveSuspension = reg.HasActiveSuspension;
        car.HasDrs = reg.HasDrs;
        car.Has2026ActiveAeroXZ = reg.Has2026ActiveAeroXZ;

        return car;
    }

    /// <summary>
    /// Samples geographic &amp; seasonal weather for a Grand Prix and initializes <see cref="WeatherTrackLutState"/>
    /// via <see cref="WeatherTrackLutState.ApplyClimateParameters"/> with authentic ambient temperature, altitude,
    /// humidity-driven evaporation, drainage, standing water film, and desert rain lockouts.
    /// </summary>
    public WeatherTrackLutState SampleGeographicWeatherForGrandPrix(
        string circuitId,
        int month,
        float deterministicRoll01,
        WeatherCondition? explicitOverride = null)
    {
        var climate = GetCircuitClimate(circuitId);
        WeatherCondition condition;
        if (explicitOverride.HasValue)
        {
            condition = climate.RainDisabled && explicitOverride.Value != WeatherCondition.Dry
                ? WeatherCondition.Dry
                : explicitOverride.Value;
        }
        else if (climate.RainDisabled)
        {
            condition = WeatherCondition.Dry;
        }
        else
        {
            float rainProb = climate.GetRainProbabilityForMonth(month);
            float u = Math.Clamp(deterministicRoll01, 0f, 0.999999f);
            if (u >= rainProb)
            {
                condition = WeatherCondition.Dry;
            }
            else
            {
                float drizzleCutoff = rainProb * climate.DrizzleShareWhenWet01;
                condition = u < drizzleCutoff ? WeatherCondition.LightDrizzle : WeatherCondition.HeavyRain;
            }
        }

        var state = WeatherTrackLutState.Create(condition, climate.AmbientC, climate.TrackDryC, climate.AltitudeM);
        ApplyCircuitClimateToPhysics(circuitId, ref state);
        return state;
    }

    /// <summary>
    /// Applies the full geographic climate profile from <c>data/climates.json</c> (75+ historical circuits and aliases)
    /// directly onto <see cref="WeatherTrackLutState"/> via <see cref="WeatherTrackLutState.ApplyClimateParameters"/>.
    /// </summary>
    public void ApplyCircuitClimateToPhysics(string circuitId, ref WeatherTrackLutState state)
    {
        var climate = GetCircuitClimate(circuitId);
        state.ApplyClimateParameters(
            climate.AmbientC,
            climate.TrackDryC,
            climate.AltitudeM,
            climate.Humidity,
            climate.PeakRainMmH,
            climate.DrainagePerS,
            climate.RainDisabled);
    }

    /// <summary>
    /// Returns <see langword="true"/> only for the official FIA in-race refueling window (1994–2009 inclusive)
    /// on non-FWD Formula 1 machinery, matching <c>PitStopExecutionSystem.RefuelingAllowed</c>.
    /// Refueling is explicitly allowed in 2009 and blocked/zeroed in 2010–2013 and 2014–2026.
    /// </summary>
    public static bool IsRefuelingAllowedForSeason(in EraBakedConfig bakedEra) =>
        !bakedEra.FrontWheelDrive && bakedEra.YearStart is >= 1994 and <= 2009;

    /// <summary>
    /// Builds a regulation-validated <see cref="PitStopOrderStruct"/> for the active season:
    /// rejects compounds forbidden by <see cref="EraBakedConfig.AllowsCompound"/> with a clear PT-BR reason,
    /// permits <see cref="PitStopOrderStruct.RefuelTargetKg"/> strictly in the 1994–2009 refueling window
    /// (allowing 2009 and zeroing/blocking 2010–2013 and 2014–2026), and sanitizes wing adjustments for pre-wing eras.
    /// </summary>
    public bool TryBuildValidatedPitStopOrder(
        in EraBakedConfig bakedEra,
        TireCompoundType nextCompound,
        bool repairFrontWing,
        float frontWingAngleDelta,
        float requestedRefuelTargetKg,
        out PitStopOrderStruct order,
        out string reasonPtBr)
    {
        order = default;
        if (!float.IsFinite(frontWingAngleDelta) || !float.IsFinite(requestedRefuelTargetKg))
        {
            reasonPtBr = "Parâmetros numéricos inválidos (NaN/Infinito) na ordem de pit stop.";
            return false;
        }

        if (!bakedEra.AllowsCompound(nextCompound))
        {
            string yearLabel = bakedEra.YearStart == bakedEra.YearEnd
                ? bakedEra.YearStart.ToString()
                : $"{bakedEra.YearStart}–{bakedEra.YearEnd}";
            reasonPtBr = $"Composto '{nextCompound}' proibido pelo regulamento da temporada {yearLabel} (composto padrão da era: {bakedEra.DefaultTireCompound}).";
            return false;
        }

        bool hasFrontWing = bakedEra.YearStart >= 1968 && !bakedEra.FrontWheelDrive;
        float sanitizedWingDelta = hasFrontWing ? Math.Clamp(frontWingAngleDelta, -0.35f, 0.35f) : 0f;
        bool sanitizedRepairWing = hasFrontWing && repairFrontWing;

        bool refuelingAllowed = IsRefuelingAllowedForSeason(in bakedEra);
        float sanitizedRefuelKg;
        if (refuelingAllowed)
        {
            float maxTank = MathF.Max(0f, bakedEra.MaxFuelTankKg);
            sanitizedRefuelKg = Math.Clamp(requestedRefuelTargetKg, 0f, maxTank);
            reasonPtBr = string.Empty;
        }
        else
        {
            sanitizedRefuelKg = 0f;
            reasonPtBr = requestedRefuelTargetKg > 0f
                ? $"Reabastecimento bloqueado e zerado: proibido pelo regulamento da temporada {bakedEra.YearStart} (permitido apenas entre 1994 e 2009)."
                : string.Empty;
        }

        order = new PitStopOrderStruct
        {
            NextCompound = nextCompound,
            FrontWingAngleDelta = sanitizedWingDelta,
            RefuelTargetKg = sanitizedRefuelKg,
            RepairFrontWing = sanitizedRepairWing
        };
        return true;
    }

    private T ReadJsonViaPagedAssetReader<T>(string fullPath) where T : class
    {
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Arquivo histórico obrigatório ausente: {fullPath}", fullPath);

        int budget = _isMobileBudget ? PagedAssetReader.MobileBudgetBytes : PagedAssetReader.DesktopBudgetBytes;
        using var fs = File.OpenRead(fullPath);
        using var paged = new PagedAssetReader(fs, budget);
        byte[] bytes = new byte[paged.Length];
        paged.ReadExactly(0, bytes);
        return JsonSerializer.Deserialize<T>(bytes)
            ?? throw new InvalidDataException($"Falha ao desserializar JSON histórico: {fullPath}");
    }

    private void TouchLru(int year)
    {
        _lruYears.Remove(year);
        _lruYears.AddLast(year);
    }

    private void EnforceLruCapBeforeInsert()
    {
        while (_seasonCache.Count >= _maxCachedSeasonsInRam && _lruYears.First != null)
        {
            int oldest = _lruYears.First.Value;
            _lruYears.RemoveFirst();
            _seasonCache.Remove(oldest);
        }
    }

    private static void ValidateYear(int year)
    {
        if (year < FirstSeasonYear || year > LastSeasonYear)
            throw new ArgumentOutOfRangeException(nameof(year), $"Temporada {year} fora do intervalo histórico [1950, 2026].");
    }
}
