using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Xunit;

namespace F1Sim.Tests;

public sealed class DamageThermalAndFailuresTests
{
    private static readonly EraCatalog Catalog = EraCatalog.LoadFromFile(
        Path.Combine(Program.LocateDataDirectory(), "eras", "eras_1950_2026.json"));
    private static readonly EraBakedConfig Modern = Formula(2026);

    private readonly Xunit.Abstractions.ITestOutputHelper _log;
    public DamageThermalAndFailuresTests(Xunit.Abstractions.ITestOutputHelper log) => _log = log;

    private static EraBakedConfig Formula(int year) =>
        SeasonProfiles.Formula(Catalog.Eras.Single(e => year >= e.YearStart && year <= e.YearEnd), year)
            .BakeToZeroAllocStruct();

    private static VehiclePhysicsState Car(in EraBakedConfig era, float speed = 60f, int id = 0)
    {
        var car = VehiclePhysicsState.Create(id, 0, era, true,
            GarageSetupStruct.CreateDefault(era), AssistSettingsStruct.ProAuthentic);
        car.PlaceOnTrack(era, TrackBakedLookup.CreateFlatProvingGround(),
            WeatherTrackLutState.Create(WeatherCondition.Dry), 100f, 0f, speed);
        return car;
    }

    private static TrackBakedLookup CollisionTrack(string circuit = "brianza") =>
        TrackSplineCompiler.Compile1To1(TrackDefinitionDto.LoadFromFile(
            Path.Combine(Program.LocateDataDirectory(), "tracks", circuit + "_1_1.json")));

    private static VehiclePhysicsState CollisionWallCar(in EraBakedConfig era, in TrackBakedLookup track,
        float speed, bool rear = false)
    {
        track.EvaluateAtDistance(200f, out var pt);
        float nose = (1f - era.FrontWeightDistribution) * era.WheelbaseM + (era.FrontWheelDrive ? 0.88f : 0.78f);
        float reach = rear ? era.FrontWeightDistribution * era.WheelbaseM + 0.465f : nose;
        // Nose into the right wall, or tail into the left wall, 8 cm beyond first contact.
        float wall = rear ? -pt.BarrierOffsetLeftM : pt.BarrierOffsetRightM;
        var car = Car(era, speed);
        car.PlaceOnTrack(era, track, WeatherTrackLutState.Create(WeatherCondition.Dry),
            pt.DistanceM, wall - MathF.CopySign(reach - 0.08f, wall), speed);
        car.Orientation = Quat.FromAxisAngle(Vec3.Up, MathF.Atan2(pt.RightVec.X, pt.RightVec.Z));
        car.LinearVelocityWorld = pt.RightVec * (rear ? -speed : speed);
        return car;
    }

    // Compare at identical speed, attitude, wheel loads and driver input after the impact.
    private static VehiclePhysicsState CollisionProbe(in VehiclePhysicsState impacted, bool lowDrag = false)
    {
        var flat = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var car = Car(Modern);
        car.Damage = impacted.Damage;
        car.Components = impacted.Components;
        var input = new DriverCommandStruct { Throttle01 = 1f, AeroLowDragRequested = lowDrag };
        ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, Modern, input, ref flat, ref weather,
            RaceRulesState.CreateGreen(), 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
        return car;
    }

    [Theory]
    [InlineData("brianza")]
    [InlineData("monte_carlo")]
    public void NoseImpactBouncesInsideBarrierAndReducesFrontLoad(string circuit)
    {
        var track = CollisionTrack(circuit);
        track.EvaluateAtDistance(200f, out var pt);
        var grid = new[] { CollisionWallCar(Modern, track, 15f) };
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var rules = RaceRulesState.CreateGreen();
        var replay = StaticReplayRingBuffer.Allocate(2);
        ZeroAllocPhysicsWorld.StepWorld120HzZeroAlloc(grid, new[] { Modern }, new DriverCommandStruct[1],
            ref track, ref weather, ref rules, ref replay, HardwareBudgetTier.PcDesktopUltra_240HzAll20);

        ref var car = ref grid[0];
        Assert.True(car.Damage.FrontWingDetached);
        Assert.True(car.Damage.FrontWingLeftDamage01 + car.Damage.FrontWingRightDamage01 > 0f);
        Assert.Equal(0f, car.Damage.RearWingDamage01);
        Assert.True(car.Damage.LastImpactImpulseNs > 0f && car.Damage.DebrisBurstCounter > 0);
        Assert.True(Vec3.Dot(car.LinearVelocityWorld, pt.RightVec) < 0f);
        float nose = (1f - Modern.FrontWeightDistribution) * Modern.WheelbaseM + 0.78f;
        Vec3 tip = car.CurrPose.Position + car.CurrPose.Orientation.Rotate(Vec3.Forward) * nose;
        Assert.True(Vec3.Dot(tip - pt.CenterPos, pt.RightVec) <= pt.BarrierOffsetRightM + 0.005f);

        var damaged = CollisionProbe(car);
        var clean = CollisionProbe(Car(Modern));
        Assert.True(damaged.LastAero.FrontDownforceN < clean.LastAero.FrontDownforceN);
        Assert.True(damaged.LastAero.DragForceN > clean.LastAero.DragForceN);
    }

    [Fact]
    public void TailImpactDamagesDiffuserAndTransmissionAndBlocksModeX()
    {
        var track = CollisionTrack();
        var grid = new[] { CollisionWallCar(Modern, track, 16f, rear: true) };
        Assert.Equal(1, VehicleContacts.ResolveTrackBarriers(grid, new[] { Modern }, track));
        ref var car = ref grid[0];
        Assert.True(car.Damage.RearWingDamage01 > 0.45f);
        Assert.True(car.Damage.FloorDiffuserDamage01 > 0f);
        Assert.True(car.Components.GearboxWear01 > 0f);
        Assert.Equal(0f, car.Damage.FrontWingLeftDamage01 + car.Damage.FrontWingRightDamage01);
        var damaged = CollisionProbe(car, lowDrag: true);
        var clean = CollisionProbe(Car(Modern), lowDrag: true);
        Assert.Equal(ActiveAero2026Mode.ModeX_StraightLowDrag, clean.LastAero.Mode2026);
        Assert.Equal(ActiveAero2026Mode.ModeZ_CornerHighDownforce, damaged.LastAero.Mode2026);
        Assert.True(damaged.LastAero.GroundEffectMultiplier < clean.LastAero.GroundEffectMultiplier);
    }

    [Fact]
    public void SideImpactUsesLocalCoordinatesPreservesMomentumAndPullsSteering()
    {
        var grid = new[] { Car(Modern), Car(Modern, id: 1) };
        ref var a = ref grid[0];
        ref var b = ref grid[1];
        // Across the world Z axis, the contact is on A's right and B's left.
        a.Orientation = b.Orientation = Quat.FromAxisAngle(Vec3.Up, MathF.PI / 2f);
        float width = MathF.Max(Modern.FrontTrackM + 0.31f, Modern.RearTrackM + 0.39f);
        b.Position = a.Position - Vec3.Forward * (width - 0.03f);
        b.LinearVelocityWorld = Vec3.Right * 42f;
        a.LinearVelocityWorld = b.LinearVelocityWorld - Vec3.Forward * 9f;
        b.Powertrain.FuelRemainingKg = 5f;
        float massA = Modern.DryMassKg + a.Powertrain.FuelRemainingKg;
        float massB = Modern.DryMassKg + b.Powertrain.FuelRemainingKg;
        Vec3 momentum = a.LinearVelocityWorld * massA + b.LinearVelocityWorld * massB;
        Assert.Equal(1, VehicleContacts.ResolveGrid(grid, new[] { Modern }));
        Assert.InRange((momentum - a.LinearVelocityWorld * massA - b.LinearVelocityWorld * massB).Length, 0f, 0.02f);
        Assert.True(a.Damage.SidepodRightDamage01 > 0f && b.Damage.SidepodLeftDamage01 > 0f);
        Assert.Equal(0f, a.Damage.SidepodLeftDamage01 + b.Damage.SidepodRightDamage01);
        Assert.True(a.Damage.SuspensionDamage01[1] + a.Damage.SuspensionDamage01[3] > 0f);
        Assert.True(b.Damage.SuspensionDamage01[0] + b.Damage.SuspensionDamage01[2] > 0f);
        Assert.Equal(0f, a.Damage.SuspensionDamage01[0] + a.Damage.SuspensionDamage01[2]);
        Assert.Equal(0f, b.Damage.SuspensionDamage01[1] + b.Damage.SuspensionDamage01[3]);
        var right = CollisionProbe(a);
        var left = CollisionProbe(b);
        Assert.True(right.SteerWheelAngleRad > 0f && left.SteerWheelAngleRad < 0f);
        Assert.True(right.Powertrain.CoolingEfficiency01 < CollisionProbe(Car(Modern)).Powertrain.CoolingEfficiency01);
    }

    [Fact]
    public void ExtremeSideImpactRetiresTheCarImmediately()
    {
        var track = CollisionTrack();
        track.EvaluateAtDistance(200f, out var pt);
        var grid = new[] { Car(Modern) };
        ref var car = ref grid[0];
        car.PlaceOnTrack(Modern, track, WeatherTrackLutState.Create(WeatherCondition.Dry),
            pt.DistanceM, pt.BarrierOffsetRightM - 0.65f, 30f);
        car.LinearVelocityWorld += pt.RightVec * 80f;
        car.Powertrain.IcePowerKw = 280f;
        car.Powertrain.ElectricPowerKw = 120f;
        Assert.Equal(1, VehicleContacts.ResolveTrackBarriers(grid, new[] { Modern }, track));
        Assert.True(car.IsRetiredDnf && car.Damage.IsTerminalFailure);
        Assert.NotEqual(0, car.Damage.WheelDetachedMask & 0b1010);
        Assert.Equal(1f, car.FailureSeverity01);
        Assert.Equal(0f, car.Powertrain.IcePowerKw);
        Assert.Equal(0f, car.Powertrain.ElectricPowerKw);
    }

    [Fact]
    public void DamageModesChangeBreakageButPreserveImpulseAndProvingGroundHasNoWalls()
    {
        var track = CollisionTrack();
        var initial = CollisionWallCar(Modern, track, 9f);
        Assert.Equal(DamageSimulationMode.Simulation, initial.DamageMode);
        Assert.Equal(1f, initial.Damage.ChassisIntegrity01);
        var grid = new[] { initial, initial, initial };
        grid[0].DamageMode = DamageSimulationMode.Off;
        grid[1].DamageMode = DamageSimulationMode.Reduced;
        var catalog = new[] { Modern };
        Assert.Equal(0, VehicleContacts.ResolveTrackBarriers(grid, catalog, TrackBakedLookup.CreateFlatProvingGround()));
        Assert.Equal(initial.Position, grid[2].Position);
        Assert.Equal(3, VehicleContacts.ResolveTrackBarriers(grid, catalog, track));
        Assert.Equal(0f, grid[0].CollisionDamage01);
        Assert.Equal(0f, grid[0].Damage.FrontWingLeftDamage01 + grid[0].Damage.FrontWingRightDamage01);
        Assert.True(grid[1].CollisionDamage01 > 0f && grid[1].CollisionDamage01 < grid[2].CollisionDamage01);
        Assert.Equal(grid[0].LinearVelocityWorld, grid[1].LinearVelocityWorld);
        Assert.Equal(grid[1].LinearVelocityWorld, grid[2].LinearVelocityWorld);

        ref var car = ref grid[2];
        Assert.InRange(car.Damage.FrontWingDamage01, 0.01f, 0.99f);
        Assert.False(car.Damage.FrontWingDetached);
        for (int hit = 0; hit < 2; hit++)
        {
            car.Position = initial.Position;
            car.LinearVelocityWorld = initial.LinearVelocityWorld;
            car.AngularVelocityBody = Vec3.Zero;
            Assert.Equal(1, VehicleContacts.ResolveTrackBarriers(grid.AsSpan(2), catalog, track));
            Assert.True(car.Damage.FrontWingDetached);
            Assert.Equal(1, car.Damage.DebrisBurstCounter);
        }
    }

    private static void Step(ref VehiclePhysicsState car, in EraBakedConfig era, DriverCommandStruct command)
    {
        var flat = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, era, command, ref flat, ref weather,
            RaceRulesState.CreateGreen(), 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
    }

    // Fixed-speed rolling road. Hold chassis and wheel RPM constant so drag, gear
    // changes and wheelspin cannot masquerade as differences in engine power.
    private static void RunAtLoad(ref VehiclePhysicsState car, int seconds, float gap, float alignment,
        float speed = 60f, float altitude = 0f, int hz = 120)
    {
        var fixture = Car(Modern, speed);
        var flat = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry, altitudeM: altitude);
        var rules = RaceRulesState.CreateGreen();
        var command = new DriverCommandStruct { Throttle01 = 1f };
        for (int i = 0; i < hz * seconds; i++)
        {
            car.Wheels = fixture.Wheels;
            car.Position = fixture.Position;
            car.Orientation = fixture.Orientation;
            car.LinearVelocityWorld = fixture.LinearVelocityWorld;
            car.AngularVelocityBody = default;
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, Modern, command, ref flat, ref weather,
                rules, gap, alignment, 1f / hz);
        }
    }

    [Theory]
    [InlineData(120)]
    [InlineData(240)]
    public void FollowingHeatsEngineReducesPowerAndCleanAirRestoresIt(int hz)
    {
        var clean = Car(Modern);
        var following = clean;
        RunAtLoad(ref clean, 120, 99f, 0f, hz: hz);
        RunAtLoad(ref following, 120, 0.45f, 0.95f, hz: hz);
        var cold = clean.Powertrain;
        var hot = following.Powertrain;
        _log.WriteLine($"Clean {cold.CoolantTempC:F2}/{cold.OilTempC:F2} C, {cold.IcePowerKw:F2} kW. " +
            $"Wake {hot.CoolantTempC:F2}/{hot.OilTempC:F2} C, {hot.IcePowerKw:F2} kW.");
        Assert.InRange(cold.CoolantTempC, 90f, 106f);
        Assert.InRange(cold.OilTempC, 105f, 122f);
        Assert.Equal(1f, cold.ThermalPowerScale01);
        Assert.InRange(hot.IntakeAirTempC - cold.IntakeAirTempC, 9f, 18f);
        Assert.InRange(hot.CoolingEfficiency01 / cold.CoolingEfficiency01, 0.62f, 0.85f);
        Assert.True(hot.CoolantTempC > 114f && hot.OilTempC > 130f);
        Assert.True(hot.ErsTempC > cold.ErsTempC);
        Assert.InRange(hot.ThermalPowerScale01, 0.68f, 0.99f);
        Assert.True(hot.IcePowerKw > 0f && hot.IcePowerKw < 0.95f * cold.IcePowerKw);
        Assert.True(following.Components.Has(MechanicalFailureFlags.IceOverheatingDerate));
        Assert.True(following.Components.IceWear01 > clean.Components.IceWear01);
        Assert.True(following.Components.TurboWear01 > clean.Components.TurboWear01);
        Assert.True(following.Components.MguKWear01 > clean.Components.MguKWear01);
        float worn = following.Components.IceWear01;
        RunAtLoad(ref following, 120, 0.45f, 0.10f, hz: hz);
        var recovered = following.Powertrain;
        _log.WriteLine($"Recovery {recovered.CoolantTempC:F2}/{recovered.OilTempC:F2} C, {recovered.IcePowerKw:F2} kW.");
        Assert.Equal(0f, recovered.DirtyAirHeatFactor01);
        Assert.Equal(1f, recovered.ThermalPowerScale01);
        Assert.InRange(recovered.IcePowerKw, 0.99f * cold.IcePowerKw, 1.01f * cold.IcePowerKw);
        Assert.False(following.Components.Has(MechanicalFailureFlags.IceOverheatingDerate));
        Assert.True(following.Components.IceWear01 >= worn);
    }

    [Fact]
    public void AltitudeLowSpeedAndRadiatorDamageLimitHeatRejection()
    {
        var baseline = Car(Modern);
        var mountain = baseline;
        var slow = Car(Modern, 8f);
        var torn = baseline;
        torn.Damage.SidepodRightDamage01 = 1f;
        RunAtLoad(ref baseline, 100, 1.8f, 1f);
        RunAtLoad(ref mountain, 100, 1.8f, 1f, altitude: 2250f);
        RunAtLoad(ref slow, 100, 1.8f, 1f, speed: 8f);
        RunAtLoad(ref torn, 100, 1.8f, 1f);
        Assert.Equal(0f, baseline.Powertrain.DirtyAirHeatFactor01);
        Assert.True(mountain.Powertrain.CoolingEfficiency01 < baseline.Powertrain.CoolingEfficiency01);
        Assert.True(mountain.Powertrain.CoolantTempC > baseline.Powertrain.CoolantTempC);
        Assert.InRange(torn.Powertrain.CoolingEfficiency01 / baseline.Powertrain.CoolingEfficiency01, 0.449f, 0.451f);
        Assert.True(torn.Powertrain.CoolantTempC > 114f && torn.Powertrain.OilTempC > 130f);
        Assert.True(slow.Powertrain.CoolantTempC > 114f && slow.Powertrain.OilTempC > 130f);
    }

    [Fact]
    public void ComponentFaultsRequireTheHardwareInEverySeasonAndGolf()
    {
        var cmd = new DriverCommandStruct { Throttle01 = 1f, OvertakeOrKersHeld = true };
        var profiles = Enumerable.Range(1950, 77).Select(Formula)
            .Append(SeasonProfiles.GolfGti().BakeToZeroAllocStruct());
        foreach (var era in profiles)
        {
            var car = Car(era, 35f);
            car.Components.MguKWear01 = car.Components.TurboWear01 = car.Components.HydraulicsWear01 = 1f;
            Step(ref car, era, cmd);
            Assert.Equal(era.HasErsHybrid || era.Has2026Hybrid5050 || era.HasKers,
                car.Components.Has(MechanicalFailureFlags.ErsMguKOffline));
            Assert.Equal(era.IsTurbocharged, car.Components.Has(MechanicalFailureFlags.TurboLagOrWasteGateFault));
            Assert.Equal(era.HasDrs || era.Has2026ActiveAeroXZ,
                car.Components.Has(MechanicalFailureFlags.DrsOrActiveAeroStuck));
            Assert.Equal(0f, car.Powertrain.ElectricPowerKw);
            if (era.IsTurbocharged)
            {
                Assert.True(car.Powertrain.CurrentBoostBar < era.DefaultBoostBar);
                Assert.True(car.Powertrain.CurrentBoostBar <= era.MinBoostBar);
            }
            if (!era.HasMguH) Assert.Equal(0f, car.Components.MguHWear01);
        }

        var historical = Formula(1955);
        var old = Car(historical);
        var modern = Car(Modern);
        Step(ref old, historical, cmd);
        Step(ref modern, Modern, cmd);
        Assert.True(old.Components.IceWear01 > modern.Components.IceWear01);
        Assert.Equal(0f, old.Components.TurboWear01 + old.Components.MguKWear01 + old.Components.BatteryWear01);
    }

    [Fact]
    public void FixedBoostMguHFaultActuallyLosesManifoldPressureAndPower()
    {
        var era = Formula(2025);
        var healthy = Car(era);
        var failed = healthy;
        failed.Components.MguHWear01 = 1f;
        var cmd = new DriverCommandStruct { Throttle01 = 1f };
        Step(ref healthy, era, cmd);
        Step(ref failed, era, cmd);
        Assert.True(era.HasMguH);
        Assert.True(failed.Components.Has(MechanicalFailureFlags.TurboLagOrWasteGateFault));
        Assert.True(failed.Powertrain.CurrentBoostBar < healthy.Powertrain.CurrentBoostBar);
        Assert.True(failed.Powertrain.IcePowerKw < 0.90f * healthy.Powertrain.IcePowerKw);
    }

    [Fact]
    public void GolfFrontImpactHitsRadiatorAndGearboxWithoutFormulaWings()
    {
        var golf = SeasonProfiles.GolfGti().BakeToZeroAllocStruct();
        var track = CollisionTrack();
        var cars = new[] { CollisionWallCar(golf, track, 14f) };
        Assert.Equal(1, VehicleContacts.ResolveTrackBarriers(cars, new[] { golf }, track));
        ref var car = ref cars[0];
        Assert.True(car.Components.Has(MechanicalFailureFlags.RadiatorLeak));
        Assert.True(car.Components.GearboxWear01 > 0f);
        Assert.Equal(0f, car.Damage.FrontWingDamage01);
        Assert.False(car.Damage.FrontWingDetached);
    }

    [Fact]
    public void ElectricalDeratingAndShutdownReduceDriveWithoutPhantomBatteryDrain()
    {
        var normal = Car(Modern);
        var hot = normal;
        hot.Powertrain.ErsTempC = 104f;
        var failed = normal;
        failed.Components.MguKWear01 = 1f;
        float stored = failed.Powertrain.BatteryEnergyKj;
        var cmd = new DriverCommandStruct { Throttle01 = 1f };
        Step(ref normal, Modern, cmd);
        Step(ref hot, Modern, cmd);
        Step(ref failed, Modern, cmd);
        Assert.True(normal.Powertrain.ElectricPowerKw > hot.Powertrain.ElectricPowerKw);
        Assert.True(hot.Powertrain.ElectricPowerKw > 0f);
        Assert.Equal(0f, failed.Powertrain.ElectricPowerKw);
        Assert.Equal(stored, failed.Powertrain.BatteryEnergyKj);
        Assert.True(normal.Wheels[2].OmegaRadS > failed.Wheels[2].OmegaRadS);
    }

    [Fact]
    public void LeakingRadiatorInWakeCausesMisfireThenPermanentEngineFailure()
    {
        var car = Car(Modern);
        car.Components.RadiatorWear01 = 1f;
        bool misfiredWhileRunning = false;
        for (int second = 0; second < 180 && !car.IsRetiredDnf; second++)
        {
            RunAtLoad(ref car, 1, 0.45f, 0.95f);
            if (car.Components.Has(MechanicalFailureFlags.IceCylinderMisfire) && car.Powertrain.IcePowerKw > 0f)
                misfiredWhileRunning = true;
        }
        Assert.True(car.Components.Has(MechanicalFailureFlags.RadiatorLeak));
        Assert.True(misfiredWhileRunning);
        Assert.True(car.Components.Has(MechanicalFailureFlags.IceBlownTerminal));
        Assert.True(car.IsRetiredDnf);
        float fuel = car.Powertrain.FuelRemainingKg;
        float speed = car.LinearVelocityWorld.Z;
        Step(ref car, Modern, new DriverCommandStruct { Throttle01 = 1f });
        Assert.Equal(0f, car.Powertrain.IcePowerKw + car.Powertrain.ElectricPowerKw);
        Assert.Equal(0f, car.Powertrain.OilPressureBar);
        Assert.Equal(fuel, car.Powertrain.FuelRemainingKg);
        Assert.InRange(car.LinearVelocityWorld.Z, 1f, speed - 0.001f);
    }

    [Fact]
    public void MisfireIsRhythmicAndTurboFaultReducesBoost()
    {
        var normal = Car(Modern);
        normal.Powertrain.CurrentBoostBar = normal.Setup.TurboBoostBar;
        var a = normal;
        a.Components.IceWear01 = 0.85f;
        var b = a;
        b.FailureTick = 8;
        var turbo = normal;
        turbo.Components.TurboWear01 = 1f;
        var cmd = new DriverCommandStruct { Throttle01 = 1f };
        Step(ref normal, Modern, cmd);
        Step(ref a, Modern, cmd);
        Step(ref b, Modern, cmd);
        Step(ref turbo, Modern, cmd);
        Assert.Equal(0.75f, a.Powertrain.IcePowerKw / normal.Powertrain.IcePowerKw, 3);
        Assert.Equal(0.82f, b.Powertrain.IcePowerKw / normal.Powertrain.IcePowerKw, 3);
        Assert.Equal(Modern.MinBoostBar, turbo.Powertrain.CurrentBoostBar);
        Assert.True(turbo.Powertrain.IcePowerKw < normal.Powertrain.IcePowerKw);
    }

    [Fact]
    public void MissingTopGearAndSeizedBoxBlockShifts()
    {
        var normal = Car(Modern);
        normal.Powertrain.CurrentGear = normal.Powertrain.PendingGear = Modern.ForwardGearCount - 1;
        var worn = normal;
        worn.Components.GearboxWear01 = 0.9f;
        var cmd = new DriverCommandStruct { Throttle01 = 1f, UpshiftEdge = true };
        Step(ref normal, Modern, cmd);
        Step(ref worn, Modern, cmd);
        Assert.Equal(Modern.ForwardGearCount, normal.Powertrain.PendingGear);
        Assert.Equal(Modern.ForwardGearCount - 1, worn.Powertrain.PendingGear);
        Assert.True(worn.Components.Has(MechanicalFailureFlags.GearboxMissingGears));
        worn.Components.GearboxWear01 = 1f;
        int stuck = worn.Powertrain.CurrentGear;
        Step(ref worn, Modern, new DriverCommandStruct { DownshiftEdge = true, Throttle01 = 1f });
        Assert.True(worn.Components.Has(MechanicalFailureFlags.GearboxStuckTerminal));
        Assert.True(worn.IsRetiredDnf);
        Assert.Equal(stuck, worn.Powertrain.PendingGear);
        Assert.Equal(0f, worn.Powertrain.IcePowerKw);
    }

    [Fact]
    public void PunctureReducesCornerGripAndIncreasesRollingResistance()
    {
        var normal = Car(Modern);
        normal.LinearVelocityWorld += Vec3.Right * 4f;
        var flat = normal;
        flat.Wheels[0].Wear01 = 1f;
        Step(ref normal, Modern, default);
        Step(ref flat, Modern, default);
        Assert.True(flat.Components.Has(MechanicalFailureFlags.TirePuncture));
        Assert.Equal(1, flat.Components.TirePunctureMask);
        Assert.True(MathF.Abs(flat.Wheels[0].FyN) < 0.3f * MathF.Abs(normal.Wheels[0].FyN));
        Assert.True(flat.Wheels[0].OmegaRadS < normal.Wheels[0].OmegaRadS);
        Assert.Equal(normal.Wheels[1].FyN, flat.Wheels[1].FyN);
        Assert.True(flat.EffectiveTrackGripCoeff < normal.EffectiveTrackGripCoeff);
    }

    [Fact]
    public void BrakeHeatDamagesOneAxleAndHydraulicsLimitSteeringAndDrs()
    {
        var era = Formula(2025);
        var normal = Car(era);
        var worn = normal;
        worn.Components.HydraulicsWear01 = 0.91f;
        worn.Components.BrakeWear01[2] = 0.99999f;
        worn.Wheels[2].BrakeTempC = era.BrakeFadeStartTempC + 200f;
        var cmd = new DriverCommandStruct { SteerMinus1To1 = 0.1f, AeroLowDragRequested = true };
        Step(ref normal, era, cmd);
        Step(ref worn, era, cmd);
        Assert.True(normal.LastAero.DrsActive);
        Assert.False(worn.LastAero.DrsActive);
        Assert.True(worn.SteerWheelAngleRad < normal.SteerWheelAngleRad);
        Assert.Equal(12, worn.Components.BrakeFailureMask);
        Assert.True(worn.Components.Has(MechanicalFailureFlags.BrakeFailure));
        cmd.Brake01 = 0.8f;
        Step(ref normal, era, cmd);
        Step(ref worn, era, cmd);
        Assert.Equal(normal.Wheels[0].BrakeEfficiency01, worn.Wheels[0].BrakeEfficiency01);
        Assert.True(worn.Wheels[3].BrakeEfficiency01 < 0.1f * normal.Wheels[3].BrakeEfficiency01);
        Assert.True(worn.Wheels[3].OmegaRadS > normal.Wheels[3].OmegaRadS);
    }

    private static int ContactLoop(int count, float dt, ReadOnlySpan<VehiclePhysicsState> initial,
        Span<VehiclePhysicsState> cars, ReadOnlySpan<EraBakedConfig> eras, in TrackBakedLookup track,
        ref TrackBakedLookup flat, ref WeatherTrackLutState weather)
    {
        var rules = RaceRulesState.CreateGreen();
        var cmd = new DriverCommandStruct { Throttle01 = 1f };
        int impacts = 0;
        for (int i = 0; i < count; i++)
        {
            // Repeat actual closing impacts on every iteration, including the measured ones.
            initial.CopyTo(cars);
            impacts += VehicleContacts.ResolveGrid(cars[..2], eras);
            impacts += VehicleContacts.ResolveTrackBarriers(cars[2..], eras, track);
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref cars[0], eras[0], cmd, ref flat,
                ref weather, rules, 0.45f, 0.95f, dt);
        }
        return impacts;
    }

    [Theory]
    [InlineData(120)]
    [InlineData(240)]
    public void ImpactsHeatAndFailuresAllocateZeroBytes(int hz)
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<VehiclePhysicsState>());
        var track = CollisionTrack("monte_carlo");
        var flat = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var eras = new[] { Modern };
        var initial = new[] { Car(Modern), Car(Modern, 45f, 1), CollisionWallCar(Modern, track, 15f) };
        initial[1].Position += Vec3.Forward * (Modern.WheelbaseM + 1.22f);
        initial[0].Powertrain.CoolantTempC = 124f;
        initial[0].Components.IceWear01 = 0.81f;
        var cars = new VehiclePhysicsState[3];
        float dt = 1f / hz;
        const int iterations = 4096;
        ContactLoop(128, dt, initial, cars, eras, track, ref flat, ref weather);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int hits = ContactLoop(iterations, dt, initial, cars, eras, track, ref flat, ref weather);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, allocated);
        Assert.Equal(2 * iterations, hits);
        Assert.True(cars[0].Damage.FrontWingDamage01 > 0f && cars[2].Damage.FrontWingDetached);
        Assert.True(cars[0].Powertrain.DirtyAirHeatFactor01 > 0f);
        Assert.True(cars[0].Components.Has(MechanicalFailureFlags.IceCylinderMisfire));
        Assert.True(cars[0].Components.Has(MechanicalFailureFlags.IceOverheatingDerate));
        _log.WriteLine($"{hz} Hz, {hits} impacts, {iterations} steps, {allocated} B");
    }

    private static VehiclePhysicsState Replay(uint seed, int carId)
    {
        var track = CollisionTrack();
        var cars = new[] { CollisionWallCar(Modern, track, 8f) };
        ref var car = ref cars[0];
        car.FailureSeed = seed;
        car.CarId = carId;
        car.Components.IceWear01 = 0.77f;
        VehicleContacts.ResolveTrackBarriers(cars, new[] { Modern }, track);
        car.PlaceOnTrack(Modern, TrackBakedLookup.CreateFlatProvingGround(),
            WeatherTrackLutState.Create(WeatherCondition.Dry), 100f, 0f, 60f);
        RunAtLoad(ref car, 90, 0.45f, 0.95f);
        return car;
    }

    private static bool Identical<T>(in T a, in T b) where T : unmanaged =>
        MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in a, 1))
            .SequenceEqual(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in b, 1)));

    [Fact]
    public void SameSeedReproducesExactImpactThermalsWearAndFaults()
    {
        var a = Replay(147, 2);
        var b = Replay(147, 2);
        Assert.True(a.Damage.FrontWingDamage01 > 0f);
        Assert.True(a.Components.Has(MechanicalFailureFlags.IceCylinderMisfire));
        Assert.True(Identical(a.Damage, b.Damage));
        Assert.True(Identical(a.Powertrain, b.Powertrain));
        Assert.True(Identical(a.Components, b.Components));
        Assert.Equal(a.FailureTick, b.FailureTick);
        Assert.NotEqual(a.Components.IceWear01, Replay(148, 2).Components.IceWear01);
        Assert.NotEqual(a.Components.IceWear01, Replay(147, 3).Components.IceWear01);
    }
}
