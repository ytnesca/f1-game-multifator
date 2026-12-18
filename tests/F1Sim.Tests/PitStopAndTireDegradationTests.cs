using System.Runtime.CompilerServices;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Contracts;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Xunit;

namespace F1Sim.Tests;

public sealed class PitStopAndTireDegradationTests
{
    private static readonly EraCatalog Catalog = EraCatalog.LoadFromFile(
        Path.Combine(Program.LocateDataDirectory(), "eras", "eras_1950_2026.json"));
    private static readonly EraBakedConfig Modern = Formula(2026);
    private readonly Xunit.Abstractions.ITestOutputHelper _log;

    public PitStopAndTireDegradationTests(Xunit.Abstractions.ITestOutputHelper log) => _log = log;

    private static EraBakedConfig Formula(int year) =>
        SeasonProfiles.Formula(Catalog.Eras.Single(e => year >= e.YearStart && year <= e.YearEnd), year)
            .BakeToZeroAllocStruct();

    private static TrackBakedLookup Track(string circuit = "brianza") =>
        TrackSplineCompiler.Compile1To1(TrackDefinitionDto.LoadFromFile(
            Path.Combine(Program.LocateDataDirectory(), "tracks", circuit + "_1_1.json")));

    private static VehiclePhysicsState AtEntry(in EraBakedConfig era, in TrackBakedLookup track, float side = 1f)
    {
        var car = VehiclePhysicsState.Create(0, 0, era, true, GarageSetupStruct.CreateDefault(era),
            AssistSettingsStruct.AccessibleMobile);
        track.EvaluateAtDistance(track.PitEntryM + 1f, out var pt);
        float lateral = (0.5f * pt.TrackWidthM + 0.5f) * (track.PitSide == TrackEdgeSide.Left ? -side : side);
        car.PlaceOnTrack(era, track, WeatherTrackLutState.Create(WeatherCondition.Dry),
            pt.DistanceM, lateral, track.PitSpeedLimitMps + 8f);
        car.CurrentLapTimeSec = 80f;
        return car;
    }

    private static void Tick(ref VehiclePhysicsState car, in EraBakedConfig era, ref TrackBakedLookup track,
        ref WeatherTrackLutState weather, int hz = 120, bool limiter = false)
    {
        var cmd = new DriverCommandStruct { PitLimiterActive = limiter, Throttle01 = 1f, SteerMinus1To1 = 0.5f };
        ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, era, cmd, ref track, ref weather,
            RaceRulesState.CreateGreen(), 99f, 0f, 1f / hz);
    }

    [Theory]
    [InlineData(1955, 22f, 30f)]
    [InlineData(1996, 7.5f, 10f)]
    [InlineData(2026, 2.1f, 2.8f)]
    public void StationaryTimesAndCrewErrorsAreSeeded(int year, float min, float max)
    {
        var era = Formula(year);
        var order = new PitStopOrderStruct { NextCompound = era.DefaultTireCompound };
        var repair = order;
        repair.RepairFrontWing = true;
        int delayed = 0;
        for (uint seed = 0; seed < 128; seed++)
        {
            var normal = PitStopExecutionSystem.ComputeRealisticPitStopDuration(era, order, 0f, seed);
            var wing = PitStopExecutionSystem.ComputeRealisticPitStopDuration(era, repair, 0f, seed);
            var forced = PitStopExecutionSystem.ComputeRealisticPitStopDuration(era, order, 1f, seed);
            var result = PitStopExecutionSystem.ComputeRealisticPitStopDuration(era, order, 0.5f, seed);
            Assert.InRange(normal.TotalStationaryTimeSec, min, max);
            Assert.False(normal.HadWheelGunDelay);
            Assert.Equal(0f, normal.HumanCrewErrorDelaySec);
            Assert.InRange(wing.TotalStationaryTimeSec - normal.TotalStationaryTimeSec, 5.5f, 7f);
            Assert.True(forced.HadWheelGunDelay && forced.HumanCrewErrorDelaySec > 0f);
            Assert.Equal(normal.TotalStationaryTimeSec + forced.HumanCrewErrorDelaySec, forced.TotalStationaryTimeSec);
            Assert.Equal(result, PitStopExecutionSystem.ComputeRealisticPitStopDuration(era, order, 0.5f, seed));
            if (result.HadWheelGunDelay) delayed++;
            if (seed == 42) _log.WriteLine($"Era {year}, seed 42, base {normal.TotalStationaryTimeSec:F3} s, wing {wing.TotalStationaryTimeSec:F3} s, delay {forced.HumanCrewErrorDelaySec:F3} s");
        }
        Assert.InRange(delayed, 1, 127);
    }

    [Theory]
    [InlineData("brianza", 120)]
    [InlineData("monte_carlo", 240)]
    [InlineData("interlagos", 120)]
    public void GuidedStopHoldsPositionServicesOnceAndRespectsExit(string circuit, int hz)
    {
        var track = Track(circuit);
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var car = AtEntry(Modern, track);
        var order = new PitStopOrderStruct
        {
            NextCompound = TireCompoundType.Hard, RepairFrontWing = true,
            FrontWingAngleDelta = 0.08f, RefuelTargetKg = 75f
        };
        car.Components.TirePunctureMask = 15;
        car.Components.ActiveFailureFlags = MechanicalFailureFlags.TirePuncture | MechanicalFailureFlags.HydraulicSteeringHeavy;
        car.Damage.FrontWingDetached = true;
        car.Damage.FrontWingLeftDamage01 = 0.95f;
        car.Damage.FrontWingRightDamage01 = 1f;
        car.Damage.SidepodRightDamage01 = 0.25f;
        car.CollisionDamage01 = 0.9f;
        for (int i = 0; i < 4; i++)
        {
            ref var w = ref car.Wheels[i];
            w.Wear01 = w.FlatSpot01 = w.Marbles01 = w.Graining01 = w.Blistering01 = 0.9f;
        }
        Assert.True(PitStopExecutionSystem.TryRequestStop(ref car, Modern, order, 1f, 42));
        Assert.False(PitStopExecutionSystem.TryRequestStop(ref car, Modern, order, 0f, 10));
        var expected = PitStopExecutionSystem.ComputeRealisticPitStopDuration(Modern, order, 1f, 42);
        int phases = 0, stationary = 0;
        Vec3 parked = default;
        for (int step = 0; step < 90 * hz; step++)
        {
            var prev = car.PitStop.Phase;
            Tick(ref car, Modern, ref track, ref weather, hz);
            var phase = car.PitStop.Phase;
            phases |= 1 << (int)phase;
            Assert.InRange(car.LinearVelocityWorld.Length, 0f, track.PitSpeedLimitMps + 0.001f);
            if (phase == PitStopPhase.Servicing)
            {
                if (prev != phase) parked = car.Position;
                Assert.Equal(parked, car.Position);
                Assert.Equal(Vec3.Zero, car.LinearVelocityWorld);
                Assert.True(car.PitStop.RemainingStationarySec > 0f);
                Assert.Equal(0, car.PitStop.PitStopsCompleted);
                Assert.Equal(0.9f, car.Wheels[0].Wear01);
                Assert.True(car.Damage.FrontWingDetached);
                stationary++;
            }
            if (phase == PitStopPhase.None) break;
        }
        Assert.Equal(31, phases);
        Assert.Equal(1, car.PitStop.PitStopsCompleted);
        Assert.Equal(expected, car.PitStop.LastResult);
        Assert.InRange(stationary / (float)hz - expected.TotalStationaryTimeSec, -0.00001f, 1f / hz);
        Assert.Equal(0f, car.PitStop.RemainingStationarySec);
        Assert.Equal(track.PitExitM, car.SplineDistanceM);
        Assert.Equal(2, car.CurrentLap);
        Assert.True(car.ForwardSpeedMps > 0f);
        Assert.Equal(TireCompoundType.Hard, car.Setup.Compound);
        Assert.Equal(0, car.Components.TirePunctureMask);
        Assert.False(car.Components.Has(MechanicalFailureFlags.TirePuncture));
        Assert.True(car.Components.Has(MechanicalFailureFlags.HydraulicSteeringHeavy));
        Assert.False(car.Damage.FrontWingDetached);
        Assert.Equal(0f, car.Damage.FrontWingLeftDamage01 + car.Damage.FrontWingRightDamage01);
        Assert.Equal(0.25f, car.Damage.SidepodRightDamage01);
        Assert.Equal(0.25f, car.CollisionDamage01);
        Assert.Equal(1.08f, car.Setup.FrontWingScale, 5);
        Assert.Equal(Modern.DefaultFuelLoadKg, car.Powertrain.FuelRemainingKg);
        for (int i = 0; i < 4; i++)
        {
            ref readonly var w = ref car.Wheels[i];
            Assert.Equal(0f, w.Wear01 + w.FlatSpot01 + w.Marbles01 + w.Graining01 + w.Blistering01);
            Assert.Equal(70f, w.CarcassTempC);
            Assert.Equal(70f, w.SurfaceTempC);
        }
        Tick(ref car, Modern, ref track, ref weather, hz, limiter: true);
        Assert.Equal(PitStopPhase.None, car.PitStop.Phase);
        Assert.True(car.SplineDistanceM > track.PitExitM);
    }

    [Theory]
    [InlineData(1955, false)]
    [InlineData(1993, false)]
    [InlineData(1994, true)]
    [InlineData(1996, true)]
    [InlineData(2008, true)]
    [InlineData(2009, true)]
    [InlineData(2010, false)]
    [InlineData(2026, false)]
    public void RefuelingFollowsSeasonAndNeverDrainsOrOverfills(int year, bool allowed)
    {
        var era = Formula(year);
        var track = Track();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        foreach (float target in new[] { 10f, 50f, 300f })
        {
            var car = AtEntry(era, track);
            car.Setup.FuelLoadKg = car.Powertrain.FuelRemainingKg = 22f;
            car.Damage.FrontWingLeftDamage01 = 0.6f;
            var order = new PitStopOrderStruct { NextCompound = era.DefaultTireCompound, RefuelTargetKg = target };
            Assert.True(PitStopExecutionSystem.TryRequestStop(ref car, era, order, 0f, 35));
            for (int i = 0; i < 120 * 65 && car.PitStop.PitStopsCompleted == 0; i++)
                Tick(ref car, era, ref track, ref weather);
            Assert.Equal(PitStopPhase.ExitingLane, car.PitStop.Phase);
            float expected = allowed ? System.Math.Clamp(target, 22f, era.MaxFuelTankKg) : 22f;
            Assert.Equal(expected, car.Powertrain.FuelRemainingKg);
            Assert.Equal(expected, car.Setup.FuelLoadKg);
            Assert.Equal(0.6f, car.Damage.FrontWingLeftDamage01);
            if (year == 1955) Assert.Equal(weather.AmbientTempC, car.Wheels[0].SurfaceTempC);
            if (year >= 1994) Assert.True(car.Wheels[0].SurfaceTempC > weather.AmbientTempC);
        }
    }

    [Fact]
    public void OrdersRespectBakedCompoundListsAndRejectInvalidInput()
    {
        var track = Track();
        foreach (var era in new[] { Formula(1955), Formula(2004), Modern, SeasonProfiles.GolfGti().BakeToZeroAllocStruct() })
        {
            var car = AtEntry(era, track);
            var order = new PitStopOrderStruct { NextCompound = (TireCompoundType)255 };
            Assert.False(PitStopExecutionSystem.TryRequestStop(ref car, era, order, 0f, 1));
            order.NextCompound = era.YearStart == 2026 ? TireCompoundType.StreetPerformance : TireCompoundType.Hard;
            Assert.False(PitStopExecutionSystem.TryRequestStop(ref car, era, order, 0f, 1));
            order.NextCompound = era.DefaultTireCompound;
            order.FrontWingAngleDelta = float.NaN;
            Assert.False(PitStopExecutionSystem.TryRequestStop(ref car, era, order, 0f, 1));
            Assert.False(car.PitStop.Requested);
            order.FrontWingAngleDelta = 0f;
            Assert.True(PitStopExecutionSystem.TryRequestStop(ref car, era, order, 0f, 1));
        }
    }

    [Fact]
    public void LimiterOnlyTriggersBeforeTheStallOnThePitSideOfAnActualLane()
    {
        var track = Track();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        foreach (float side in new[] { -1f, 0f })
        {
            var car = AtEntry(Modern, track, side);
            Tick(ref car, Modern, ref track, ref weather, limiter: true);
            Assert.Equal(PitStopPhase.None, car.PitStop.Phase);
        }
        var idle = AtEntry(Modern, track);
        Tick(ref idle, Modern, ref track, ref weather);
        Assert.Equal(PitStopPhase.None, idle.PitStop.Phase);
        var late = AtEntry(Modern, track);
        late.PlaceOnTrack(Modern, track, weather, track.PitExitM - 5f, 9f, 10f);
        Tick(ref late, Modern, ref track, ref weather, limiter: true);
        Assert.Equal(PitStopPhase.None, late.PitStop.Phase);
        track.IsFlatProvingGround = true;
        var flat = AtEntry(Modern, track);
        Tick(ref flat, Modern, ref track, ref weather, limiter: true);
        Assert.Equal(PitStopPhase.None, flat.PitStop.Phase);
    }

    [Fact]
    public void NonWrappingLaneDoesNotAwardLapsOrRepeatServiceAfterExit()
    {
        var track = Track();
        track.PitEntryM = 100f;
        track.PitExitM = 240f;
        var car = AtEntry(Modern, track);
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        for (int visit = 1; visit <= 2; visit++)
        {
            car.PlaceOnTrack(Modern, track, weather, 102f, 8f, 12f);
            var order = new PitStopOrderStruct { NextCompound = TireCompoundType.Medium, FrontWingAngleDelta = 0.05f };
            Assert.True(PitStopExecutionSystem.TryRequestStop(ref car, Modern, order, 0f, (uint)visit));
            for (int i = 0; i < 120 * 30; i++)
            {
                Tick(ref car, Modern, ref track, ref weather);
                if (car.PitStop.Phase == PitStopPhase.None) break;
            }
            Assert.Equal(track.PitExitM, car.SplineDistanceM);
            Assert.Equal(1, car.CurrentLap);
            Assert.Equal(visit, car.PitStop.PitStopsCompleted);
            Assert.Equal(1f + 0.05f * visit, car.Setup.FrontWingScale, 5);
        }
    }

    [Fact]
    public void WorldExecutesDefaultOrderThroughLimiterWithoutASecondStop()
    {
        var track = Track("monte_carlo");
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var cars = new[] { AtEntry(Modern, track) };
        var eras = new[] { Modern };
        var rules = RaceRulesState.CreateGreen();
        var replay = StaticReplayRingBuffer.Allocate(2);
        var commands = new[] { new DriverCommandStruct { Throttle01 = 1f, PitLimiterActive = true } };
        ref var car = ref cars[0];
        car.Damage.FrontWingDetached = true;
        car.Wheels[0].Wear01 = 1f;
        for (int i = 0; i < 120 * 80; i++)
        {
            ZeroAllocPhysicsWorld.StepWorld120HzZeroAlloc(cars, eras, commands, ref track, ref weather, ref rules,
                ref replay, HardwareBudgetTier.PcDesktopUltra_240HzAll20);
            if (car.PitStop.Phase == PitStopPhase.None) break;
            Assert.InRange(car.ForwardSpeedMps, 0f, track.PitSpeedLimitMps);
            if (car.PitStop.Phase == PitStopPhase.Servicing)
                Assert.Equal(Vec3.Zero, car.LinearVelocityWorld);
        }
        Assert.Equal(PitStopPhase.None, car.PitStop.Phase);
        Assert.Equal(1, car.PitStop.PitStopsCompleted);
        Assert.Equal(2, car.CurrentLap);
        Assert.Equal(Modern.DefaultTireCompound, car.Setup.Compound);
        Assert.False(car.Damage.FrontWingDetached);
        Assert.InRange(car.Wheels[0].Wear01, 0f, 0.001f);
        Assert.Equal(0f, car.CollisionDamage01);
        Assert.Equal(car.Position, car.CurrPose.Position);
    }

    [Fact]
    public void FullWearAfterCliffTriggersPunctureOnlyOnThatWheel()
    {
        var car = AtEntry(Modern, Track());
        var track = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        car.PlaceOnTrack(Modern, track, weather, 100f, 0f, 40f);
        car.Wheels[1].Wear01 = 0.999999f;
        car.Wheels[1].OmegaRadS *= 1.4f;
        Tick(ref car, Modern, ref track, ref weather);
        Assert.Equal(1f, car.Wheels[1].Wear01);
        Assert.Equal(2, car.Components.TirePunctureMask);
        Assert.True(car.Components.Has(MechanicalFailureFlags.TirePuncture));
    }

    [Theory]
    [InlineData(120)]
    [InlineData(240)]
    public void WholeStopIncludingOrderAndChangesAllocatesNothing(int hz)
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<PitStopRuntimeState>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<VehiclePhysicsState>());
        var track = Track("interlagos");
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var era = Formula(1996);
        var initial = AtEntry(era, track);
        initial.Damage.FrontWingDetached = true;
        initial.Wheels[3].Wear01 = 1f;
        var order = new PitStopOrderStruct
        {
            NextCompound = TireCompoundType.Medium, RefuelTargetKg = 98f, RepairFrontWing = true
        };
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var car = initial;
            int ticks = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool queued = PitStopExecutionSystem.TryRequestStop(ref car, era, order, 1f, 42);
            do
            {
                Tick(ref car, era, ref track, ref weather, hz);
                ticks++;
            }
            while (car.PitStop.Phase != PitStopPhase.None && ticks < 100 * hz);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(queued);
            Assert.Equal(1, car.PitStop.PitStopsCompleted);
            Assert.Equal(PitStopPhase.None, car.PitStop.Phase);
            Assert.Equal(98f, car.Powertrain.FuelRemainingKg);
            Assert.Equal(TireCompoundType.Medium, car.Setup.Compound);
            Assert.Equal(0f, car.Wheels[3].Wear01);
            Assert.False(car.Damage.FrontWingDetached);
            if (attempt == 1)
            {
                Assert.Equal(0L, allocated);
                _log.WriteLine($"Pit stop {hz} Hz, {ticks} ticks, {allocated} B");
            }
        }
    }

    private static WheelCornerStruct TireSample(float wear = 0f) => new()
    {
        IsGrounded = true, NormalLoadFzN = 4000f, Wear01 = wear,
        LastGroundHit = new GroundHitStruct { FrictionMultiplier = 1f, RollingDragMultiplier = 1f }
    };

    // A rolling road holds slip and both layer temperatures constant. Only damage and wear accumulate.
    private static void RollTire(ref WheelCornerStruct wheel, float surface = 100f, float carcass = 100f,
        float slip = 0.12f, int ticks = 1, int hz = 240)
    {
        const float speed = 40f;
        var setup = GarageSetupStruct.CreateDefault(Modern);
        setup.Compound = TireCompoundType.Medium;
        ref readonly var spec = ref TireCompoundSpec.Get(setup.Compound);
        for (int i = 0; i < ticks; i++)
        {
            wheel.SurfaceTempC = surface;
            wheel.CarcassTempC = carcass;
            wheel.OmegaRadS = speed * (1f + slip) / Modern.WheelRadiusFrontM;
            ZeroAllocVehicleSolvers.SolvePacejkaThermalWheel(Modern, setup, spec, ref wheel,
                Modern.WheelRadiusFrontM, Modern.WheelInertiaFrontKgM2, 0f, speed, 0f, 0f, 24f, 36f, 1f / hz);
        }
    }

    [Fact]
    public void GrainingNeedsColdLoadedSlipAndClearsOnGentleWarmLaps()
    {
        float threshold = TireCompoundSpec.Get(TireCompoundType.Medium).OptTempMinC - 8f;
        var tire = TireSample();
        RollTire(ref tire, surface: threshold, ticks: 240);
        RollTire(ref tire, surface: threshold - 14f, slip: 0f, ticks: 240);
        tire.NormalLoadFzN = 0f;
        RollTire(ref tire, surface: threshold - 14f, ticks: 240);
        Assert.Equal(0f, tire.Graining01);

        tire.NormalLoadFzN = 4000f;
        RollTire(ref tire, surface: threshold - 14f, ticks: 960);
        float grains = tire.Graining01;
        Assert.InRange(grains, 0.001f, 1f);
        var control = TireSample(tire.Wear01);
        RollTire(ref control);
        RollTire(ref tire);
        Assert.True(tire.FxN < control.FxN);
        Assert.Equal(grains, tire.Graining01);
        RollTire(ref tire, slip: 0f, ticks: 240);
        Assert.True(tire.Graining01 > 0f && tire.Graining01 < grains);
        RollTire(ref tire, slip: 0f, ticks: 240 * 30);
        Assert.Equal(0f, tire.Graining01);
        Assert.Equal(0f, tire.Blistering01);
    }

    [Fact]
    public void SustainedCarcassHeatLeavesPermanentBlistersAndAcceleratesWear()
    {
        float threshold = TireCompoundSpec.Get(TireCompoundType.Medium).OptTempMaxC + 12f;
        var tire = TireSample();
        RollTire(ref tire, surface: threshold + 16f, carcass: threshold - 1f, ticks: 240);
        Assert.Equal(0f, tire.Blistering01);
        RollTire(ref tire, carcass: threshold + 16f, ticks: 240 * 15);
        float blisters = tire.Blistering01;
        Assert.InRange(blisters, 0.01f, 1f);
        RollTire(ref tire, slip: 0f, ticks: 240 * 30);
        Assert.Equal(blisters, tire.Blistering01);

        var control = TireSample(tire.Wear01);
        RollTire(ref control, ticks: 480);
        RollTire(ref tire, ticks: 480);
        Assert.True(tire.FxN < control.FxN);
        Assert.True(tire.Wear01 > control.Wear01);
    }

    [Fact]
    public void GripLossMatchesSurfaceDamageAndSteepensBeyondTheCliff()
    {
        var fresh = TireSample();
        var grains = TireSample();
        var blisters = TireSample();
        grains.Graining01 = blisters.Blistering01 = 1f;
        RollTire(ref fresh);
        RollTire(ref grains);
        RollTire(ref blisters);
        Assert.True(fresh.FxN > 0f);
        Assert.Equal(0.88f, grains.FxN / fresh.FxN, 3);
        Assert.Equal(0.86f, blisters.FxN / fresh.FxN, 3);

        // Divide out the original quadratic loss to isolate the additional cliff.
        float ExtraGripScale(float wear)
        {
            var worn = TireSample(wear);
            RollTire(ref worn);
            return worn.FxN / (fresh.FxN * (1f - 0.28f * wear * wear));
        }
        Assert.Equal(1f, ExtraGripScale(0.78f), 4);
        float early = ExtraGripScale(0.82f);
        Assert.InRange(early, 0.8f, 0.999f);
        Assert.InRange(ExtraGripScale(0.95f), 0.5f, early - 0.1f);
    }

    [Theory]
    [InlineData(120)]
    [InlineData(240)]
    public void TireDegradationAllocatesZeroBytes(int hz)
    {
        var cold = TireSample(0.82f);
        var hot = cold;
        RollTire(ref cold, surface: 70f, ticks: 32, hz: hz);
        RollTire(ref hot, carcass: 146f, ticks: 32, hz: hz);
        long before = GC.GetAllocatedBytesForCurrentThread();
        RollTire(ref cold, surface: 70f, ticks: 4096, hz: hz);
        RollTire(ref hot, carcass: 146f, ticks: 4096, hz: hz);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
        _log.WriteLine($"Tire degradation {hz} Hz, 8192 wheel steps, {allocated} B");
        Assert.True(cold.Graining01 > 0f && hot.Blistering01 > 0f);
    }
}
