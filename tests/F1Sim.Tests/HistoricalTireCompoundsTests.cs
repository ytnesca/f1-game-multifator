using System.Runtime.CompilerServices;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Contracts;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Xunit;
using static F1SimCore.Physics.Config.TireCompoundType;

namespace F1Sim.Tests;

public sealed class HistoricalTireCompoundsTests(Xunit.Abstractions.ITestOutputHelper log)
{
    private static readonly EraCatalog Catalog = EraCatalog.LoadFromFile(
        Path.Combine(Program.LocateDataDirectory(), "eras", "eras_1950_2026.json"));

    private static EraPhysicsConfig Basis(int year) =>
        Catalog.Eras.Single(e => year >= e.YearStart && year <= e.YearEnd);

    [Fact]
    public void SerializedIdsMatchTableRowsAndTreadMetadata()
    {
        TireCompoundType[] ids =
        [
            HistoricalBiasPly, WideSlickClassic, Grooved1998_2008, Soft, Medium, Hard, Intermediate,
            ExtremeWet, StreetPerformance, GroovedSoft, GroovedHard, Supersoft, Ultrasoft, Hypersoft,
            Superhard, PirelliC1, PirelliC2, PirelliC3, PirelliC4, PirelliC5
        ];
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<TireCompoundSpec>());
        Assert.Equal(ids.Length, TireCompoundSpec.CompoundCount);
        Assert.Equal(ids, Enum.GetValues<TireCompoundType>());
        Assert.InRange(TireCompoundSpec.CompoundCount, 1, 32);
        for (int i = 0; i < ids.Length; i++)
        {
            Assert.Equal(i, (int)ids[i]);
            ref readonly var spec = ref TireCompoundSpec.Get(ids[i]);
            Assert.Equal(ids[i], spec.Id);
            Assert.Equal(ids[i] is Grooved1998_2008 or GroovedSoft or GroovedHard ? 4 : 0, spec.GrooveCount);
            Assert.Equal(ids[i] is Intermediate or ExtremeWet, spec.IsWetWeather);
        }
        Assert.Equal(0xFF0000u, TireCompoundSpec.Get(Supersoft).SidewallColorHex);
        Assert.Equal(0x800080u, TireCompoundSpec.Get(Ultrasoft).SidewallColorHex);
        Assert.Equal(0xFF69B4u, TireCompoundSpec.Get(Hypersoft).SidewallColorHex);
        Assert.Equal(0xFF8000u, TireCompoundSpec.Get(Superhard).SidewallColorHex);
        Assert.Equal(0x00C000u, TireCompoundSpec.Get(Intermediate).SidewallColorHex);
        Assert.Equal(0x0066FFu, TireCompoundSpec.Get(ExtremeWet).SidewallColorHex);
    }

    [Theory]
    [InlineData(1950, 1967, HistoricalBiasPly)]
    [InlineData(1968, 1982, WideSlickClassic, ExtremeWet)]
    [InlineData(1983, 1988, Soft, Medium, Hard, ExtremeWet)]
    [InlineData(1989, 1997, Soft, Medium, Hard, Intermediate, ExtremeWet)]
    [InlineData(1998, 2008, GroovedSoft, GroovedHard, Intermediate, ExtremeWet)]
    [InlineData(2009, 2015, Supersoft, Soft, Medium, Hard, Intermediate, ExtremeWet)]
    [InlineData(2016, 2017, Ultrasoft, Supersoft, Soft, Medium, Hard, Intermediate, ExtremeWet)]
    [InlineData(2018, 2018, Hypersoft, Ultrasoft, Supersoft, Soft, Medium, Hard, Superhard, Intermediate, ExtremeWet)]
    [InlineData(2019, 2026, PirelliC1, PirelliC2, PirelliC3, PirelliC4, PirelliC5, Soft, Medium, Hard, Intermediate, ExtremeWet)]
    public void AnnualSelectorMaskAndWetPresetMatchEverySeason(int first, int last, params TireCompoundType[] expected)
    {
        uint mask = 0;
        foreach (var id in expected) mask |= 1u << (int)id;
        for (int year = first; year <= last; year++)
        {
            var basis = Basis(year);
            var profile = SeasonProfiles.Formula(basis, year);
            var era = profile.BakeToZeroAllocStruct();
            Assert.Equal(expected, profile.AllowedTireCompounds);
            Assert.Equal(mask, era.AllowedTireCompoundsMask);
            Assert.Equal(basis.DefaultTireCompound, era.DefaultTireCompound);
            foreach (var id in Enum.GetValues<TireCompoundType>())
            {
                bool legacy = id == Grooved1998_2008 && year is >= 1998 and <= 2008;
                Assert.Equal(expected.Contains(id) || legacy, era.AllowsCompound(id));
            }
            var wet = GarageSetupStruct.CreatePreset(era, SetupPresetKind.WetWeather_Safe);
            Assert.Equal(year < 1968 ? HistoricalBiasPly : ExtremeWet, wet.Compound);
            Assert.True(era.AllowsCompound(wet.Compound));
        }
    }

    [Fact]
    public void InvalidIdsCannotAliasValidMaskBitsOrBypassBoundsAsDefault()
    {
        var dto = SeasonProfiles.Formula(Basis(2024), 2024);
        dto.DefaultTireCompound = (TireCompoundType)20;
        dto.AllowedTireCompounds = [(TireCompoundType)20, (TireCompoundType)32, (TireCompoundType)255];
        var era = dto.BakeToZeroAllocStruct();
        Assert.Equal(0u, era.AllowedTireCompoundsMask);
        era.AllowedTireCompoundsMask = uint.MaxValue;
        foreach (var invalid in dto.AllowedTireCompounds) Assert.False(era.AllowsCompound(invalid));
    }

    [Fact]
    public void SofterCompoundsTradeDurabilityForGrip()
    {
        static void Compare(TireCompoundType harder, TireCompoundType softer)
        {
            ref readonly var a = ref TireCompoundSpec.Get(harder);
            ref readonly var b = ref TireCompoundSpec.Get(softer);
            Assert.True(a.BaseMuLong < b.BaseMuLong && a.BaseMuLat < b.BaseMuLat);
            Assert.True(a.WearRatePerMJ < b.WearRatePerMJ);
        }
        Compare(GroovedHard, GroovedSoft);
        for (var id = PirelliC1; id < PirelliC5; id++)
        {
            Compare(id, id + 1);
            ref readonly var a = ref TireCompoundSpec.Get(id);
            ref readonly var b = ref TireCompoundSpec.Get(id + 1);
            Assert.True(a.OptTempMinC > b.OptTempMinC && a.OptTempMaxC > b.OptTempMaxC);
            Assert.True(a.CliffStart01 > b.CliffStart01);
        }
    }

    [Theory]
    [InlineData(1f, PirelliC1, PirelliC2, PirelliC3)]
    [InlineData(0.5f, PirelliC2, PirelliC3, PirelliC4)]
    [InlineData(0f, PirelliC3, PirelliC4, PirelliC5)]
    public void AbrasionSelectsWeekendTriad(float abrasion, TireCompoundType hard, TireCompoundType medium, TireCompoundType soft)
    {
        TireCompoundSpec.ResolvePirelliWeekendTriad(abrasion, out var h, out var m, out var s);
        Assert.Equal((hard, medium, soft), (h, m, s));
    }

    [Theory]
    [InlineData(1984, Medium, null)]
    [InlineData(1985, Medium, 90f)]
    [InlineData(1998, GroovedSoft, 84f)]
    [InlineData(2004, GroovedHard, 90f)]
    [InlineData(2008, Grooved1998_2008, 88f)]
    [InlineData(2009, Supersoft, 86f)]
    [InlineData(2016, Ultrasoft, 82f)]
    [InlineData(2018, Hypersoft, 78f)]
    [InlineData(2018, Superhard, 90f)]
    [InlineData(2019, PirelliC1, 90f)]
    [InlineData(2021, PirelliC2, 90f)]
    [InlineData(2022, PirelliC3, 70f)]
    [InlineData(2023, PirelliC4, 70f)]
    [InlineData(2024, PirelliC5, 70f)]
    [InlineData(2024, Intermediate, null)]
    [InlineData(2024, ExtremeWet, null)]
    public void PitServiceFitsRequestedTiresAtCorrectTemperature(int year, TireCompoundType next, float? blanketTempC)
    {
        var era = SeasonProfiles.Formula(Basis(year), year).BakeToZeroAllocStruct();
        var track = TrackSplineCompiler.Compile1To1(TrackDefinitionDto.LoadFromFile(
            Path.Combine(Program.LocateDataDirectory(), "tracks", "brianza_1_1.json")));
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var car = VehiclePhysicsState.Create(0, 0, era, true, GarageSetupStruct.CreateDefault(era),
            AssistSettingsStruct.AccessibleMobile);
        track.EvaluateAtDistance(track.PitEntryM + 1f, out var pt);
        float lateral = (pt.TrackWidthM * 0.5f + 0.5f) * (track.PitSide == TrackEdgeSide.Left ? -1f : 1f);
        car.PlaceOnTrack(era, track, weather, pt.DistanceM, lateral, track.PitSpeedLimitMps);
        var order = new PitStopOrderStruct { NextCompound = year < 2019 ? PirelliC5 : Hypersoft };
        Assert.False(PitStopExecutionSystem.TryRequestStop(ref car, era, order, 0f, 42));
        order.NextCompound = next;
        Assert.True(PitStopExecutionSystem.TryRequestStop(ref car, era, order, 0f, 42));
        for (int i = 0; i < 120 * 60 && car.PitStop.PitStopsCompleted == 0; i++)
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, era, default, ref track, ref weather,
                RaceRulesState.CreateGreen(), 99f, 0f, 1f / 120f);

        Assert.Equal(PitStopPhase.ExitingLane, car.PitStop.Phase);
        Assert.Equal(next, car.Setup.Compound);
        float expected = blanketTempC ?? weather.AmbientTempC;
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(expected, car.Wheels[i].SurfaceTempC);
            Assert.Equal(expected, car.Wheels[i].CarcassTempC);
        }
    }

    [Theory]
    [InlineData(120)]
    [InlineData(240)]
    public void LookupsAndLoadedPhysicsTicksAllocateNothing(int hz)
    {
        var track = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var command = new DriverCommandStruct { Throttle01 = 0.5f };
        var rules = RaceRulesState.CreateGreen();
        const int warmup = 32, ticks = 512;
        long allocated = 0;
        for (var id = GroovedSoft; id <= PirelliC5; id++)
        {
            int year = id <= GroovedHard ? 2004 : id <= Superhard ? 2018 : 2024;
            var era = SeasonProfiles.Formula(Basis(year), year).BakeToZeroAllocStruct();
            var setup = GarageSetupStruct.CreateDefault(era);
            setup.Compound = id;
            var car = VehiclePhysicsState.Create(0, 0, era, true, setup, AssistSettingsStruct.AccessibleMobile);
            car.PlaceOnTrack(era, track, weather, 10f, 0f, 30f);
            float total = 0f;
            long before = 0;
            for (int i = 0; i < warmup + ticks; i++)
            {
                if (i == warmup) before = GC.GetAllocatedBytesForCurrentThread();
                TireCompoundSpec.ResolvePirelliWeekendTriad((i % 3) * 0.5f, out var h, out var m, out var s);
                if (era.AllowsCompound(id))
                    total += TireCompoundSpec.Get(id).BaseMuLat + (int)h + (int)m + (int)s;
                ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, era, command, ref track, ref weather,
                    rules, 99f, 0f, 1f / hz);
            }
            allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(total > 0f && car.Wheels[0].NormalLoadFzN > 0f);
        }
        int count = PirelliC5 - GroovedSoft + 1;
        log.WriteLine($"Historical tires {hz} Hz, {count * ticks} ticks, {allocated} B");
        Assert.Equal(0L, allocated);
    }
}
