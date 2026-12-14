using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Xunit;

namespace F1Sim.Tests;

public sealed class SeasonProfileTests
{
    private static readonly EraCatalog Catalog = EraCatalog.LoadFromFile(
        Path.Combine(Program.LocateDataDirectory(), "eras", "eras_1950_2026.json"));

    private static EraPhysicsConfig Formula(int year, int team = 1, float research = 0f) =>
        SeasonProfiles.Formula(Catalog.Eras.Single(e => year >= e.YearStart && year <= e.YearEnd), year, team, research);

    [Fact]
    public void EveryAnnualProfileBakesWithoutChangingAnchorData()
    {
        var anchor = Catalog.Eras[7];
        float originalTorque = anchor.TorqueCurveRpmNm[0][1];
        for (int year = 1950; year <= 2026; ++year)
        {
            var spec = Formula(year).BakeToZeroAllocStruct();
            Assert.Equal(year, spec.YearStart);
            Assert.Equal(year, spec.YearEnd);
            Assert.InRange(spec.ForwardGearCount, 4, 8);
            Assert.False(spec.FrontWheelDrive);
            Assert.Equal(year == 2026, spec.Has2026ActiveAeroXZ);
            Assert.Equal(year >= 2011 && year <= 2025, spec.HasDrs);
            Assert.True(spec.TorqueCurveCount > 1 && spec.TorqueCurve[0].TorqueNm > 0);
        }
        Assert.Equal(originalTorque, anchor.TorqueCurveRpmNm[0][1]);
        Assert.NotEqual(Formula(2004).BaseClFront, Formula(2005).BaseClFront);
        Assert.Equal(8, Formula(2008).EngineCylinderCount);
        Assert.True(Formula(2022).PorpoisingSensitivity > Formula(2025).PorpoisingSensitivity);
        Assert.Throws<ArgumentOutOfRangeException>(() => Formula(2025, 11));
        Assert.True(Formula(2026, 11).Has2026ActiveAeroXZ);
    }

    [Fact]
    public void TeamAndPracticeScalePowerAndGripWhileRatiosFollowRules()
    {
        var p9 = Formula(2025, 9).BakeToZeroAllocStruct();
        var p10 = Formula(2025, 10).BakeToZeroAllocStruct();
        var upgraded = Formula(2025, 10, 1f).BakeToZeroAllocStruct();
        Assert.True(p10.TorqueCurve[1].TorqueNm < p9.TorqueCurve[1].TorqueNm);
        Assert.True(upgraded.TorqueCurve[1].TorqueNm > p9.TorqueCurve[1].TorqueNm);
        Assert.True(upgraded.EraMechanicalGripScale > p9.EraMechanicalGripScale);
        Assert.True(upgraded.BaseClRear > p9.BaseClRear);
        Assert.Equal(1f, GarageSetupStruct.CreatePreset(p10, SetupPresetKind.LowDrag_Brianza).FinalDriveScale);
        Assert.True(GarageSetupStruct.CreatePreset(Formula(2004).BakeToZeroAllocStruct(),
            SetupPresetKind.LowDrag_Brianza).FinalDriveScale < 1f);
    }

    [Fact]
    public void GeographicRainAndTrafficAffectWaterFilm()
    {
        var monaco = WeatherTrackLutState.Create(WeatherCondition.HeavyRain);
        var monza = monaco;
        monaco.ApplyCircuitClimate("monte_carlo_1_1");
        monza.ApplyCircuitClimate("brianza_1_1");
        float initial = monza.BaseStandingWaterMm;
        Assert.NotEqual(initial, monaco.BaseStandingWaterMm);
        for (int i = 0; i < 120; i++)
        {
            monza.StepEnvironmentZeroAlloc(1f / 120f);
            monza.RecordCarPassageOnRacingLineZeroAlloc(0.30f, 65f, 1f / 120f);
        }
        Assert.Equal(initial, monza.BaseStandingWaterMm, 3);
        monza.SampleSectorLut(0.30f, true, out _, out float wet);
        monza.SampleSectorLut(0.75f, true, out _, out float unswept);
        Assert.True(wet < unswept);
    }

    [Fact]
    public void GolfLaunchUsesFrontAxleAndRoadTyres()
    {
        var spec = SeasonProfiles.GolfGti().BakeToZeroAllocStruct();
        var setup = GarageSetupStruct.CreateDefault(spec);
        Assert.True(spec.FrontWheelDrive);
        Assert.Equal(1365, spec.DryMassKg + spec.DefaultFuelLoadKg);
        Assert.Equal(TireCompoundType.StreetPerformance, setup.Compound);
        Assert.Equal(TireCompoundType.StreetPerformance, GarageSetupStruct.CreatePreset(spec, SetupPresetKind.WetWeather_Safe).Compound);
        var car = VehiclePhysicsState.Create(1, 0, spec, true, setup, AssistSettingsStruct.AccessibleMobile);
        var flat = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var rules = RaceRulesState.CreateGreen();
        car.PlaceOnTrack(spec, flat, weather, 10f, 0f, 0f);
        float frontImpulse = 0, rearImpulse = 0;
        const float dt = ZeroAllocPhysicsWorld.SubStep240Dt;
        for (int step = 0; step < 1200; step++)
        {
            var command = new DriverCommandStruct { Throttle01 = MathF.Min(1f, step / 240f) };
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, spec, command, ref flat, ref weather,
                rules, 99f, 0f, dt);
            frontImpulse += (car.Wheels[0].FxN + car.Wheels[1].FxN) * dt;
            rearImpulse += (car.Wheels[2].FxN + car.Wheels[3].FxN) * dt;
        }
        Assert.True(frontImpulse > 5000 && rearImpulse < frontImpulse * 0.05f,
            $"Impulse front {frontImpulse}, rear {rearImpulse}, speed {car.SpeedKph}");
        Assert.InRange(car.SpeedKph, 25f, 130f);
        Assert.Equal(0, car.LastAero.TotalDownforceN);
    }

    [Fact]
    public void MonteCarloWingAngleChangesLapEnvelope()
    {
        var circuit = TrackSplineCompiler.Compile1To1(TrackDefinitionDto.LoadFromFile(
            Path.Combine(Program.LocateDataDirectory(), "tracks", "monte_carlo_1_1.json")), 1.25f);
        var era = Formula(2025).BakeToZeroAllocStruct();
        // Flying-lap estimate from measured lift/drag, sampled curvature and acceleration bounds.
        float Estimate(float wing)
        {
            var setup = GarageSetupStruct.CreateDefault(era);
            setup.RearWingScale = setup.FrontWingScale = wing;
            ZeroAllocVehicleSolvers.SolveEraAerodynamics(era, setup, false, 50f, 0f,
                setup.RideHeightFrontM, setup.RideHeightRearM, 0, 0, 0, 1f, 10000, 99f, 0, false, false, true, 14, 22, out var aero);
            float mass = era.DryMassKg + setup.FuelLoadKg;
            float mu = era.EraMechanicalGripScale * TireCompoundSpec.Get(setup.Compound).BaseMuLat;
            float drag = aero.DragForceN / 2500f;
            float top = MathF.Cbrt(560000f / drag);
            float[] speed = new float[circuit.Samples.Length];
            for (int i = 0; i < speed.Length; ++i)
            {
                float k = MathF.Abs(circuit.Samples[i].SignedCurvatureInvM);
                float effective = MathF.Max(0.0001f, k - mu * aero.TotalDownforceN / (2500f * mass));
                speed[i] = MathF.Min(top, MathF.Sqrt(9.80665f * mu / effective));
            }
            float ds = circuit.SampleStepMeters;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = speed.Length - 1; i >= 0; i--)
                {
                    float next = speed[(i + 1) % speed.Length];
                    speed[i] = MathF.Min(speed[i], MathF.Sqrt(next * next + 2 * ds * 24));
                }
                for (int i = 0; i < speed.Length; i++)
                {
                    float prev = speed[(i + speed.Length - 1) % speed.Length];
                    float accel = MathF.Min(11f, (560000f / prev - drag * prev * prev) / mass);
                    speed[i] = MathF.Min(speed[i], MathF.Sqrt(prev * prev + 2 * ds * accel));
                }
            }
            return speed.Sum(v => ds / v);
        }
        float low = Estimate(0.7f);
        float high = Estimate(1.35f);
        Assert.True(low > high + 0.5f, $"Wing low: {low}s, high: {high}s");
    }
}
