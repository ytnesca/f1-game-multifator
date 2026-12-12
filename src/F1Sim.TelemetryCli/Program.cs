using System;
using System.IO;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;

namespace F1Sim.TelemetryCli;

public static class Program
{
    public static int Main(string[] args)
    {
        string dataDir = LocateDataDirectory();
        EraCatalog catalog = EraCatalog.LoadFromFile(Path.Combine(dataDir, "eras", "eras_1950_2026.json"));

        Console.WriteLine("======================================================================================================");
        Console.WriteLine("  F1 SIMULATOR (1950–2026) — ZERO-ALLOCATION 120Hz/240Hz QUALITY GATE & TELEMETRY BENCHMARK (PT-BR)");
        Console.WriteLine("======================================================================================================");

        string[] tracks = { "brianza_1_1.json", "interlagos_1_1.json", "monte_carlo_1_1.json" };
        foreach (string tf in tracks)
        {
            var td = TrackDefinitionDto.LoadFromFile(Path.Combine(dataDir, "tracks", tf));
            var compiled = TrackSplineCompiler.Compile1To1(td, 1.25f);
            Console.WriteLine($"  [PISTA 1:1] {td.IpSafeOfficialNamePtBr,-42} | Oficial: {td.OfficialLengthMeters,6:F1} m | Spline: {compiled.TotalLengthMeters,7:F2} m | Placas: {compiled.BrakeBoards.Length,2}");
        }

        Console.WriteLine("------------------------------------------------------------------------------------------------------");
        Console.WriteLine($"{"ERA & MONOPOSTO (IP-SAFE)",-42} | {"VMAX (ALVO)",15} | {"300-0m (ALVO)",15} | {"G LAT",7} | {"ANCHOR",6}");
        Console.WriteLine("------------------------------------------------------------------------------------------------------");

        for (int i = 0; i < catalog.Eras.Count; i++)
        {
            EraPhysicsConfig dto = catalog.Eras[i];
            EraBakedConfig baked = dto.BakeToZeroAllocStruct();
            float vmax = MeasureVmaxKph(i, in baked);
            float brkM = MeasureBraking300To0Meters(i, in baked);
            float latG = MeasurePeakLateralG(i, in baked);

            var rb = dto.ReferenceBenchmarks;
            string name = $"#{dto.EraNumber:00} {dto.IpSafeCarName}";
            if (name.Length > 42) name = name[..42];
            Console.WriteLine($"{name,-42} | {vmax,6:F1} ({rb.TargetVmaxKph,5:F1}) | {brkM,6:F1} ({rb.TargetBraking300To0Meters,5:F1}) | {latG,5:F2}G | {(dto.IsSprint2AnchorEra ? "MVP-4" : "EXP-8"),6}");
        }

        long zeroAllocDelta = Measure20CarGridHeapAllocationBytes(catalog);
        Console.WriteLine("------------------------------------------------------------------------------------------------------");
        Console.WriteLine($"  [ZERO-ALLOCATION AUDIT] 20 Carros x 600 Ticks (1.200 Sub-Steps 240Hz): {zeroAllocDelta} bytes alocados no Heap!");
        Console.WriteLine("======================================================================================================");
        return 0;
    }

    public static float MeasureVmaxKph(int eraIndex, in EraBakedConfig era)
    {
        GarageSetupStruct setup = GarageSetupStruct.CreateDefault(in era);
        if (era.HasErsHybrid || era.Has2026Hybrid5050) setup.ErsMode = ErsMapMode.Hotlap;
        AssistSettingsStruct assists = new()
        {
            TractionControl = TractionAssistLevel.Low,
            AutoGearbox = true,
            AutoErsAndActiveAero = true
        };

        VehiclePhysicsState car = VehiclePhysicsState.Create(1, eraIndex, in era, true, in setup, in assists);
        car.Position = new Vec3(0f, era.CgHeightM + setup.RideHeightRearM, 0f);
        car.LinearVelocityWorld = new Vec3(0f, 0f, 25f);
        Span<WheelCornerStruct> ws = car.Wheels;
        for (int i = 0; i < 4; i++)
            ws[i].OmegaRadS = 25f / (i < 2 ? era.WheelRadiusFrontM : era.WheelRadiusRearM);

        TrackBakedLookup flat = TrackBakedLookup.CreateFlatProvingGround();
        WeatherTrackLutState weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        RaceRulesState rules = RaceRulesState.CreateGreen();

        DriverCommandStruct cmd = new() { Throttle01 = 1f, AeroLowDragRequested = true, OvertakeOrKersHeld = true };
        float maxKph = 0f;
        for (int tick = 0; tick < 120 * 34; tick++)
        {
            for (int sub = 0; sub < 2; sub++)
            {
                ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, in era, cmd, ref flat, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            }
            if (car.SpeedKph > maxKph) maxKph = car.SpeedKph;
        }
        return maxKph;
    }

    public static float MeasureBraking300To0Meters(int eraIndex, in EraBakedConfig era)
    {
        GarageSetupStruct setup = GarageSetupStruct.CreateDefault(in era);
        AssistSettingsStruct assists = new() { AntiLockBrakes = true, AutoGearbox = true };

        TrackBakedLookup flat = TrackBakedLookup.CreateFlatProvingGround();
        WeatherTrackLutState weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        RaceRulesState rules = RaceRulesState.CreateGreen();

        VehiclePhysicsState car = VehiclePhysicsState.Create(1, eraIndex, in era, true, in setup, in assists);
        float v0 = 300f / 3.6f;
        car.PlaceOnTrack(in era, in flat, in weather, 10f, 0f, v0);
        car.Powertrain.CurrentGear = era.ForwardGearCount;
        car.Powertrain.PendingGear = era.ForwardGearCount;

        // Settle aero downforce for 0.15s
        DriverCommandStruct hold = new() { Throttle01 = 0.4f };
        for (int s = 0; s < 36; s++)
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, in era, hold, ref flat, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);

        float zStart = car.Position.Z;
        car.LinearVelocityWorld = new Vec3(0f, 0f, v0);
        Span<WheelCornerStruct> ws = car.Wheels;
        for (int i = 0; i < 4; i++)
            ws[i].OmegaRadS = v0 / (i < 2 ? era.WheelRadiusFrontM : era.WheelRadiusRearM);

        DriverCommandStruct fullBrake = new() { Brake01 = 1f };
        int subs = 0;
        while (car.ForwardSpeedMps > 0.35f && subs < 240 * 15)
        {
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, in era, fullBrake, ref flat, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            subs++;
        }
        return car.Position.Z - zStart;
    }

    public static float MeasurePeakLateralG(int eraIndex, in EraBakedConfig era)
    {
        GarageSetupStruct setup = GarageSetupStruct.CreateDefault(in era);
        AssistSettingsStruct assists = new() { TractionControl = TractionAssistLevel.Low, AutoGearbox = true };
        TrackBakedLookup flat = TrackBakedLookup.CreateFlatProvingGround();
        WeatherTrackLutState weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        RaceRulesState rules = RaceRulesState.CreateGreen();

        VehiclePhysicsState car = VehiclePhysicsState.Create(1, eraIndex, in era, true, in setup, in assists);
        float vTest = 235f / 3.6f;
        car.PlaceOnTrack(in era, in flat, in weather, 10f, 0f, vTest);

        float peakG = 0f;
        for (int sub = 0; sub < 530; sub++)
        {
            float steer = System.Math.Clamp(sub / 280f, 0f, 0.68f);
            DriverCommandStruct cmd = new() { SteerMinus1To1 = steer, Throttle01 = 0.78f };
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, in era, cmd, ref flat, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            float g = MathF.Abs(car.LateralG);
            if (g > peakG) peakG = g;
        }
        return peakG;
    }

    public static long Measure20CarGridHeapAllocationBytes(EraCatalog catalog)
    {
        var bakedEras = new EraBakedConfig[catalog.Eras.Count];
        for (int i = 0; i < bakedEras.Length; i++)
            bakedEras[i] = catalog.Eras[i].BakeToZeroAllocStruct();

        var cars = new VehiclePhysicsState[20];
        var cmds = new DriverCommandStruct[20];
        TrackBakedLookup flat = TrackBakedLookup.CreateFlatProvingGround();
        WeatherTrackLutState weather = WeatherTrackLutState.Create(WeatherCondition.LightDrizzle);
        RaceRulesState rules = RaceRulesState.CreateGreen();
        StaticReplayRingBuffer ring = StaticReplayRingBuffer.Allocate(4096);

        for (int i = 0; i < 20; i++)
        {
            int eIdx = i % bakedEras.Length;
            var setup = GarageSetupStruct.CreateDefault(in bakedEras[eIdx]);
            cars[i] = VehiclePhysicsState.Create(i + 1, eIdx, in bakedEras[eIdx], i == 0, in setup, AssistSettingsStruct.AccessibleMobile);
            cars[i].PlaceOnTrack(in bakedEras[eIdx], in flat, in weather, 20f + i * 14f, (i % 2 == 0) ? -1.8f : 1.8f, 45f);
            cmds[i] = new DriverCommandStruct { Throttle01 = 0.9f, SteerMinus1To1 = 0.02f };
        }

        // JIT Warm-up
        for (int w = 0; w < 12; w++)
        {
            ZeroAllocPhysicsWorld.StepWorld120HzZeroAlloc(cars, bakedEras, cmds, ref flat, ref weather, ref rules, ref ring, HardwareBudgetTier.PcDesktopUltra_240HzAll20);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 600; tick++)
        {
            ZeroAllocPhysicsWorld.StepWorld120HzZeroAlloc(cars, bakedEras, cmds, ref flat, ref weather, ref rules, ref ring, HardwareBudgetTier.PcDesktopUltra_240HzAll20);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        return after - before;
    }

    public static string LocateDataDirectory()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8; i++)
        {
            string c = Path.Combine(dir, "data");
            if (Directory.Exists(c)) return c;
            DirectoryInfo? p = Directory.GetParent(dir);
            if (p == null) break;
            dir = p.FullName;
        }
        string cwd = Path.Combine(Directory.GetCurrentDirectory(), "data");
        if (Directory.Exists(cwd)) return cwd;
        throw new DirectoryNotFoundException("Could not find data/ directory.");
    }
}
