using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using F1Sim.Core;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Xunit;

namespace F1Sim.Tests.CoreGemini;

public sealed class Fase1HistoricalDatabaseTests
{
    private static readonly string DataDir = HistoricalSeasonRepository.ResolveDataDirectory(Program.LocateDataDirectory());
    private static readonly EraCatalog BaseEras = EraCatalog.LoadFromFile(Path.Combine(DataDir, "eras", "eras_1950_2026.json"));

    private static readonly HashSet<string> TrueWorksEngineBuilders = new(StringComparer.OrdinalIgnoreCase)
    {
        "ferrari", "mercedes", "renault", "honda", "toyota", "maserati", "brm",
        "vanwall", "gordini", "porsche", "alta", "era", "osca", "lancia", "bmw",
        "emw", "scarab", "tecno", "matra", "alfa", "zakspeed", "ats", "audi",
        "aston_martin", "lago", "veritas"
    };

    [Fact]
    public void All77Seasons_And_All77Calendars_LoadCleanly_WithBoundedRamCache()
    {
        var repo = new HistoricalSeasonRepository(DataDir, maxCachedSeasonsInRam: 3, isMobileBudget: true);
        int totalGps = 0;

        for (int year = 1950; year <= 2026; year++)
        {
            var season = repo.GetSeason(year);
            var calendar = repo.GetCalendar(year);

            Assert.Equal(year, season.SeasonYear);
            Assert.Equal(year, calendar.SeasonYear);
            Assert.Equal(season.TotalRounds, calendar.TotalRounds);
            Assert.Equal(calendar.TotalRounds, calendar.Rounds.Count);
            Assert.Equal(season.TotalConstructors, season.Constructors.Count);
            Assert.True(season.TotalRounds >= 7 && season.TotalRounds <= 25);
            Assert.NotEmpty(season.Constructors);
            Assert.True(repo.CachedSeasonCount <= 3, "LRU cache must never exceed maxCachedSeasonsInRam.");

            // Lote 2: Every round across all 77 calendars must declare target3DTrackAssetId == circuitId
            // while preserving mapped3DTrackProfileId.
            foreach (var round in calendar.Rounds)
            {
                Assert.Equal(round.CircuitId, round.Target3DTrackAssetId);
                Assert.False(string.IsNullOrWhiteSpace(round.Mapped3DTrackProfileId));
            }

            // Lote 2: Zero duplicate car numbers per season, zero placeholder drivers, and zero non-factory self-engines.
            var seenCarNumbers = new HashSet<int>();
            foreach (var ctor in season.Constructors)
            {
                Assert.NotEmpty(ctor.Drivers);
                Assert.DoesNotContain("&amp;", ctor.ConstructorName, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("&amp;", ctor.EngineSupplier, StringComparison.OrdinalIgnoreCase);

                if (ctor.EngineSupplier.Trim().Equals(ctor.ConstructorName.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    bool isValidWorks = TrueWorksEngineBuilders.Contains(ctor.ConstructorId)
                        && !(ctor.ConstructorId.Equals("alfa", StringComparison.OrdinalIgnoreCase) && year >= 2019)
                        && !(ctor.ConstructorId.Equals("aston_martin", StringComparison.OrdinalIgnoreCase) && year >= 2021)
                        && !(ctor.ConstructorId.Equals("ats", StringComparison.OrdinalIgnoreCase) && year >= 1978)
                        && !(ctor.ConstructorId.Equals("matra", StringComparison.OrdinalIgnoreCase) && year == 1969);
                    Assert.True(isValidWorks,
                        $"Non-factory constructor {year} {ctor.ConstructorName} ({ctor.ConstructorId}) must not repeat own name as engineSupplier.");
                }

                foreach (var drv in ctor.Drivers)
                {
                    Assert.DoesNotContain("_reserve_", drv.DriverId, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain("Driver #", drv.FullName, StringComparison.OrdinalIgnoreCase);
                    Assert.True(seenCarNumbers.Add(drv.CarNumber),
                        $"Duplicate carNumber #{drv.CarNumber} in season {year} ({ctor.ConstructorName} / {drv.FullName}).");
                }

                // Lote 3: Canonical meritGiftCar without 'gift_' prefix and strictly null whenever seasonYear <= modelOriginYear.
                if (ctor.MeritGiftCar is not null)
                {
                    Assert.False(ctor.MeritGiftCar.GiftCarId.StartsWith("gift_", StringComparison.OrdinalIgnoreCase),
                        $"Season {year} {ctor.ConstructorId} still carries legacy 'gift_' prefix: {ctor.MeritGiftCar.GiftCarId}.");
                    Assert.True(year > ctor.MeritGiftCar.ModelOriginYear,
                        $"Season {year} {ctor.ConstructorId} meritGiftCar '{ctor.MeritGiftCar.GiftCarId}' must be null when seasonYear <= modelOriginYear ({ctor.MeritGiftCar.ModelOriginYear}).");
                    Assert.Equal(ctor.MeritGiftCar.ModelOriginYear + 1, ctor.MeritGiftCar.MinAwardSeason);
                    Assert.Equal(ctor.ConstructorId, ctor.MeritGiftCar.EligibleConstructorId);
                }
            }

            // Lote 2 & Lote 3: Real 1950–1957 constructor wins (champions must not have 0 wins).
            if (year <= 1957)
            {
                Assert.True(season.Constructors[0].SeasonWins > 0,
                    $"Season {year} top constructor {season.Constructors[0].ConstructorName} must have real seasonWins > 0.");
            }

            totalGps += calendar.TotalRounds;
        }

        // Exact 1950–1957 historical champion/leader wins sanity verification
        Assert.Equal(6, repo.GetSeason(1950).Constructors.Single(c => c.ConstructorId == "alfa").SeasonWins);
        Assert.Equal(4, repo.GetSeason(1951).Constructors.Single(c => c.ConstructorId == "alfa").SeasonWins);
        Assert.Equal(7, repo.GetSeason(1952).Constructors.Single(c => c.ConstructorId == "ferrari").SeasonWins);
        Assert.Equal(7, repo.GetSeason(1953).Constructors.Single(c => c.ConstructorId == "ferrari").SeasonWins);
        Assert.Equal(4, repo.GetSeason(1954).Constructors.Single(c => c.ConstructorId == "mercedes").SeasonWins);
        Assert.Equal(5, repo.GetSeason(1955).Constructors.Single(c => c.ConstructorId == "mercedes").SeasonWins);
        Assert.Equal(5, repo.GetSeason(1956).Constructors.Single(c => c.ConstructorId == "ferrari").SeasonWins);
        Assert.Equal(4, repo.GetSeason(1957).Constructors.Single(c => c.ConstructorId == "maserati").SeasonWins);

        Assert.True(totalGps >= 1150, $"Expected > 1150 historical Grands Prix across 1950–2026, got {totalGps}.");
    }

    [Fact]
    public void HistoricalAnachronisms_AreStrictlyEliminated_AcrossConstructorsAndCalendars()
    {
        var repo = new HistoricalSeasonRepository(DataDir);

        // 1. 1950: Zero Interlagos (Brazilian GP debuted in F1 World Championship in 1973)
        var cal1950 = repo.GetCalendar(1950);
        Assert.DoesNotContain(cal1950.Rounds, r => r.CircuitId.Contains("interlagos", StringComparison.OrdinalIgnoreCase));
        var cal1973 = repo.GetCalendar(1973);
        Assert.Contains(cal1973.Rounds, r => r.CircuitId.Equals("interlagos", StringComparison.OrdinalIgnoreCase));

        // 2. 2004: Zero independent Mercedes constructor, McLaren uses Mercedes engine,
        // and Lote 2 exact 2004 real car numbers + engines (Jaguar/Minardi -> Cosworth)
        var s2004 = repo.GetSeason(2004);
        Assert.DoesNotContain(s2004.Constructors, c => c.ConstructorId.Equals("mercedes", StringComparison.OrdinalIgnoreCase));
        var mcl2004 = Assert.Single(s2004.Constructors, c => c.ConstructorId.Equals("mclaren", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Mercedes", mcl2004.EngineSupplier, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(() => repo.BuildAnnualConstructorCarConfig(BaseEras, 2004, "mercedes"));

        var drivers2004 = s2004.Constructors.SelectMany(c => c.Drivers).ToDictionary(d => d.FullName, d => d.CarNumber);
        Assert.Equal(1, drivers2004["Michael Schumacher"]);
        Assert.Equal(2, drivers2004["Rubens Barrichello"]);
        Assert.Equal(8, drivers2004["Fernando Alonso"]);
        Assert.Equal(9, drivers2004["Jenson Button"]);
        Assert.Equal(4, drivers2004["Ralf Schumacher"]);
        Assert.Equal(12, drivers2004["Felipe Massa"]);
        Assert.Equal("Cosworth", s2004.Constructors.Single(c => c.ConstructorId == "jaguar").EngineSupplier);
        Assert.Equal("Cosworth", s2004.Constructors.Single(c => c.ConstructorId == "minardi").EngineSupplier);

        // Lote 2: Exact 2022 car numbers & engines (Verstappen #1, Norris #4, Ricciardo #3; Alfa Romeo -> Ferrari)
        var s2022 = repo.GetSeason(2022);
        var drivers2022 = s2022.Constructors.SelectMany(c => c.Drivers).ToDictionary(d => d.FullName, d => d.CarNumber);
        Assert.Equal(1, drivers2022["Max Verstappen"]);
        Assert.Equal(4, drivers2022["Lando Norris"]);
        Assert.Equal(3, drivers2022["Daniel Ricciardo"]);
        Assert.Equal("Ferrari", s2022.Constructors.Single(c => c.ConstructorId == "alfa").EngineSupplier);

        // Lote 2: Key historical engine suppliers (2025 Racing Bulls, 2009 Brawn, 1995 Benetton)
        Assert.Equal("Honda RBPT", repo.GetSeason(2025).Constructors.Single(c => c.ConstructorId == "racing_bulls").EngineSupplier);
        Assert.Equal("Mercedes", repo.GetSeason(2009).Constructors.Single(c => c.ConstructorId == "brawn").EngineSupplier);
        Assert.Equal("Renault", repo.GetSeason(1995).Constructors.Single(c => c.ConstructorId == "benetton").EngineSupplier);

        // 3. 2025 vs 2026 Official Calendar: Madrid forbidden in 2025, present as Round 16 in 2026;
        // 2026 has 24 official rounds (synchronized with season) and zero "Bahrain Grand Prix in Malaysia" / sepang
        var cal2025 = repo.GetCalendar(2025);
        var cal2026 = repo.GetCalendar(2026);
        Assert.DoesNotContain(cal2025.Rounds, r =>
            r.CircuitId.Equals("madring", StringComparison.OrdinalIgnoreCase) ||
            r.Locality.Contains("Madrid", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(24, cal2026.TotalRounds);
        Assert.DoesNotContain(cal2026.Rounds, r =>
            r.CircuitId.Equals("sepang", StringComparison.OrdinalIgnoreCase) ||
            r.OfficialRaceName.Contains("Bahrain Grand Prix in Malaysia", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(cal2026.Rounds, r => r.Round == 4 && r.CircuitId.Equals("bahrain", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(cal2026.Rounds, r => r.Round == 5 && r.CircuitId.Equals("jeddah", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(cal2026.Rounds, r =>
            r.Round == 16 &&
            r.CircuitId.Equals("madring", StringComparison.OrdinalIgnoreCase) &&
            r.Target3DTrackAssetId.Equals("madring", StringComparison.OrdinalIgnoreCase));

        // 4. 2026 Grid: Zero Lotus, totalRounds=24 synchronized, and EXACTLY the 11 official constructors including Cadillac and Audi
        var s2026 = repo.GetSeason(2026);
        Assert.Equal(24, s2026.TotalRounds);
        Assert.Equal(11, s2026.Constructors.Count);
        Assert.DoesNotContain(s2026.Constructors, c => c.ConstructorId.Contains("lotus", StringComparison.OrdinalIgnoreCase));
        Assert.Throws<InvalidOperationException>(() => repo.BuildAnnualConstructorCarConfig(BaseEras, 2026, "lotus"));

        var expected2026 = new HashSet<string>(StringComparer.Ordinal)
        {
            "Mercedes", "Ferrari", "McLaren", "Red Bull", "Racing Bulls",
            "Alpine", "Aston Martin", "Haas", "Williams", "Cadillac", "Audi"
        };
        var actual2026 = s2026.Constructors.Select(c => c.ConstructorName).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(expected2026, actual2026);
    }

    [Fact]
    public void ProportionalPerformanceRanking_And_AnnualRegulations_DifferentiateYearsAndCloseRivals()
    {
        var repo = new HistoricalSeasonRepository(DataDir);

        // Annual regulations: 2004 != 2005 != 2008; 2022 porpoising > 2025; 2026 Active Aero X/Z
        var reg2004 = repo.GetSeason(2004).AnnualRegulationSpec;
        var reg2005 = repo.GetSeason(2005).AnnualRegulationSpec;
        var reg2008 = repo.GetSeason(2008).AnnualRegulationSpec;
        Assert.NotEqual(reg2004.AnnualAeroClMultiplier, reg2005.AnnualAeroClMultiplier);
        Assert.True(reg2004.TireChangeAllowedInRace && !reg2005.TireChangeAllowedInRace);
        Assert.Equal(10, reg2004.EngineCylinders);
        Assert.Equal(8, reg2008.EngineCylinders);

        var car2022 = repo.BuildAnnualConstructorCarConfig(BaseEras, 2022, "red_bull");
        var car2025 = repo.BuildAnnualConstructorCarConfig(BaseEras, 2025, "red_bull");
        var car2026 = repo.BuildAnnualConstructorCarConfig(BaseEras, 2026, "mercedes");
        Assert.True(car2022.PorpoisingSensitivity > car2025.PorpoisingSensitivity * 2.0f);
        Assert.True(car2026.Has2026ActiveAeroXZ && !car2026.HasDrs);

        // Proportional performance: 2026 Red Bull (485 pts) vs McLaren (484 pts) must be nearly tied,
        // whereas Mercedes (736 pts) vs Cadillac (0 pts) must show a substantial performance gap.
        var s2026 = repo.GetSeason(2026);
        var rbr = s2026.Constructors.Single(c => c.ConstructorId == "red_bull");
        var mcl = s2026.Constructors.Single(c => c.ConstructorId == "mclaren");
        var mer = s2026.Constructors.Single(c => c.ConstructorId == "mercedes");
        var cad = s2026.Constructors.Single(c => c.ConstructorId == "cadillac");

        Assert.True(Math.Abs(rbr.ProportionalPerformanceIndex - mcl.ProportionalPerformanceIndex) < 0.001f);
        Assert.True(mer.ProportionalPerformanceIndex - cad.ProportionalPerformanceIndex > 0.10f);
    }

    [Fact]
    public void GeographicClimates_DisableDesertRainInQatarAndAbuDhabi_AndEnableHighRainAtInterlagos()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var climates = repo.GetClimates();
        Assert.True(climates.TotalCircuits >= 75);

        var qatar = repo.GetCircuitClimate("losail");
        var abuDhabi = repo.GetCircuitClimate("yas_marina");
        var interlagos = repo.GetCircuitClimate("interlagos");

        Assert.True(qatar.RainDisabled);
        Assert.True(abuDhabi.RainDisabled);
        Assert.Equal(0f, qatar.GetRainProbabilityForMonth(11));
        Assert.Equal(0f, abuDhabi.GetRainProbabilityForMonth(12));

        // Even with roll=0.0001, desert circuits stay dry
        var qatarWeather = repo.SampleGeographicWeatherForGrandPrix("losail", 11, 0.0001f);
        Assert.Equal(WeatherCondition.Dry, qatarWeather.Condition);
        Assert.Equal(0f, qatarWeather.BaseStandingWaterMm);

        // Interlagos in November has > 45% wet/drizzle chance
        float interlagosNovRain = interlagos.GetRainProbabilityForMonth(11);
        Assert.True(interlagosNovRain >= 0.45f, $"Expected high Interlagos Nov rain probability, got {interlagosNovRain}");

        var drizzleState = repo.SampleGeographicWeatherForGrandPrix("interlagos", 11, 0.10f);
        var heavyRainState = repo.SampleGeographicWeatherForGrandPrix("interlagos", 11, 0.45f);
        Assert.Equal(WeatherCondition.LightDrizzle, drizzleState.Condition);
        Assert.Equal(WeatherCondition.HeavyRain, heavyRainState.Condition);
        Assert.True(heavyRainState.BaseStandingWaterMm > drizzleState.BaseStandingWaterMm);

        // Lote 1 calibrated circuit profiles (topography + meteorological rain ceilings)
        foreach (string vegasKey in new[] { "vegas", "las_vegas", "caesars_palace" })
        {
            var v = repo.GetCircuitClimate(vegasKey);
            Assert.Equal(610f, v.AltitudeM);
            Assert.True(v.DefaultRainProbability01 <= 0.035f && v.GetRainProbabilityForMonth(11) <= 0.035f);
        }

        var phoenix = repo.GetCircuitClimate("phoenix");
        Assert.Equal(331f, phoenix.AltitudeM);
        Assert.True(phoenix.DefaultRainProbability01 <= 0.035f && phoenix.GetRainProbabilityForMonth(3) <= 0.035f);

        var baku = repo.GetCircuitClimate("baku");
        Assert.Equal(-28f, baku.AltitudeM);
        Assert.True(baku.DefaultRainProbability01 <= 0.065f && baku.GetRainProbabilityForMonth(4) <= 0.065f);

        Assert.Equal(2f, repo.GetCircuitClimate("miami").AltitudeM);
        Assert.Equal(0.28f, repo.GetCircuitClimate("miami").DefaultRainProbability01, 3);
        Assert.Equal(10f, repo.GetCircuitClimate("albert_park").AltitudeM);
        Assert.Equal(0.24f, repo.GetCircuitClimate("albert_park").DefaultRainProbability01, 3);
        Assert.Equal(3f, repo.GetCircuitClimate("zandvoort").AltitudeM);
        Assert.Equal(0.36f, repo.GetCircuitClimate("zandvoort").DefaultRainProbability01, 3);
        Assert.Equal(5f, repo.GetCircuitClimate("marina_bay").AltitudeM);
        Assert.Equal(37f, repo.GetCircuitClimate("imola").AltitudeM);
        Assert.Equal(15f, repo.GetCircuitClimate("villeneuve").AltitudeM);
        Assert.Equal(120f, repo.GetCircuitClimate("catalunya").AltitudeM);
        Assert.Equal(210f, repo.GetCircuitClimate("hungaroring").AltitudeM);
        Assert.Equal(677f, repo.GetCircuitClimate("red_bull_ring").AltitudeM);
        Assert.Equal(161f, repo.GetCircuitClimate("americas").AltitudeM);
        Assert.Equal(1500f, repo.GetCircuitClimate("kyalami").AltitudeM);
        Assert.Equal(2240f, repo.GetCircuitClimate("rodriguez").AltitudeM);

        // Verify generator script is cross-platform with zero hardcoded Linux paths
        string generatorScript = File.ReadAllText(Path.Combine(DataDir, "..", "build", "generate_f1_historical_db.py"));
        Assert.DoesNotContain("/home/antigravity", generatorScript, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("--cache-dir", generatorScript, StringComparison.Ordinal);
        Assert.Contains("F1SIM_JOLPICA_CACHE_DIR", generatorScript, StringComparison.Ordinal);
    }

    [Fact]
    public void ApplyCircuitClimateToPhysics_WiresApplyClimateParameters_EvaporationAndCodexParityForVegasPhoenixBaku()
    {
        var repo = new HistoricalSeasonRepository(DataDir);

        // 1. Exact Codex climate parity for vegas (+ aliases las_vegas/caesars_palace), phoenix, and baku
        foreach (string vegasKey in new[] { "vegas", "las_vegas", "caesars_palace" })
        {
            var v = repo.GetCircuitClimate(vegasKey);
            Assert.Equal(610f, v.AltitudeM);
            Assert.Equal(15.5f, v.AmbientC, 3);
            Assert.Equal(19.5f, v.TrackDryC, 3);
            Assert.Equal(0.26f, v.Humidity, 3);
            Assert.Equal(8.0f, v.PeakRainMmH, 3);
            Assert.Equal(0.011f, v.DrainagePerS, 4);
            Assert.Equal(1.8f, v.PondingFactor, 3);
            Assert.False(v.RainDisabled);
            Assert.True(v.DefaultRainProbability01 <= 0.035f && v.GetRainProbabilityForMonth(11) <= 0.035f);
        }

        var phoenix = repo.GetCircuitClimate("phoenix");
        Assert.Equal(331f, phoenix.AltitudeM);
        Assert.Equal(27.0f, phoenix.AmbientC, 3);
        Assert.Equal(42.0f, phoenix.TrackDryC, 3);
        Assert.Equal(0.24f, phoenix.Humidity, 3);
        Assert.Equal(9.0f, phoenix.PeakRainMmH, 3);
        Assert.Equal(0.011f, phoenix.DrainagePerS, 4);
        Assert.Equal(1.8f, phoenix.PondingFactor, 3);
        Assert.False(phoenix.RainDisabled);
        Assert.True(phoenix.DefaultRainProbability01 <= 0.035f && phoenix.GetRainProbabilityForMonth(3) <= 0.035f);

        var baku = repo.GetCircuitClimate("baku");
        Assert.Equal(-28f, baku.AltitudeM);
        Assert.Equal(24.0f, baku.AmbientC, 3);
        Assert.Equal(37.0f, baku.TrackDryC, 3);
        Assert.Equal(0.50f, baku.Humidity, 3);
        Assert.Equal(14.0f, baku.PeakRainMmH, 3);
        Assert.Equal(0.010f, baku.DrainagePerS, 4);
        Assert.Equal(2.1f, baku.PondingFactor, 3);
        Assert.False(baku.RainDisabled);
        Assert.True(baku.DefaultRainProbability01 <= 0.065f && baku.GetRainProbabilityForMonth(4) <= 0.065f);

        // 2. Desert circuits (losail, yas_marina) forced strictly Dry even when ApplyCircuitClimateToPhysics runs on a HeavyRain state
        foreach (string desertId in new[] { "losail", "yas_marina" })
        {
            var wetAttempt = WeatherTrackLutState.Create(WeatherCondition.HeavyRain);
            repo.ApplyCircuitClimateToPhysics(desertId, ref wetAttempt);
            Assert.Equal(WeatherCondition.Dry, wetAttempt.Condition);
            Assert.Equal(0f, wetAttempt.RainIntensityMmPerMin);
            Assert.Equal(0f, wetAttempt.BaseStandingWaterMm);

            var overrideAttempt = repo.SampleGeographicWeatherForGrandPrix(desertId, 11, 0.0f, WeatherCondition.HeavyRain);
            Assert.Equal(WeatherCondition.Dry, overrideAttempt.Condition);
            Assert.Equal(0f, overrideAttempt.BaseStandingWaterMm);
        }

        // 3. ApplyClimateParameters wires _drainagePerSecond + _evaporationPerSecond for any of the 75+ historical circuits:
        // After rain stops, hot/dry Phoenix (humidity=0.24, drainage=0.011) must evaporate/drain standing water faster than humid Monaco (humidity=0.70, drainage=0.006).
        var phoenixState = repo.SampleGeographicWeatherForGrandPrix("phoenix", 3, 0.0f, WeatherCondition.HeavyRain);
        var monacoState = repo.SampleGeographicWeatherForGrandPrix("monaco", 5, 0.0f, WeatherCondition.HeavyRain);
        Assert.Equal(27.0f, phoenixState.AmbientTempC, 3);
        Assert.Equal(331f, phoenixState.AltitudeMeters, 3);
        Assert.True(phoenixState.BaseStandingWaterMm > 0f);
        Assert.True(monacoState.BaseStandingWaterMm > 0f);

        // Normalize starting water to identical depth, stop rain, and step 45 seconds of evaporation + drainage
        phoenixState.BaseStandingWaterMm = 4.0f;
        monacoState.BaseStandingWaterMm = 4.0f;
        phoenixState.RainIntensityMmPerMin = 0f;
        monacoState.RainIntensityMmPerMin = 0f;
        for (int s = 0; s < 45; s++)
        {
            phoenixState.StepEnvironmentZeroAlloc(1.0f);
            monacoState.StepEnvironmentZeroAlloc(1.0f);
        }
        Assert.True(phoenixState.BaseStandingWaterMm < monacoState.BaseStandingWaterMm,
            $"Arid Phoenix ({phoenixState.BaseStandingWaterMm:F3} mm) must dry faster than humid Monaco ({monacoState.BaseStandingWaterMm:F3} mm).");

        // 4. Historical circuit outside Codex's 15-track subset (e.g., Suzuka, Kyalami) applies cleanly via ApplyCircuitClimateToPhysics
        var suzuka = WeatherTrackLutState.Create(WeatherCondition.LightDrizzle);
        repo.ApplyCircuitClimateToPhysics("suzuka", ref suzuka);
        Assert.Equal(52f, suzuka.AltitudeMeters, 2);
        Assert.Equal(22.0f, suzuka.AmbientTempC, 2);
        Assert.True(suzuka.RainIntensityMmPerMin > 0f && suzuka.BaseStandingWaterMm > 0f);
    }

    [Fact]
    public void ValidatedPitStopOrder_AllowsRefuelingIn1994To2009_Blocks2010To2026_AndRejectsIllegalCompounds()
    {
        var repo = new HistoricalSeasonRepository(DataDir);

        // 1. 2009 (Brawn): refueling ALLOWED (1994–2009 window) and slick Medium allowed
        var era2009 = repo.BuildAnnualConstructorCarConfig(BaseEras, 2009, "brawn").BakeToZeroAllocStruct();
        Assert.True(HistoricalSeasonRepository.IsRefuelingAllowedForSeason(in era2009));
        Assert.True(repo.TryBuildValidatedPitStopOrder(
            in era2009, TireCompoundType.Medium, repairFrontWing: true, frontWingAngleDelta: 0.12f,
            requestedRefuelTargetKg: 58f, out var order2009, out string reason2009));
        Assert.Equal(TireCompoundType.Medium, order2009.NextCompound);
        Assert.Equal(58f, order2009.RefuelTargetKg, 3);
        Assert.True(order2009.RepairFrontWing);
        Assert.Equal(0.12f, order2009.FrontWingAngleDelta, 4);
        Assert.True(string.IsNullOrEmpty(reason2009));

        // 2. 2004 (Ferrari): grooved tires allowed + refueling allowed, but slick Soft REJECTED
        var era2004 = repo.BuildAnnualConstructorCarConfig(BaseEras, 2004, "ferrari").BakeToZeroAllocStruct();
        Assert.True(HistoricalSeasonRepository.IsRefuelingAllowedForSeason(in era2004));
        Assert.True(repo.TryBuildValidatedPitStopOrder(
            in era2004, TireCompoundType.Grooved1998_2008, repairFrontWing: false, frontWingAngleDelta: 0f,
            requestedRefuelTargetKg: 65f, out var order2004, out _));
        Assert.Equal(65f, order2004.RefuelTargetKg, 3);

        Assert.False(repo.TryBuildValidatedPitStopOrder(
            in era2004, TireCompoundType.Soft, repairFrontWing: false, frontWingAngleDelta: 0f,
            requestedRefuelTargetKg: 50f, out _, out string bad2004));
        Assert.False(string.IsNullOrWhiteSpace(bad2004));

        // 3. 2010–2013 & 2014–2026: refueling strictly blocked/zeroed even when requested > 0
        foreach (int year in new[] { 2010, 2011, 2012, 2013, 2014, 2025, 2026 })
        {
            string cid = year == 2026 ? "mercedes" : (year >= 2025 ? "mclaren" : "red_bull");
            var eraNoRefuel = repo.BuildAnnualConstructorCarConfig(BaseEras, year, cid).BakeToZeroAllocStruct();
            Assert.False(HistoricalSeasonRepository.IsRefuelingAllowedForSeason(in eraNoRefuel));

            Assert.True(repo.TryBuildValidatedPitStopOrder(
                in eraNoRefuel, TireCompoundType.Hard, repairFrontWing: true, frontWingAngleDelta: -0.08f,
                requestedRefuelTargetKg: 70f, out var orderNoRefuel, out string refuelNotice));
            Assert.Equal(TireCompoundType.Hard, orderNoRefuel.NextCompound);
            Assert.Equal(0f, orderNoRefuel.RefuelTargetKg);
            Assert.False(string.IsNullOrWhiteSpace(refuelNotice));
        }

        // 4. 2026 rejects illegal historical compounds (HistoricalBiasPly, Grooved1998_2008, StreetPerformance)
        var era2026 = repo.BuildAnnualConstructorCarConfig(BaseEras, 2026, "mercedes").BakeToZeroAllocStruct();
        foreach (var illegal in new[] { TireCompoundType.HistoricalBiasPly, TireCompoundType.Grooved1998_2008, TireCompoundType.StreetPerformance })
        {
            Assert.False(repo.TryBuildValidatedPitStopOrder(
                in era2026, illegal, repairFrontWing: false, frontWingAngleDelta: 0f,
                requestedRefuelTargetKg: 0f, out _, out string illegalMsg));
            Assert.False(string.IsNullOrWhiteSpace(illegalMsg));
        }

        // 5. 1955 rejects modern Soft, accepts HistoricalBiasPly, and zeroes refueling + pre-wing adjustments
        var era1955 = repo.BuildAnnualConstructorCarConfig(BaseEras, 1955, "mercedes").BakeToZeroAllocStruct();
        Assert.False(HistoricalSeasonRepository.IsRefuelingAllowedForSeason(in era1955));
        Assert.False(repo.TryBuildValidatedPitStopOrder(
            in era1955, TireCompoundType.Soft, false, 0f, 0f, out _, out string msg1955));
        Assert.False(string.IsNullOrWhiteSpace(msg1955));
        Assert.True(repo.TryBuildValidatedPitStopOrder(
            in era1955, TireCompoundType.HistoricalBiasPly, repairFrontWing: true, frontWingAngleDelta: 0.2f,
            requestedRefuelTargetKg: 40f, out var order1955, out _));
        Assert.Equal(0f, order1955.RefuelTargetKg);
        Assert.Equal(0f, order1955.FrontWingAngleDelta);
        Assert.False(order1955.RepairFrontWing);
    }

    [Fact]
    public void All77Seasons_HaveCanonicalTireSuppliers_AndRealisticTeamThermalProfiles()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var canonicalBrands = new HashSet<string>(StringComparer.Ordinal)
        {
            "Pirelli", "Goodyear", "Bridgestone", "Michelin",
            "Dunlop", "Firestone", "Englebert", "Continental", "Avon"
        };

        var brands1950To1967 = new HashSet<string>(StringComparer.Ordinal);
        var brands1977To1984 = new HashSet<string>(StringComparer.Ordinal);
        var brands1997To1998 = new HashSet<string>(StringComparer.Ordinal);

        for (int year = 1950; year <= 2026; year++)
        {
            var season = repo.GetSeason(year);
            foreach (var ctor in season.Constructors)
            {
                Assert.Contains(ctor.TireSupplier, canonicalBrands);
                Assert.InRange(ctor.TireHeatGenerationScale, 0.84f, 1.18f);
                Assert.InRange(ctor.FrontRearThermalBias, -0.30f, 0.30f);
                Assert.InRange(ctor.TireCoolingDuctEfficiency, 0.88f, 1.12f);

                if (year >= 2011)
                    Assert.Equal("Pirelli", ctor.TireSupplier);
                if (year is >= 2007 and <= 2010)
                    Assert.Equal("Bridgestone", ctor.TireSupplier);
                if (year <= 1967)
                    brands1950To1967.Add(ctor.TireSupplier);
                if (year is >= 1977 and <= 1984)
                    brands1977To1984.Add(ctor.TireSupplier);
                if (year is 1997 or 1998)
                    brands1997To1998.Add(ctor.TireSupplier);
            }
        }

        // Exact historical checkpoints required by contract
        Assert.Equal("Goodyear", repo.GetSeason(1988).Constructors.Single(c => c.ConstructorId == "mclaren").TireSupplier);

        var s2004 = repo.GetSeason(2004).Constructors.ToDictionary(c => c.ConstructorId, c => c.TireSupplier);
        foreach (string bs in new[] { "ferrari", "sauber", "jordan", "minardi" })
            Assert.Equal("Bridgestone", s2004[bs]);
        foreach (string mi in new[] { "mclaren", "williams", "renault", "bar", "toyota", "jaguar" })
            Assert.Equal("Michelin", s2004[mi]);

        Assert.Equal("Pirelli", repo.GetSeason(2025).Constructors.Single(c => c.ConstructorId == "mclaren").TireSupplier);
        Assert.Equal(11, repo.GetSeason(2026).Constructors.Count);
        Assert.All(repo.GetSeason(2026).Constructors, c => Assert.Equal("Pirelli", c.TireSupplier));

        Assert.Contains("Goodyear", brands1997To1998);
        Assert.Contains("Bridgestone", brands1997To1998);
        Assert.Contains("Goodyear", brands1977To1984);
        Assert.Contains("Michelin", brands1977To1984);
        Assert.Contains("Pirelli", brands1977To1984);
        Assert.Contains("Pirelli", brands1950To1967);
        Assert.Contains("Englebert", brands1950To1967);
        Assert.Contains("Continental", brands1950To1967);
        Assert.Contains("Dunlop", brands1950To1967);
        Assert.Contains("Firestone", brands1950To1967);
    }

    [Fact]
    public void BuildAnnualProportionalCarConfig_BindsTireSupplierThermalProfile_AndSeasonCompoundAllocationHelpers()
    {
        var repo = new HistoricalSeasonRepository(DataDir);

        // 1. Real constructor TireSupplier + thermal signature preserved on both EraPhysicsConfig and EraBakedConfig
        var mcl1988Dto = repo.GetSeason(1988).Constructors.Single(c => c.ConstructorId == "mclaren");
        var mcl1988 = repo.BuildAnnualProportionalCarConfig(1988, "mclaren");
        var mcl1988Baked = mcl1988.BakeToZeroAllocStruct();
        Assert.Equal(TireSupplierType.Goodyear, mcl1988.TireSupplier);
        Assert.Equal(TireSupplierType.Goodyear, mcl1988Baked.TireSupplier);
        Assert.Equal(mcl1988Dto.TireHeatGenerationScale, mcl1988Baked.TireHeatGenerationScale, 4);
        Assert.Equal(mcl1988Dto.FrontRearThermalBias, mcl1988Baked.FrontRearThermalBias, 4);
        Assert.Equal(mcl1988Dto.TireCoolingDuctEfficiency, mcl1988Baked.TireCoolingDuctEfficiency, 4);

        var fer2004Dto = repo.GetSeason(2004).Constructors.Single(c => c.ConstructorId == "ferrari");
        var fer2004 = repo.BuildAnnualProportionalCarConfig(2004, "ferrari");
        var fer2004Baked = fer2004.BakeToZeroAllocStruct();
        Assert.Equal(TireSupplierType.Bridgestone, fer2004.TireSupplier);
        Assert.Equal(TireSupplierType.Bridgestone, fer2004Baked.TireSupplier);
        Assert.Equal(fer2004Dto.TireHeatGenerationScale, fer2004Baked.TireHeatGenerationScale, 4);
        Assert.Equal(fer2004Dto.FrontRearThermalBias, fer2004Baked.FrontRearThermalBias, 4);
        Assert.Equal(fer2004Dto.TireCoolingDuctEfficiency, fer2004Baked.TireCoolingDuctEfficiency, 4);
        Assert.Contains(TireCompoundType.GroovedSoft, fer2004.AllowedTireCompounds);
        Assert.Contains(TireCompoundType.GroovedHard, fer2004.AllowedTireCompounds);
        Assert.True(fer2004Baked.AllowsCompound(TireCompoundType.GroovedSoft));
        Assert.True(fer2004Baked.AllowsCompound(TireCompoundType.GroovedHard));
        Assert.False(fer2004Baked.AllowsCompound(TireCompoundType.Soft));

        var mcl2004Dto = repo.GetSeason(2004).Constructors.Single(c => c.ConstructorId == "mclaren");
        var mcl2004 = repo.BuildAnnualProportionalCarConfig(2004, "mclaren");
        var mcl2004Baked = mcl2004.BakeToZeroAllocStruct();
        Assert.Equal(TireSupplierType.Michelin, mcl2004.TireSupplier);
        Assert.Equal(TireSupplierType.Michelin, mcl2004Baked.TireSupplier);
        Assert.Equal(mcl2004Dto.TireHeatGenerationScale, mcl2004Baked.TireHeatGenerationScale, 4);
        Assert.Equal(mcl2004Dto.FrontRearThermalBias, mcl2004Baked.FrontRearThermalBias, 4);
        Assert.Equal(mcl2004Dto.TireCoolingDuctEfficiency, mcl2004Baked.TireCoolingDuctEfficiency, 4);

        var mcl2025Dto = repo.GetSeason(2025).Constructors.Single(c => c.ConstructorId == "mclaren");
        var mcl2025 = repo.BuildAnnualProportionalCarConfig(2025, "mclaren");
        var mcl2025Baked = mcl2025.BakeToZeroAllocStruct();
        Assert.Equal(TireSupplierType.Pirelli, mcl2025.TireSupplier);
        Assert.Equal(TireSupplierType.Pirelli, mcl2025Baked.TireSupplier);
        Assert.Equal(mcl2025Dto.TireHeatGenerationScale, mcl2025Baked.TireHeatGenerationScale, 4);
        Assert.Equal(mcl2025Dto.FrontRearThermalBias, mcl2025Baked.FrontRearThermalBias, 4);
        Assert.Equal(mcl2025Dto.TireCoolingDuctEfficiency, mcl2025Baked.TireCoolingDuctEfficiency, 4);

        // 2. Season compound helper: 7 compounds in 2016, GroovedSoft/GroovedHard in 2004, Pirelli C1-C5 triad in 2019-2026
        var mer2016 = repo.BuildAnnualProportionalCarConfig(2016, "mercedes");
        var compounds2016 = HistoricalSeasonRepository.GetAllowedTireCompoundsForSeason(2016);
        Assert.Equal(7, mer2016.AllowedTireCompounds.Count);
        Assert.Equal(7, compounds2016.Count);
        Assert.Equal(mer2016.AllowedTireCompounds, compounds2016);
        Assert.Contains(TireCompoundType.Ultrasoft, compounds2016);
        Assert.Contains(TireCompoundType.Supersoft, compounds2016);
        Assert.Contains(TireCompoundType.ExtremeWet, compounds2016);

        var alloc2004 = HistoricalSeasonRepository.GetSeasonTireAllocation(2004);
        Assert.False(alloc2004.UsesPirelliWeekendTriad);
        Assert.Equal(
            new[] { TireCompoundType.GroovedSoft, TireCompoundType.GroovedHard, TireCompoundType.Intermediate, TireCompoundType.ExtremeWet },
            alloc2004.SeasonAllowedCompounds);

        // High-abrasion circuit (Silverstone) -> C1 / C2 / C3
        var silverstone2025 = repo.GetWeekendTireAllocation(2025, "silverstone");
        Assert.True(silverstone2025.UsesPirelliWeekendTriad);
        Assert.Equal(TireCompoundType.PirelliC1, silverstone2025.WeekendHardCompound);
        Assert.Equal(TireCompoundType.PirelliC2, silverstone2025.WeekendMediumCompound);
        Assert.Equal(TireCompoundType.PirelliC3, silverstone2025.WeekendSoftCompound);
        Assert.Equal(
            new[] { TireCompoundType.PirelliC3, TireCompoundType.PirelliC2, TireCompoundType.PirelliC1, TireCompoundType.Intermediate, TireCompoundType.ExtremeWet },
            silverstone2025.WeekendSelectableCompounds);

        // Medium-abrasion circuit (Interlagos) -> C2 / C3 / C4
        var interlagos2026 = repo.GetWeekendTireAllocation(2026, "interlagos");
        Assert.True(interlagos2026.UsesPirelliWeekendTriad);
        Assert.Equal(TireCompoundType.PirelliC2, interlagos2026.WeekendHardCompound);
        Assert.Equal(TireCompoundType.PirelliC3, interlagos2026.WeekendMediumCompound);
        Assert.Equal(TireCompoundType.PirelliC4, interlagos2026.WeekendSoftCompound);

        // Low-abrasion street circuit (Monaco) -> C3 / C4 / C5
        var monaco2019 = repo.GetWeekendTireAllocation(2019, "monaco");
        Assert.True(monaco2019.UsesPirelliWeekendTriad);
        Assert.Equal(TireCompoundType.PirelliC3, monaco2019.WeekendHardCompound);
        Assert.Equal(TireCompoundType.PirelliC4, monaco2019.WeekendMediumCompound);
        Assert.Equal(TireCompoundType.PirelliC5, monaco2019.WeekendSoftCompound);

        var monacoSelectable = HistoricalSeasonRepository.GetAllowedTireCompoundsForSeason(2026, trackAbrasion01: 0.15f, weekendTriadOnly: true);
        Assert.Equal(
            new[] { TireCompoundType.PirelliC5, TireCompoundType.PirelliC4, TireCompoundType.PirelliC3, TireCompoundType.Intermediate, TireCompoundType.ExtremeWet },
            monacoSelectable);
    }

    [Fact]
    public void All78Tracks_CompileWithTrackSplineCompiler_MatchLengthWithin1Pct_AndZeroIllegalCrossings()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var uniqueCircuitIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int year = 1950; year <= 2026; year++)
        {
            foreach (var round in repo.GetCalendar(year).Rounds)
                uniqueCircuitIds.Add(round.CircuitId);
        }

        Assert.Equal(78, uniqueCircuitIds.Count);
        string tracksDir = Path.Combine(DataDir, "tracks");
        Assert.Equal(78, Directory.GetFiles(tracksDir, "*.json").Length);

        var urbanCircuits = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "monaco", "albert_park", "baku", "jeddah", "marina_bay", "miami", "vegas", "madring",
            "villeneuve", "adelaide", "long_beach", "detroit", "valencia", "phoenix", "las_vegas",
            "montjuic", "pedralbes", "boavista", "dallas", "monsanto", "sochi"
        };

        foreach (string cid in uniqueCircuitIds.OrderBy(x => x, StringComparer.Ordinal))
        {
            string trackPath = repo.ResolveTrackDefinitionPath(cid);
            var dto = TrackDefinitionDto.LoadFromFile(trackPath);

            Assert.Equal(Path.GetFileNameWithoutExtension(trackPath), dto.TrackId);
            Assert.True(dto.ControlNodes.Count >= 16, $"Track '{cid}' has only {dto.ControlNodes.Count} control nodes (< 16).");
            Assert.NotEmpty(dto.BrakingZones);
            Assert.NotEmpty(dto.ActiveAeroZones);
            Assert.True(dto.PitLane.SpeedLimitKph > 0f && dto.PitLane.EntryDistanceM != dto.PitLane.ExitDistanceM);
            foreach (var node in dto.ControlNodes)
            {
                Assert.InRange(node.WidthM, 10f, 15f);
                Assert.False(string.IsNullOrWhiteSpace(node.LandmarkName));
            }

            var baked = TrackSplineCompiler.Compile1To1(dto, 1.25f);
            float relErr = MathF.Abs(baked.TotalLengthMeters - dto.OfficialLengthMeters) / dto.OfficialLengthMeters;
            Assert.True(relErr <= 0.01f,
                $"Track '{cid}' compiled length {baked.TotalLengthMeters:F2}m deviates {relErr * 100f:F3}% (>1%) from official {dto.OfficialLengthMeters:F2}m.");
            Assert.True(baked.Samples.Length >= 64);
            Assert.NotEmpty(baked.BrakeBoards);
            Assert.NotEmpty(baked.AeroZones);

            if (urbanCircuits.Contains(cid))
            {
                Assert.Contains("urbano", dto.ProfileCategoryPtBr, StringComparison.OrdinalIgnoreCase);
                ref readonly var s0 = ref baked.Samples[0];
                Assert.True(s0.BarrierOffsetLeftM <= 0.5f * s0.TrackWidthM + 2.0f,
                    $"Urban circuit '{cid}' did not trigger narrow urban barrier offset ({s0.BarrierOffsetLeftM:F2}m).");
            }

            var meshes = TrackSplineCompiler.BuildSeparatedCollisionAndVisualMeshes(in baked, visualLodStride: 2);
            Assert.NotEmpty(meshes.CollisionIndices);
            Assert.NotEmpty(meshes.AsphaltIndices);

            // Spatial-grid full-resolution 2D self-intersection check on compiled 1.25m samples
            var crossings = FindCompiled2DCrossings(baked.Samples);
            if (cid.Equals("suzuka", StringComparison.OrdinalIgnoreCase))
            {
                Assert.NotEmpty(crossings);
                foreach (float absDy in crossings)
                    Assert.True(absDy >= 5.5f, $"Suzuka overpass vertical clearance |ΔY|={absDy:F2}m < 5.5m.");
            }
            else
            {
                Assert.True(crossings.Count == 0,
                    $"Track '{cid}' has {crossings.Count} unexpected 2D self-intersection(s).");
            }
        }
    }

    private static List<float> FindCompiled2DCrossings(SplineBakedPoint[] samples)
    {
        const float cellSize = 20f;
        int m = samples.Length;
        var grid = new Dictionary<(int, int), List<int>>(m);
        for (int i = 0; i < m; i++)
        {
            var a = samples[i].CenterPos;
            var b = samples[(i + 1) % m].CenterPos;
            int gx0 = (int)MathF.Floor(MathF.Min(a.X, b.X) / cellSize);
            int gx1 = (int)MathF.Floor(MathF.Max(a.X, b.X) / cellSize);
            int gz0 = (int)MathF.Floor(MathF.Min(a.Z, b.Z) / cellSize);
            int gz1 = (int)MathF.Floor(MathF.Max(a.Z, b.Z) / cellSize);
            for (int gx = gx0; gx <= gx1; gx++)
            {
                for (int gz = gz0; gz <= gz1; gz++)
                {
                    if (!grid.TryGetValue((gx, gz), out var bucket))
                    {
                        bucket = new List<int>(4);
                        grid[(gx, gz)] = bucket;
                    }
                    bucket.Add(i);
                }
            }
        }

        static float Cross2D(in F1SimCore.Physics.Math.Vec3 o, in F1SimCore.Physics.Math.Vec3 p, in F1SimCore.Physics.Math.Vec3 q) =>
            (p.X - o.X) * (q.Z - o.Z) - (p.Z - o.Z) * (q.X - o.X);

        var checkedPairs = new HashSet<long>();
        var crossings = new List<float>();
        foreach (var bucket in grid.Values)
        {
            if (bucket.Count < 2) continue;
            for (int bi = 0; bi < bucket.Count; bi++)
            {
                int i = bucket[bi];
                var a1 = samples[i].CenterPos;
                var a2 = samples[(i + 1) % m].CenterPos;
                float ax0 = MathF.Min(a1.X, a2.X), ax1 = MathF.Max(a1.X, a2.X);
                float az0 = MathF.Min(a1.Z, a2.Z), az1 = MathF.Max(a1.Z, a2.Z);
                for (int bj = bi + 1; bj < bucket.Count; bj++)
                {
                    int j = bucket[bj];
                    int lo = i < j ? i : j;
                    int hi = i < j ? j : i;
                    if (hi - lo <= 1 || (lo == 0 && hi == m - 1)) continue;
                    long key = ((long)lo << 20) | (uint)hi;
                    if (!checkedPairs.Add(key)) continue;

                    var b1 = samples[j].CenterPos;
                    var b2 = samples[(j + 1) % m].CenterPos;
                    if (MathF.Max(b1.X, b2.X) < ax0 || MathF.Min(b1.X, b2.X) > ax1) continue;
                    if (MathF.Max(b1.Z, b2.Z) < az0 || MathF.Min(b1.Z, b2.Z) > az1) continue;

                    float d1 = Cross2D(in a1, in a2, in b1);
                    float d2 = Cross2D(in a1, in a2, in b2);
                    if (!((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f))) continue;
                    float d3 = Cross2D(in b1, in b2, in a1);
                    float d4 = Cross2D(in b1, in b2, in a2);
                    if (!((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f))) continue;

                    float t = d3 / (d3 - d4);
                    float u = d1 / (d1 - d2);
                    float ya = a1.Y + t * (a2.Y - a1.Y);
                    float yb = b1.Y + u * (b2.Y - b1.Y);
                    crossings.Add(MathF.Abs(ya - yb));
                }
            }
        }
        return crossings;
    }
}
