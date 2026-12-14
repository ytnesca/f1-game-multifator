using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using Xunit;

namespace F1Sim.Tests;

public sealed class DrivingAssistsTests
{
    private static (EraBakedConfig, VehiclePhysicsState) Setup(int index = 11)
    {
        var catalog = EraCatalog.LoadFromFile(Path.Combine(Program.LocateDataDirectory(), "eras", "eras_1950_2026.json"));
        var era = catalog.Eras[index].BakeToZeroAllocStruct();
        var setup = GarageSetupStruct.CreatePreset(in era, SetupPresetKind.Balanced_AllRound);
        var car = VehiclePhysicsState.Create(1, index, in era, true, in setup, default);
        car.ForwardSpeedMps = 64f;
        return (era, car);
    }

    [Fact]
    public void DisabledPreservesCommandsAndManualSuggestionDoesNotShift()
    {
        var (era, car) = Setup();
        var road = TrackBakedLookup.CreateFlatProvingGround();
        var rules = RaceRulesState.CreateGreen();
        var cmd = new DriverCommandStruct { SteerMinus1To1 = -0.2f, Throttle01 = 0.7f, Brake01 = 0.1f };
        var expected = cmd;
        var aids = default(DrivingAssists);
        car.LateralSpeedMps = -24f;
        aids.Apply(in car, in era, in road, in rules, ref cmd);
        Assert.Equal(expected, cmd);
        Assert.Equal(AssistSettingsStruct.ProAuthentic, aids.SolverSettings);
        aids.Gearbox = GearHelp.Suggested;
        car.Powertrain.EngineRpm = era.MaxRpm;
        Assert.Equal(2, aids.GearSuggestion(in car, in era));
        Assert.False(aids.SolverSettings.AutoGearbox);
        Assert.Equal(1, car.Powertrain.CurrentGear);
        var all = DrivingAssists.All.SolverSettings;
        Assert.True(all.AntiLockBrakes && all.AutoGearbox && all.PredictiveTouchCounterSteer && all.DynamicRacingLine3D);
        Assert.Equal(TractionAssistLevel.High, all.TractionControl);
    }

    [Fact]
    public void BrakingLevelsAreProgressiveAndSteeringRespectsExplicitInput()
    {
        var (era, car) = Setup();
        car.Position = new Vec3(3f, 0f, 0f);
        var road = TrackBakedLookup.CreateFlatProvingGround();
        road.BrakingZones = new[] { new BrakingZoneBakedStruct { EntryDistanceM = 5f, ModernApexSpeedMps = 12f } };
        var rules = RaceRulesState.CreateGreen();
        float previous = -1f;
        for (int i = 0; i <= 4; i++)
        {
            var cmd = new DriverCommandStruct { Throttle01 = 1f };
            var aids = new DrivingAssists { Braking = (BrakeHelp)(i % 4), AutomaticBraking = i == 4, Steering = true };
            aids.Apply(in car, in era, in road, in rules, ref cmd);
            Assert.True(cmd.Brake01 > previous);
            Assert.True(cmd.SteerMinus1To1 < 0f);
            previous = cmd.Brake01;
            cmd.SteerMinus1To1 = 1f;
            aids.Apply(in car, in era, in road, in rules, ref cmd);
            Assert.Equal(1f, cmd.SteerMinus1To1);
        }
        Assert.Equal(1f, previous);
    }

    [Fact]
    public void RecoveryLaunchAndEnergyControlsActIndependently()
    {
        var (era, car) = Setup();
        var road = TrackBakedLookup.CreateFlatProvingGround();
        var rules = RaceRulesState.CreateGreen();
        var cmd = new DriverCommandStruct { Throttle01 = 1f };
        var aids = new DrivingAssists { Ers = true };
        aids.Apply(in car, in era, in road, in rules, ref cmd);
        Assert.True(cmd.OvertakeOrKersHeld);
        Assert.False(cmd.AeroLowDragRequested);
        aids.ModeXZ = true;
        aids.Apply(in car, in era, in road, in rules, ref cmd);
        Assert.True(cmd.AeroLowDragRequested);
        rules.ArmFiveLightStart();
        aids.Launch = true;
        aids.Apply(in car, in era, in road, in rules, ref cmd);
        Assert.Equal(0.5f, cmd.ManualClutchDisengage01);
        Assert.False(cmd.AeroLowDragRequested);
        car.LateralSpeedMps = -28f;
        car.AngularVelocityBody = new Vec3(0f, 1f, 0f);
        aids.SpinRecovery = true;
        aids.Apply(in car, in era, in road, in rules, ref cmd);
        Assert.True(cmd.SteerMinus1To1 < 0f && cmd.Throttle01 < 0.5f);
        Assert.Equal(-28f, car.LateralSpeedMps);
    }

    [Fact]
    public void PitLimiterRequiresPitSideAndAllAidsHaveNoHeapAllocation()
    {
        var (era, car) = Setup(10);
        var dto = TrackDefinitionDto.LoadFromFile(Path.Combine(Program.LocateDataDirectory(), "tracks", "brianza_1_1.json"));
        var road = TrackSplineCompiler.Compile1To1(dto);
        var rules = RaceRulesState.CreateGreen();
        car.SplineDistanceM = road.PitEntryM;
        road.EvaluateAtDistance(car.SplineDistanceM, out var pt);
        car.Position = pt.CenterPos;
        var cmd = new DriverCommandStruct { Throttle01 = 1f };
        var aids = DrivingAssists.All;
        aids.Apply(in car, in era, in road, in rules, ref cmd);
        Assert.False(cmd.PitLimiterActive);
        car.Position += pt.RightVec * (pt.TrackWidthM * (road.PitSide == TrackEdgeSide.Left ? -0.6f : 0.6f));
        long baseline = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 960; i++)
        {
            cmd = new DriverCommandStruct { Throttle01 = 1f };
            aids.Apply(in car, in era, in road, in rules, ref cmd);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - baseline;
        Assert.Equal(0L, allocated);
        Assert.True(cmd.PitLimiterActive && cmd.Brake01 > 0f && cmd.Throttle01 == 0f);
        Assert.False(cmd.AeroLowDragRequested);
    }
}
