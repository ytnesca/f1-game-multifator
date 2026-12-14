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

public sealed class VehicleContactTests
{
    private static readonly EraBakedConfig Era = EraCatalog.LoadFromFile(
        Path.Combine(Program.LocateDataDirectory(), "eras", "eras_1950_2026.json")).Eras[11].BakeToZeroAllocStruct();
    private static readonly EraBakedConfig[] Catalog = { Era };
    private static float Length => Era.WheelbaseM + 0.78f + 0.465f;

    private static VehiclePhysicsState Car(int id, float x, float z, float speed)
    {
        var car = VehiclePhysicsState.Create(id, 0, Era, id == 0,
            GarageSetupStruct.CreateDefault(Era), AssistSettingsStruct.AccessibleMobile);
        car.PlaceOnTrack(Era, TrackBakedLookup.CreateFlatProvingGround(), WeatherTrackLutState.Create(WeatherCondition.Dry),
            z, x, speed);
        return car;
    }

    private static Vec3 Momentum(in VehiclePhysicsState car) =>
        car.LinearVelocityWorld * (Era.DryMassKg + car.Powertrain.FuelRemainingKg);

    private static Vec3 LocalAngularMomentum(in VehiclePhysicsState car) => new(
         car.AngularVelocityBody.X * Era.InertiaPitchKgM2, car.AngularVelocityBody.Y * Era.InertiaYawKgM2,
         car.AngularVelocityBody.Z * Era.InertiaRollKgM2);

    private static Vec3 AngularMomentum(in VehiclePhysicsState car) =>
        Vec3.Cross(car.Position, Momentum(car)) + car.Orientation.Rotate(LocalAngularMomentum(car));

    private static float Energy(in VehiclePhysicsState car) =>
        0.5f * (Vec3.Dot(Momentum(car), car.LinearVelocityWorld) +
            Vec3.Dot(LocalAngularMomentum(car), car.AngularVelocityBody));

    [Fact]
    public void OffsetCrashTransfersLinearAndAngularMomentumAndPromptsAiRecovery()
    {
        var cars = new[] { Car(0, -0.4f, 0, 51), Car(1, 0.4f, Length - 0.01f, 29) };
        cars[0].Powertrain.FuelRemainingKg = 5f;
        Vec3 initial = Momentum(cars[0]) + Momentum(cars[1]);
        Vec3 spin = AngularMomentum(cars[0]) + AngularMomentum(cars[1]);
        float kinetic = Energy(cars[0]) + Energy(cars[1]);

        Assert.Equal(1, VehicleContacts.ResolveGrid(cars, Catalog));
        Assert.InRange((initial - Momentum(cars[0]) - Momentum(cars[1])).Length, 0f, 0.02f);
        Assert.InRange((spin - AngularMomentum(cars[0]) - AngularMomentum(cars[1])).Length, 0f, 0.02f);
        Assert.True(Energy(cars[0]) + Energy(cars[1]) < kinetic);
        Assert.True(cars[0].ForwardSpeedMps < 51f && cars[1].ForwardSpeedMps > 29f);
        foreach (ref readonly var car in cars.AsSpan())
        {
            Assert.InRange(car.CollisionDamage01, 0.01f, 1f);
            Assert.True(MathF.Abs(car.AngularVelocityBody.Y) > 0.01f);
            Assert.True(car.Sporting.RecentContactExemptionTimerSec > 0);
        }
        var track = TrackBakedLookup.CreateFlatProvingGround();
        var rules = RaceRulesState.CreateGreen();
        ZeroAllocPhysicsWorld.ComputeAiCommandZeroAlloc(cars[1], Era, track, rules, 1f, 4f, out var recovery);
        Assert.Equal(0f, recovery.Throttle01);
        Assert.True(recovery.Brake01 > 0f);
        Assert.True(MathF.Abs(recovery.SteerMinus1To1) > 0.01f);
    }

    [Fact]
    public void RotatedEnvelopesRespectClearanceAndDoNotImpulseSeparatingCars()
    {
        var cars = new[] { Car(0, 0, 0, 10), Car(1, 0, 3.9f, 0) };
        cars[1].Orientation = Quat.FromAxisAngle(Vec3.Up, MathF.PI / 2f);
        Assert.Equal(0, VehicleContacts.ResolveGrid(cars, Catalog));
        Assert.Equal(10f, cars[0].ForwardSpeedMps);
        cars[1].Position -= Vec3.Forward;
        Assert.Equal(1, VehicleContacts.ResolveGrid(cars, Catalog));
        Assert.True(cars[1].LinearVelocityWorld.Z > 0f);
        cars[1] = Car(1, 0, Length - 0.1f, 20);
        cars[0] = Car(0, 0, 0, 10);
        Assert.Equal(0, VehicleContacts.ResolveGrid(cars, Catalog));
        Assert.True(cars[1].Position.Z - cars[0].Position.Z >= Length - 0.002f);
        Assert.Equal(0f, cars[1].CollisionDamage01);
        Assert.Equal(0f, cars[0].CollisionDamage01);
    }

    [Theory]
    [InlineData(HardwareBudgetTier.PcDesktopUltra_240HzAll20)]
    [InlineData(HardwareBudgetTier.MobileStandard60_240HzPlayer_120HzAi)]
    public void TwentyCarsResolveAllTenPairsBeforePoseCapture(HardwareBudgetTier tier)
    {
        var grid = new VehiclePhysicsState[20];
        for (int i = 0; i < 20; i += 2)
        {
            grid[i] = Car(i, 0, i * 8f, 40f);
            grid[i + 1] = Car(i + 1, 0, i * 8f + Length + 0.06f, 20f);
        }

        var track = TrackBakedLookup.CreateFlatProvingGround();
        var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        var rules = RaceRulesState.CreateGreen();
        var ring = StaticReplayRingBuffer.Allocate(8);
        ZeroAllocPhysicsWorld.StepWorld120HzZeroAlloc(grid, Catalog, new DriverCommandStruct[20],
            ref track, ref weather, ref rules, ref ring, tier);
        for (int i = 0; i < 20; i++)
        {
            Assert.True(grid[i].CollisionDamage01 > 0f);
            Assert.Equal(grid[i].Position, grid[i].CurrPose.Position);
            Assert.True(MathF.Abs(grid[i].AngularVelocityBody.Y) < 0.01f);
            Assert.True(i % 2 == 0 ? grid[i].ForwardSpeedMps < 35f : grid[i].ForwardSpeedMps > 25f);
        }
    }

    [Fact]
    public void FastClosingImpactUsesEntryPlaneInsteadOfLaunchingCarsVertically()
    {
        // 110 m/s closes 0.917 m in one outer tick, more than the chassis height.
        var grid = new[] { Car(0, 0, 0, 110), Car(1, 0, Length - 0.85f, 0) };
        float height = grid[0].Position.Y;
        Assert.Equal(1, VehicleContacts.ResolveGrid(grid, Catalog));
        Assert.Equal(height, grid[0].Position.Y);
        Assert.Equal(height, grid[1].Position.Y);
        Assert.True(grid[1].ForwardSpeedMps > 45f);
        Assert.True(grid[1].Position.Z - grid[0].Position.Z >= Length - 0.002f);
    }

    [Fact]
    public void MixedFieldUsesSeparateInertiaAndMassForTheRoadCar()
    {
        var golf = SeasonProfiles.GolfGti().BakeToZeroAllocStruct();
        var hatch = VehiclePhysicsState.Create(1, 1, golf, false,
            GarageSetupStruct.CreateDefault(golf), AssistSettingsStruct.AccessibleMobile);
        hatch.PlaceOnTrack(golf, TrackBakedLookup.CreateFlatProvingGround(),
            WeatherTrackLutState.Create(WeatherCondition.Dry), 4.98f, 0f, 10f);
        var cars = new[] { Car(0, 0, 0, 30f), hatch };
        float massA = Era.DryMassKg + cars[0].Powertrain.FuelRemainingKg;
        float massB = golf.DryMassKg + cars[1].Powertrain.FuelRemainingKg;
        Assert.Equal(1, VehicleContacts.ResolveGrid(cars, new[] { Era, golf }));
        float lost = 30f - cars[0].ForwardSpeedMps;
        float gained = cars[1].ForwardSpeedMps - 10f;
        Assert.True(lost > gained && gained > 0f);
        Assert.InRange(MathF.Abs(lost * massA - gained * massB), 0f, 0.02f);
    }

    [Fact]
    public void ReplayWithNineteenAiDriversAndContactIsReproducible()
    {
        static VehiclePhysicsState[] Drive()
        {
            var grid = new VehiclePhysicsState[20];
            for (int i = 0; i < grid.Length; i++)
                grid[i] = Car(i, i % 2 == 0 ? 0f : 0.5f, i * 6f, i == 0 ? 38f : 25f);
            var track = TrackBakedLookup.CreateFlatProvingGround();
            var weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
            var rules = RaceRulesState.CreateGreen();
            var ring = StaticReplayRingBuffer.Allocate(120);
            var commands = new DriverCommandStruct[grid.Length];
            commands[0].Throttle01 = 0.7f;
            for (int tick = 0; tick < 120; tick++)
            {
                for (int i = 1; i < grid.Length; i++)
                    ZeroAllocPhysicsWorld.ComputeAiCommandZeroAlloc(grid[i], Era, track, rules,
                        0.96f, 4f, out commands[i]);
                ZeroAllocPhysicsWorld.StepWorld120HzZeroAlloc(grid, Catalog, commands, ref track,
                    ref weather, ref rules, ref ring, HardwareBudgetTier.PcDesktopUltra_240HzAll20);
            }
            return grid;
        }

        var first = Drive();
        var second = Drive();
        Assert.True(first[0].CollisionDamage01 > 0 && first[1].CollisionDamage01 > 0);
        for (int i = 0; i < first.Length; i++)
        {
            Assert.True(float.IsFinite(first[i].Position.LengthSquared));
            Assert.Equal(first[i].Position.X, second[i].Position.X);
            Assert.Equal(first[i].Position.Y, second[i].Position.Y);
            Assert.Equal(first[i].Position.Z, second[i].Position.Z);
            Assert.Equal(first[i].AngularVelocityBody.Y, second[i].AngularVelocityBody.Y);
            Assert.Equal(first[i].CollisionDamage01, second[i].CollisionDamage01);
        }
    }

    [Fact]
    public void ImpactLoopAllocatesNoHeapMemory()
    {
        var start = new[] { Car(0, -0.3f, 0, 30), Car(1, 0.3f, Length - 0.05f, 10) };
        var grid = (VehiclePhysicsState[])start.Clone();
        VehicleContacts.ResolveGrid(grid, Catalog);
        int hits = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 1000; tick++)
        {
            start.AsSpan().CopyTo(grid);
            hits += VehicleContacts.ResolveGrid(grid, Catalog);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1000, hits);
        Assert.Equal(0, allocated);
    }
}
