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

    [Theory]
    [InlineData("losail", 33f)]
    [InlineData("yas_marina_1_1", 34.5f)]
    public void DesertProfileClearsRainAndStandingWater(string circuit, float dryTemp)
    {
        var state = WeatherTrackLutState.Create(WeatherCondition.HeavyRain);
        state.ApplyCircuitClimate(circuit);
        Assert.Equal(WeatherCondition.Dry, state.Condition);
        Assert.Equal(dryTemp, state.TrackTempC);
        Assert.Equal(0f, state.RainIntensityMmPerMin);
        Assert.Equal(0f, state.BaseStandingWaterMm);
        for (int tick = 0; tick < 120; tick++)
            state.StepEnvironmentZeroAlloc(1f / 120f);
        state.SampleSectorLut(0.5f, false, out _, out float depth);
        Assert.Equal(0f, depth);
    }

    [Theory]
    [InlineData("interlagos_1_1", 765f)]
    [InlineData("baku", -28f)]
    [InlineData("vegas", 610f)]
    [InlineData("phoenix", 331f)]
    [InlineData("miami", 2f)]
    [InlineData("albert_park", 10f)]
    [InlineData("zandvoort", 3f)]
    [InlineData("madring", 655f)]
    [InlineData("spa", 415f)]
    [InlineData("silverstone", 153f)]
    [InlineData("rodriguez", 2240f)]
    public void GeographicProfilesAcceptSignedAltitudeAndRain(string circuit, float altitude)
    {
        var state = WeatherTrackLutState.Create(WeatherCondition.HeavyRain, altitudeM: 0f);
        state.ApplyCircuitClimate(circuit);
        Assert.Equal(altitude, state.AltitudeMeters);
        Assert.True(state.RainIntensityMmPerMin > 0f);
        float equilibrium = state.BaseStandingWaterMm;
        Assert.True(float.IsFinite(equilibrium) && equilibrium > 0f);
        state.BaseStandingWaterMm = 0f;
        state.StepEnvironmentZeroAlloc(1f);
        Assert.Equal(state.RainIntensityMmPerMin / 60f, state.BaseStandingWaterMm, 6);
        Assert.True(state.BaseStandingWaterMm < equilibrium);
    }

    [Theory]
    [InlineData("vegas", 15.5f, 19.5f, 0.26f, 8f, 0.011f)]
    [InlineData("phoenix", 27f, 42f, 0.24f, 9f, 0.011f)]
    [InlineData("baku", 24f, 37f, 0.50f, 14f, 0.010f)]
    public void OfflineClimateMatchesDirectRainAndDrying(string circuit, float ambient, float dryTrack,
        float humidity, float peakRain, float drainage)
    {
        var offline = WeatherTrackLutState.Create(WeatherCondition.HeavyRain);
        offline.ApplyCircuitClimate(circuit);
        Assert.Equal(ambient, offline.AmbientTempC);
        Assert.Equal(WeatherCondition.HeavyRain, offline.Condition);
        Assert.Equal(peakRain / 60f, offline.RainIntensityMmPerMin, 6);
        Assert.Equal(peakRain / (3600f * drainage), offline.BaseStandingWaterMm, 6);

        // Check humidity through evaporation, starting from the same water depth after rain.
        float initialWater = offline.BaseStandingWaterMm;
        offline.Condition = WeatherCondition.Dry;
        offline.ApplyCircuitClimate(circuit);
        Assert.Equal(dryTrack, offline.TrackTempC);
        var direct = WeatherTrackLutState.Create(WeatherCondition.Dry);
        direct.ApplyClimateParameters(ambient, dryTrack, offline.AltitudeMeters, humidity, peakRain, drainage, false);
        offline.BaseStandingWaterMm = direct.BaseStandingWaterMm = initialWater;
        for (int second = 0; second < 60; ++second)
        {
            offline.StepEnvironmentZeroAlloc(1f);
            direct.StepEnvironmentZeroAlloc(1f);
        }
        Assert.True(offline.BaseStandingWaterMm < initialWater);
        Assert.Equal(direct.BaseStandingWaterMm, offline.BaseStandingWaterMm, 6);
    }

    [Fact]
    public void ClimateUsesDryTemperatureDrizzleScalingAndMinimumDrainage()
    {
        var state = WeatherTrackLutState.Create(WeatherCondition.Dry);
        state.ApplyCircuitClimate("interlagos");
        Assert.Equal(39f, state.TrackTempC);
        Assert.Equal(0f, state.BaseStandingWaterMm);
        state.Condition = WeatherCondition.LightDrizzle;
        state.ApplyClimateParameters(20f, 30f, -28f, 0.5f, 60f, 0f, false);
        Assert.Equal(22f, state.TrackTempC);
        Assert.Equal(0.35f, state.RainIntensityMmPerMin, 5);
        Assert.Equal(0.35f / 0.06f, state.BaseStandingWaterMm, 5);
        state.StepEnvironmentZeroAlloc(1f);
        Assert.True(float.IsFinite(state.BaseStandingWaterMm));
        state.ApplyCircuitClimate("unknown_1_1");
        Assert.Equal(-28f, state.AltitudeMeters);
        state.ApplyClimateParameters(26f, 41f, 4f, 0.5f, 100f, 0f, true);
        Assert.Equal(WeatherCondition.Dry, state.Condition);
        Assert.Equal(41f, state.TrackTempC);
        Assert.Equal(0f, state.BaseStandingWaterMm);
        Assert.Equal(0f, state.RainIntensityMmPerMin);
    }

    [Fact]
    public void ClimateParametersAndWarmedCircuitLookupsAllocateZeroBytes()
    {
        var state = WeatherTrackLutState.Create(WeatherCondition.HeavyRain);
        state.ApplyCircuitClimate("interlagos_1_1");
        state.ApplyClimateParameters(25f, 38f, 765f, 0.7f, 78f, 0.0085f, true);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4096; ++i)
        {
            state.Condition = WeatherCondition.HeavyRain;
            state.ApplyClimateParameters(25f, 38f, 765f, 0.7f, 78f, 0.0085f, (i & 1) == 0);
            state.StepEnvironmentZeroAlloc(1f / 120f);
        }
        long afterParameters = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4096; ++i)
            state.ApplyCircuitClimate((i & 1) == 0 ? "brianza_1_1" : "interlagos_1_1");
        long afterLookups = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, afterParameters - start);
        Assert.Equal(0L, afterLookups - afterParameters);
        Assert.Equal(765f, state.AltitudeMeters);
        Assert.Equal(1.3f, state.RainIntensityMmPerMin, 5);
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
