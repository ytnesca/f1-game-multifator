using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using F1Sim.Core;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Weather;
using Xunit;

namespace F1Sim.Tests.CoreGemini;

public sealed class Fase1HistoricalDatabaseTests
{
    private static readonly string DataDir = HistoricalSeasonRepository.ResolveDataDirectory(Program.LocateDataDirectory());
    private static readonly EraCatalog BaseEras = EraCatalog.LoadFromFile(Path.Combine(DataDir, "eras", "eras_1950_2026.json"));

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
            Assert.True(season.TotalRounds >= 7 && season.TotalRounds <= 25);
            Assert.NotEmpty(season.Constructors);
            Assert.True(repo.CachedSeasonCount <= 3, "LRU cache must never exceed maxCachedSeasonsInRam.");

            totalGps += calendar.TotalRounds;
        }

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

        // 2. 2004: Zero independent Mercedes constructor, while McLaren explicitly uses Mercedes engine
        var s2004 = repo.GetSeason(2004);
        Assert.DoesNotContain(s2004.Constructors, c => c.ConstructorId.Equals("mercedes", StringComparison.OrdinalIgnoreCase));
        var mcl2004 = Assert.Single(s2004.Constructors, c => c.ConstructorId.Equals("mclaren", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Mercedes", mcl2004.EngineSupplier, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(() => repo.BuildAnnualConstructorCarConfig(BaseEras, 2004, "mercedes"));

        // 3. 2025 vs 2026 Madrid GP: Forbidden in 2025, present in 2026
        var cal2025 = repo.GetCalendar(2025);
        var cal2026 = repo.GetCalendar(2026);
        Assert.DoesNotContain(cal2025.Rounds, r =>
            r.CircuitId.Equals("madring", StringComparison.OrdinalIgnoreCase) ||
            r.Locality.Contains("Madrid", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(cal2026.Rounds, r =>
            r.CircuitId.Equals("madring", StringComparison.OrdinalIgnoreCase) ||
            r.Locality.Contains("Madrid", StringComparison.OrdinalIgnoreCase));

        // 4. 2026 Grid: Zero Lotus, and EXACTLY the 11 official constructors including Cadillac and Audi
        var s2026 = repo.GetSeason(2026);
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
    }
}
