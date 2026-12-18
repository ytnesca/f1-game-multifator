using System.Runtime.CompilerServices;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Xunit;
using static F1SimCore.Physics.Config.TireSupplierType;

namespace F1Sim.Tests;

public sealed class TireSupplierAndChassisThermalTests(Xunit.Abstractions.ITestOutputHelper log)
{
    private static readonly EraCatalog Catalog = EraCatalog.LoadFromFile(
        Path.Combine(Program.LocateDataDirectory(), "eras", "eras_1950_2026.json"));

    private static EraPhysicsConfig Profile(int year, int team = 1, float upgrades = 0f) =>
        SeasonProfiles.Formula(Catalog.Eras.Single(e => year >= e.YearStart && year <= e.YearEnd), year, team, upgrades);

    [Fact]
    public void StableSupplierIdsAndNeutralLegacyCatalog()
    {
        TireSupplierType[] ids = [Generic, Pirelli, Goodyear, Bridgestone, Michelin, Dunlop, Firestone, Englebert, Continental, Avon];
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<TireSupplierSpec>());
        Assert.Equal(ids.Length, TireSupplierSpec.SupplierCount);
        for (int i = 0; i < ids.Length; i++)
        {
            ref readonly var s = ref TireSupplierSpec.Get(ids[i]);
            Assert.Equal(i, (int)s.Id);
            Assert.InRange(s.BrandAccentHex, 1u, 0xFFFFFFu);
            if (s.Id < Dunlop) continue;
            Assert.InRange(s.WearRateScale, 0.86f, 0.92f);
            Assert.InRange(s.WarmupRateScale, 0.88f, 0.94f);
            Assert.Equal(0.85f, s.CliffSharpnessScale);
        }
        ref readonly var neutral = ref TireSupplierSpec.Get(Generic);
        Assert.Equal((1f, 1f, 1f, 1f, 1f, 1f), (neutral.DryGripScale, neutral.WetGripScale, neutral.WarmupRateScale,
            neutral.ThermalWindowWidthScale, neutral.WearRateScale, neutral.CliffSharpnessScale));
        foreach (var basis in Catalog.Eras)
        {
            var era = basis.BakeToZeroAllocStruct();
            Assert.Equal((Generic, 1f, 0f, 1f), (era.TireSupplier, era.TireHeatGenerationScale,
                era.FrontRearThermalBias, era.TireCoolingDuctEfficiency));
            foreach (var preset in Enum.GetValues<SetupPresetKind>())
                Assert.Equal(0.5f, GarageSetupStruct.CreatePreset(era, preset).BrakeTireDuctOpening01);
        }
    }

    [Theory]
    [InlineData(0.7f, -0.9f, 0.1f, 0.80f, -0.35f, 0.82f)]
    [InlineData(2f, 0.9f, 1.9f, 1.22f, 0.35f, 1.18f)]
    [InlineData(float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1f, 0f, 1f)]
    public void InvalidInputsAreBoundedWhenBaking(float heat, float bias, float ducts, float h, float b, float d)
    {
        var profile = Profile(2025);
        profile.TireSupplier = (TireSupplierType)255;
        profile.TireHeatGenerationScale = heat;
        profile.FrontRearThermalBias = bias;
        profile.TireCoolingDuctEfficiency = ducts;
        var era = profile.BakeToZeroAllocStruct();
        Assert.Equal((Generic, h, b, d), (era.TireSupplier, era.TireHeatGenerationScale,
            era.FrontRearThermalBias, era.TireCoolingDuctEfficiency));
    }

    [Theory]
    [InlineData(1954, 3, Continental)]
    [InlineData(1960, 1, Dunlop)]
    [InlineData(1969, 2, Firestone)]
    [InlineData(1982, 10, Avon)]
    [InlineData(1988, 1, Goodyear)]
    [InlineData(1997, 2, Bridgestone)]
    [InlineData(2001, 2, Michelin)]
    [InlineData(2006, 1, Bridgestone)]
    [InlineData(2007, 2, Bridgestone)]
    [InlineData(2010, 1, Bridgestone)]
    [InlineData(2011, 1, Pirelli)]
    [InlineData(2026, 11, Pirelli)]
    public void AnnualSupplierSelection(int year, int team, TireSupplierType expected) =>
        Assert.Equal(expected, Profile(year, team).BakeToZeroAllocStruct().TireSupplier);

    [Fact]
    public void ChassisSignaturesAreRepeatableAndIndependentOfUpgrades()
    {
        for (int year = 1950; year <= 2026; year++)
        {
            var reference = Profile(year);
            Assert.Equal((1f, 0f, 1f), (reference.TireHeatGenerationScale, reference.FrontRearThermalBias,
                reference.TireCoolingDuctEfficiency));
            bool hot = false, cold = false;
            for (int team = 2; team <= SeasonProfiles.TeamCount(year); team++)
            {
                var a = Profile(year, team);
                var b = Profile(year, team, 1f).BakeToZeroAllocStruct();
                Assert.Equal((a.TireSupplier, a.TireHeatGenerationScale, a.FrontRearThermalBias, a.TireCoolingDuctEfficiency),
                    (b.TireSupplier, b.TireHeatGenerationScale, b.FrontRearThermalBias, b.TireCoolingDuctEfficiency));
                hot |= a.TireHeatGenerationScale > 1.06f;
                cold |= a.TireHeatGenerationScale < 0.94f;
            }
            Assert.True(hot && cold, $"Missing thermal contrast in {year}");
        }

        var car = Profile(2004);
        var hash = car.ComputePhysicsSha256();
        car.TireSupplier = Michelin;
        Assert.NotEqual(hash, car.ComputePhysicsSha256());
        car.TireSupplier = Bridgestone;
        car.FrontRearThermalBias = 0.15f;
        Assert.NotEqual(hash, car.ComputePhysicsSha256());
    }

    // Controlled rolling road. Hold load, speed and slip fixed while both temperatures,
    // tread condition and wear evolve freely, with no temperature reset between steps.
    private static WheelCornerStruct Roll(in EraBakedConfig era, float temp, float seconds = 0f,
        float water = 0f, float slip = 0.055f, float lateral = 0f, float wear = 0f, float duct = 0.5f,
        float ambient = 25f, float track = 36f, int corner = 0, int hz = 240)
    {
        var setup = GarageSetupStruct.CreateDefault(era);
        setup.Compound = era.YearStart == 2004 ? TireCompoundType.GroovedSoft : TireCompoundType.Medium;
        setup.BrakeTireDuctOpening01 = duct;
        ref readonly var spec = ref TireCompoundSpec.Get(setup.Compound);
        var car = VehiclePhysicsState.Create(0, 0, era, true, setup, AssistSettingsStruct.AccessibleMobile);
        var wheel = car.Wheels[corner];
        wheel.SurfaceTempC = wheel.CarcassTempC = temp;
        wheel.Wear01 = wear;
        wheel.IsGrounded = true;
        wheel.NormalLoadFzN = 4000f;
        wheel.BrakeTempC = 120f;
        wheel.LastGroundHit = new GroundHitStruct { FrictionMultiplier = 1f, RollingDragMultiplier = 1f, StandingWaterMm = water };
        int steps = System.Math.Max(1, (int)(seconds * hz));
        for (int i = 0; i < steps; i++)
        {
            wheel.OmegaRadS = 40f * (1f + slip) / 0.33f;
            ZeroAllocVehicleSolvers.SolvePacejkaThermalWheel(era, setup, spec, ref wheel,
                0.33f, 1.2f, lateral, 40f, 0f, 0f, ambient, track, 1f / hz);
        }
        return wheel;
    }

    [Fact]
    public void Same2004CarTradesWarmDryPaceForWetAndColdGrip()
    {
        var bridge = Profile(2004).BakeToZeroAllocStruct();
        var michelin = bridge;
        michelin.TireSupplier = Profile(2004, 2).TireSupplier;
        Assert.Equal((Bridgestone, Michelin), (bridge.TireSupplier, michelin.TireSupplier));
        var dryB = Roll(bridge, 98f, lateral: 4f);
        var dryM = Roll(michelin, 98f, lateral: 4f);
        Assert.True(MathF.Abs(dryM.FyN) > MathF.Abs(dryB.FyN) && dryM.FxN > dryB.FxN);
        Assert.True(dryM.Wear01 < dryB.Wear01);
        var wetB = Roll(bridge, 98f, water: 1.6f, lateral: 4f);
        var wetM = Roll(michelin, 98f, water: 1.6f, lateral: 4f);
        Assert.True(MathF.Abs(wetB.FyN) > MathF.Abs(wetM.FyN) && wetB.FxN > wetM.FxN);
        Assert.True(Roll(bridge, 25f).FxN > Roll(michelin, 25f).FxN);
        var b = Roll(bridge, 25f, 5f);
        var m = Roll(michelin, 25f, 5f);
        Assert.True(b.SurfaceTempC > m.SurfaceTempC && b.CarcassTempC > m.CarcassTempC);
        log.WriteLine($"2004 GroovedSoft | Bridgestone / Michelin | dry |Fy| {MathF.Abs(dryB.FyN):F1} / {MathF.Abs(dryM.FyN):F1} N | wet |Fy| {MathF.Abs(wetB.FyN):F1} / {MathF.Abs(wetM.FyN):F1} N | 5s surface {b.SurfaceTempC:F2} / {m.SurfaceTempC:F2} C");
    }

    [Fact]
    public void GoodyearHasWiderWindowAndLessCliffThanPirelli()
    {
        var goodyear = Profile(1988).BakeToZeroAllocStruct();
        var pirelli = Profile(2025).BakeToZeroAllocStruct();
        Assert.Equal((Goodyear, Pirelli), (goodyear.TireSupplier, pirelli.TireSupplier));
        // Same Medium compound. Divide by fresh force to remove differences in chassis grip.
        foreach (var t in new[] { 95f, 118f })
        {
            Assert.Equal(1f, Roll(goodyear, t).ThermalGripMult);
            Assert.True(Roll(pirelli, t).ThermalGripMult < 1f);
        }
        float oldFraction = Roll(goodyear, 100f, wear: 0.95f).FxN / Roll(goodyear, 100f).FxN;
        float newFraction = Roll(pirelli, 100f, wear: 0.95f).FxN / Roll(pirelli, 100f).FxN;
        Assert.True(newFraction < oldFraction - 0.04f);
        log.WriteLine($"Medium at 95% wear | Goodyear / Pirelli | remaining grip {oldFraction:P2} / {newFraction:P2}");
    }

    [Theory]
    [InlineData(120)]
    [InlineData(240)]
    public void ChassisHeatChangesColdGrainingAndHotBlistering(int hz)
    {
        var hot = Profile(2004).BakeToZeroAllocStruct();
        var cold = hot;
        hot.TireHeatGenerationScale = 1.18f;
        cold.TireHeatGenerationScale = 0.84f;
        var a = Roll(hot, 25f, 16f, slip: 0.085f, ambient: 12f, track: 16f, hz: hz);
        var b = Roll(cold, 25f, 16f, slip: 0.085f, ambient: 12f, track: 16f, hz: hz);
        log.WriteLine($"Cold road {hz} Hz | 1.18 / 0.84 | surface {a.SurfaceTempC:F2} / {b.SurfaceTempC:F2} C | carcass {a.CarcassTempC:F2} / {b.CarcassTempC:F2} C | graining {a.Graining01:F4} / {b.Graining01:F4}");
        Assert.True(a.SurfaceTempC > b.SurfaceTempC + 5f && a.CarcassTempC > b.CarcassTempC + 1f);
        Assert.True(b.Graining01 > a.Graining01 + 0.01f);

        a = Roll(hot, 98f, 90f, ambient: 36f, track: 55f, hz: hz);
        b = Roll(cold, 98f, 90f, ambient: 36f, track: 55f, hz: hz);
        log.WriteLine($"Hot road {hz} Hz | 1.18 / 0.84 | carcass {a.CarcassTempC:F2} / {b.CarcassTempC:F2} C | blistering {a.Blistering01:F4} / {b.Blistering01:F4} | wear {a.Wear01:F4} / {b.Wear01:F4}");
        Assert.True(a.CarcassTempC > TireCompoundSpec.Get(TireCompoundType.GroovedSoft).OptTempMaxC + 12f);
        Assert.True(a.Blistering01 > b.Blistering01 && a.Wear01 > b.Wear01);
    }

    [Theory]
    [InlineData(0.2f)]
    [InlineData(-0.2f)]
    public void ThermalBiasChangesBothWheelsOfEachAxle(float bias)
    {
        var era = Profile(2025).BakeToZeroAllocStruct();
        era.FrontRearThermalBias = bias;
        var fl = Roll(era, 60f, 5f, corner: 0);
        var fr = Roll(era, 60f, 5f, corner: 1);
        var rl = Roll(era, 60f, 5f, corner: 2);
        var rr = Roll(era, 60f, 5f, corner: 3);
        Assert.Equal((fl.SurfaceTempC, fl.CarcassTempC), (fr.SurfaceTempC, fr.CarcassTempC));
        Assert.Equal((rl.SurfaceTempC, rl.CarcassTempC), (rr.SurfaceTempC, rr.CarcassTempC));
        Assert.True((fl.SurfaceTempC - rl.SurfaceTempC) * bias > 0f);
        Assert.True((fl.CarcassTempC - rl.CarcassTempC) * bias > 0f);
    }

    [Fact]
    public void OpenDuctsCoolBothLayersAndAddDrag()
    {
        var era = Profile(2025).BakeToZeroAllocStruct();
        var closed = Roll(era, 110f, 10f, slip: 0f, duct: 0f);
        var open = Roll(era, 110f, 10f, slip: 0f, duct: 1f);
        Assert.True(open.SurfaceTempC < closed.SurfaceTempC && open.CarcassTempC < closed.CarcassTempC);
        var normal = Roll(era, 110f, 10f, slip: 0f);
        era.TireCoolingDuctEfficiency = 1.18f;
        var efficient = Roll(era, 110f, 10f, slip: 0f);
        Assert.True(efficient.SurfaceTempC < normal.SurfaceTempC && efficient.CarcassTempC < normal.CarcassTempC);

        float Drag(float opening)
        {
            var setup = GarageSetupStruct.CreateDefault(era);
            setup.BrakeTireDuctOpening01 = opening;
            ZeroAllocVehicleSolvers.SolveEraAerodynamics(era, setup, false, 60f, 0f, 0.05f, 0.06f,
                0f, 0f, 0f, 1f, 10000f, 99f, 0f, false, false, false, 0f, 25f, out var aero);
            return aero.DragForceN;
        }
        Assert.True(Drag(0f) < Drag(0.5f) && Drag(0.5f) < Drag(1f));
        Assert.Equal(Drag(0.5f), Drag(float.NaN));
        Assert.Equal(Drag(1f), Drag(2f));
    }

    [Theory]
    [InlineData(120)]
    [InlineData(240)]
    public void LoadedVehicleTicksAreDeterministicAndAllocateNothing(int hz)
    {
        var era = Profile(2004, 2).BakeToZeroAllocStruct();
        var setup = GarageSetupStruct.CreateDefault(era);
        setup.Compound = TireCompoundType.GroovedSoft;
        setup.BrakeTireDuctOpening01 = 0.75f;
        var car = VehiclePhysicsState.Create(0, 0, era, true, setup, AssistSettingsStruct.AccessibleMobile);
        var track = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.LightDrizzle);
        car.PlaceOnTrack(era, track, weather, 20f, 0f, 40f);
        var cmd = new DriverCommandStruct { Throttle01 = 0.55f };
        var rules = RaceRulesState.CreateGreen();
        const int ticks = 4096;
        var initial = car;
        var repeat = initial;
        for (int pass = 0; pass < 3; pass++)
        {
            car = initial;
            int count = pass == 0 ? 64 : ticks;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < count; i++)
                ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, era, cmd, ref track, ref weather,
                    rules, 99f, 0f, 1f / hz);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (pass == 0) continue;
            Assert.Equal(0L, allocated);
            Assert.True(car.Wheels[0].NormalLoadFzN > 0f && car.Wheels[0].SurfaceTempC != initial.Wheels[0].SurfaceTempC);
            if (pass == 1) repeat = car;
            else
            {
                Assert.Equal(repeat.ForwardSpeedMps, car.ForwardSpeedMps);
                for (int i = 0; i < 4; i++)
                {
                    Assert.Equal(repeat.Wheels[i].SurfaceTempC, car.Wheels[i].SurfaceTempC);
                    Assert.Equal(repeat.Wheels[i].CarcassTempC, car.Wheels[i].CarcassTempC);
                    Assert.Equal(repeat.Wheels[i].Wear01, car.Wheels[i].Wear01);
                }
                log.WriteLine($"Thermal chassis {hz} Hz | 2 x {ticks} full ticks | {allocated} B");
            }
        }
    }
}
