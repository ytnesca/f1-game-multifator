using F1Sim.TelemetryCli;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Xunit;

namespace F1Sim.Tests;

public sealed class DirectionalStabilityTests
{
    private const float Dt = ZeroAllocPhysicsWorld.SubStep240Dt;
    private static readonly string Data = Program.LocateDataDirectory();
    private static readonly EraCatalog Catalog = EraCatalog.LoadFromFile(Path.Combine(Data, "eras", "eras_1950_2026.json"));

    private static TrackBakedLookup Brianza() => TrackSplineCompiler.Compile1To1(
        TrackDefinitionDto.LoadFromFile(Path.Combine(Data, "tracks", "brianza_1_1.json")), 1.25f);

    private static float Heading(in VehiclePhysicsState car)
    {
        var fwd = car.Orientation.Rotate(Vec3.Forward);
        return MathF.Atan2(fwd.X, fwd.Z) * DetMath.Rad2Deg;
    }

    // Use the actual straight where the left and right tyres can straddle the rubbered line.
    private static (float peak, float speed, float distance) Straight(int index, bool brake, bool abs)
    {
        var era = Catalog.Eras[index].BakeToZeroAllocStruct();
        var road = Brianza();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var rules = RaceRulesState.CreateGreen();
        var aids = new AssistSettingsStruct { AutoGearbox = true, AntiLockBrakes = abs };
        var car = VehiclePhysicsState.Create(1, index, in era, true, GarageSetupStruct.CreateDefault(in era), aids);
        car.PlaceOnTrack(in era, in road, in weather, 200f, 0f, brake ? 320f / 3.6f : 0f);
        float start = Heading(in car);
        float peak = 0f;
        const int steps = 8 * 240;
        for (int step = 0; step < steps; ++step)
        {
            var command = new DriverCommandStruct
            {
                Brake01 = brake ? MathF.Min(1f, step * Dt) : 0f,
                Throttle01 = brake ? 0f : step / (steps - 1f)
            };
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, in era, command, ref road, ref weather, in rules, 99f, 0f, Dt);
            peak = MathF.Max(peak, MathF.Abs(Heading(in car) - start));
            if (brake && car.SpeedKph <= 80f) break;
        }
        return (peak, car.SpeedKph, car.SplineDistanceM - 200f);
    }

    [Fact]
    public void Brianza_ProgressiveThrottle_EightSeconds_NoTractionControl()
    {
        for (int i = 0; i < Catalog.Eras.Count; i++)
        {
            var run = Straight(i, false, false);
            Assert.True(run.speed > 50f && run.distance > 0f && run.peak < 1.5f, $"Era {i + 1}: {run}");
        }
        var repeat = Straight(11, false, false);
        Assert.True(repeat.speed > 100f);
        Assert.Equal(repeat, Straight(11, false, false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Brianza_StraightBraking320To80_PreservesHeading(bool abs)
    {
        for (int i = 0; i < Catalog.Eras.Count; i++)
        {
            var run = Straight(i, true, abs);
            Assert.True(run.speed is >= 78f and <= 80f && run.peak < 1.5f, $"Era {i + 1}: {run}");
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void TwoWheelsOnGrass_DriveForceCreatesYawTowardGrass(int side)
    {
        var era = Catalog.Eras[11].BakeToZeroAllocStruct();
        var road = Brianza();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var rules = RaceRulesState.CreateGreen();
        var car = VehiclePhysicsState.Create(1, 11, in era, true, GarageSetupStruct.CreateDefault(in era),
            new AssistSettingsStruct { AutoGearbox = true });
        car.PlaceOnTrack(in era, in road, in weather, 450f, 7.15f * side, 220f / 3.6f);
        float start = Heading(in car);
        var command = new DriverCommandStruct { Throttle01 = 0.9f };
        for (int step = 0; step < 120; ++step)
        {
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, in era, command, ref road, ref weather, in rules, 99f, 0f, Dt);
            if (step == 0)
            {
                for (int w = 0; w < 4; w++)
                    Assert.Equal(w % 2 == (side > 0 ? 1 : 0), car.Wheels[w].LastGroundHit.Surface == SurfaceKind.SlipperyGrass);
            }
        }
        Assert.True((Heading(in car) - start) * side > 1f);
    }

    [Fact]
    public void StandingWater_DecreasesLateralForceWithDepthAt220()
    {
        var era = Catalog.Eras[11].BakeToZeroAllocStruct();
        var setup = GarageSetupStruct.CreateDefault(in era);
        ref readonly var compound = ref TireCompoundSpec.Get(setup.Compound);
        float force = float.PositiveInfinity;
        foreach (float depth in new[] { 0f, 1f, 3f, 6f, 10f })
        {
            const float speed = 220f / 3.6f;
            var wheel = new WheelCornerStruct
            {
                NormalLoadFzN = 4000f, IsGrounded = true,
                SurfaceTempC = 100f, CarcassTempC = 100f, OmegaRadS = speed / era.WheelRadiusFrontM,
                LastGroundHit = new GroundHitStruct { StandingWaterMm = depth, FrictionMultiplier = 1f }
            };
            ZeroAllocVehicleSolvers.SolvePacejkaThermalWheel(in era, in setup, in compound, ref wheel,
                era.WheelRadiusFrontM, era.WheelInertiaFrontKgM2, 3f, speed, 0f, 0f, 22f, 30f, Dt);
            Assert.True(MathF.Abs(wheel.FyN) < force);
            if (depth == 0f) Assert.False(wheel.IsAquaplaning);
            if (depth >= 6f) Assert.True(wheel.IsAquaplaning);
            force = MathF.Abs(wheel.FyN);
        }
    }
}
