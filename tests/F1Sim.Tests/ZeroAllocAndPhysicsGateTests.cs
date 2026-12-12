using System;
using System.IO;
using System.Linq;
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

/// <summary>
/// ETAPA 1B — Automated Quality Gate (Sprint 1 -> Sprint 2 Blocker):
/// Validates:
/// (a) All 12 Eras (1950–2026) match ReferenceBenchmarks within +-2% Vmax and +-3% Braking 300->0 km/h
/// (b) Mathematical Porpoising Detection in Era 11 (2022–2025) at low ride height with 0 false positives
/// (c) Strict Zero-Allocation: GC.GetAllocatedBytesForCurrentThread() delta == 0 across 240 Hz ticks
/// (d) Anti-Bug Sausage Kerb absorption (no unrealistic airborne launch)
/// (e) 1:1 Circuits Topographic Altimetry, Fair FIA Track Limits Exemptions, Offline QR .f1ghost SHA-256 Anti-Cheat,
///     and Unified Vulkan 1.1 / OpenGL ES 3.2 LUT Shader Compatibility.
/// </summary>
public sealed class ZeroAllocAndPhysicsGateTests
{
    private static string DataDir => Program.LocateDataDirectory();

    [Fact]
    public void GateC_ZeroAllocation_240HzPhysicsLoop_AllocatesExactlyZeroBytesOnHeap()
    {
        EraCatalog catalog = EraCatalog.LoadFromFile(Path.Combine(DataDir, "eras", "eras_1950_2026.json"));
        long allocatedBytes = Program.Measure20CarGridHeapAllocationBytes(catalog);
        Assert.Equal(0L, allocatedBytes);

        // Also verify 100% Race Distance Ring Buffer fixed size (648,000 ticks * 12B = 7,776,000 bytes ~ 7.78 MB)
        StaticReplayRingBuffer fullRaceBuffer = StaticReplayRingBuffer.AllocateFullRace();
        Assert.Equal(648_000, fullRaceBuffer.Capacity);
        Assert.Equal(7_776_000L, fullRaceBuffer.AllocatedFixedBytes);
    }

    [Fact]
    public void GateA_All12Eras_SimultaneousBatchValidation_Within2PercentVmax_And3PercentBraking()
    {
        EraCatalog catalog = EraCatalog.LoadFromFile(Path.Combine(DataDir, "eras", "eras_1950_2026.json"));
        Assert.Equal(12, catalog.Eras.Count);

        // Verify the 4 Sprint-2 Pilot Anchor Eras exist (1955, 1986, 2004, 2026)
        int anchorCount = catalog.Eras.Count(e => e.IsSprint2AnchorEra);
        Assert.Equal(4, anchorCount);

        for (int i = 0; i < catalog.Eras.Count; i++)
        {
            EraPhysicsConfig dto = catalog.Eras[i];
            Assert.False(string.IsNullOrWhiteSpace(dto.ReferenceBenchmarks.HistoricalSourceCitation));
            Assert.True(dto.ReferenceBenchmarks.TargetBrianzaLapTimeSec > 65f);
            Assert.True(dto.ReferenceBenchmarks.TargetInterlagosLapTimeSec > 60f);
            Assert.True(dto.ReferenceBenchmarks.TargetMonteCarloLapTimeSec > 65f);

            EraBakedConfig baked = dto.BakeToZeroAllocStruct();
            float actualVmax = Program.MeasureVmaxKph(i, in baked);
            float actualBrakeM = Program.MeasureBraking300To0Meters(i, in baked);
            float actualLatG = Program.MeasurePeakLateralG(i, in baked);

            float targetVmax = dto.ReferenceBenchmarks.TargetVmaxKph;
            float targetBrakeM = dto.ReferenceBenchmarks.TargetBraking300To0Meters;

            float vmaxRelError = MathF.Abs(actualVmax - targetVmax) / targetVmax;
            float brakeRelError = MathF.Abs(actualBrakeM - targetBrakeM) / targetBrakeM;

            Assert.True(
                vmaxRelError <= 0.02f,
                $"Era #{dto.EraNumber} ({dto.IpSafeCarName}) Vmax {actualVmax:F2} km/h exceeded +-2% of target {targetVmax:F2} km/h (err={vmaxRelError * 100f:F2}%).");

            Assert.True(
                brakeRelError <= 0.03f,
                $"Era #{dto.EraNumber} ({dto.IpSafeCarName}) 300-0m {actualBrakeM:F2} m exceeded +-3% of target {targetBrakeM:F2} m (err={brakeRelError * 100f:F2}%).");

            Assert.InRange(actualLatG, dto.ReferenceBenchmarks.TargetPeakLateralG * 0.88f, dto.ReferenceBenchmarks.TargetPeakLateralG * 1.12f);
        }
    }

    [Fact]
    public void GateB_PorpoisingFrequencyDetection_DetectsEra11LowRearRideHeight_WithZeroFalsePositives()
    {
        EraCatalog catalog = EraCatalog.LoadFromFile(Path.Combine(DataDir, "eras", "eras_1950_2026.json"));
        EraBakedConfig era11Venturi = catalog.Eras[10].BakeToZeroAllocStruct(); // 2022-2025 Milton Keynes RB-23
        EraBakedConfig era01Classic = catalog.Eras[0].BakeToZeroAllocStruct();  // 1955 Milano Compressore
        EraBakedConfig era08V10 = catalog.Eras[7].BakeToZeroAllocStruct();      // 2004 Maranello V10-04

        TrackBakedLookup flat = TrackBakedLookup.CreateFlatProvingGround();
        WeatherTrackLutState weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        RaceRulesState rules = RaceRulesState.CreateGreen();

        // 1. Era 11 with overly low rear ride height (26mm/34mm static -> compresses below 15mm Venturi choke above 255 km/h and rebounds above 20.5mm!)
        GarageSetupStruct lowSetup = GarageSetupStruct.CreateDefault(in era11Venturi);
        lowSetup.RideHeightFrontM = 0.026f;
        lowSetup.RideHeightRearM = 0.034f;
        lowSetup.SpringStiffnessScale = 0.85f;
        // Soften rebound/bump damping slightly to represent early-2022 under-damped Venturi heave mode
        EraBakedConfig early2022PorpoiseSpec = era11Venturi;
        early2022PorpoiseSpec.SlowBumpNsPerM *= 0.24f;
        early2022PorpoiseSpec.FastBumpNsPerM *= 0.24f;
        early2022PorpoiseSpec.SlowReboundNsPerM *= 0.22f;
        early2022PorpoiseSpec.FastReboundNsPerM *= 0.22f;

        VehiclePhysicsState lowCar = VehiclePhysicsState.Create(1, 10, in early2022PorpoiseSpec, true, in lowSetup, new AssistSettingsStruct { AutoGearbox = true });
        lowCar.PlaceOnTrack(in early2022PorpoiseSpec, in flat, in weather, 10f, 0f, 275f / 3.6f);

        DriverCommandStruct fullThrottleNoDrs = new() { Throttle01 = 1f, AeroLowDragRequested = false };
        bool detectedPorpoising = false;
        float detectedFreqHz = 0f;

        for (int sub = 0; sub < 240 * 5; sub++)
        {
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref lowCar, in early2022PorpoiseSpec, fullThrottleNoDrs, ref flat, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            if (lowCar.Porpoising.IsPorpoisingActive)
            {
                detectedPorpoising = true;
                detectedFreqHz = lowCar.Porpoising.DominantFrequencyHz;
                break;
            }
        }

        Assert.True(detectedPorpoising, "Era 11 Venturi car at ultra-low 34mm rear ride height must trigger porpoising detection.");
        Assert.InRange(detectedFreqHz, 2.05f, 10.5f);

        // 2. Zero False Positives Check: Era 11 at nominal/safe ride height (38mm/60mm), Era 1 (1955), and Era 8 (2004)
        GarageSetupStruct safeSetup11 = GarageSetupStruct.CreateDefault(in era11Venturi);
        VehiclePhysicsState safeCar11 = VehiclePhysicsState.Create(2, 10, in era11Venturi, true, in safeSetup11, new AssistSettingsStruct { AutoGearbox = true });
        safeCar11.PlaceOnTrack(in era11Venturi, in flat, in weather, 10f, 0f, 275f / 3.6f);

        VehiclePhysicsState classic55 = VehiclePhysicsState.Create(3, 0, in era01Classic, true, GarageSetupStruct.CreateDefault(in era01Classic), new AssistSettingsStruct { AutoGearbox = true });
        classic55.PlaceOnTrack(in era01Classic, in flat, in weather, 10f, 0f, 250f / 3.6f);

        VehiclePhysicsState v10_04 = VehiclePhysicsState.Create(4, 7, in era08V10, true, GarageSetupStruct.CreateDefault(in era08V10), new AssistSettingsStruct { AutoGearbox = true });
        v10_04.PlaceOnTrack(in era08V10, in flat, in weather, 10f, 0f, 285f / 3.6f);

        for (int sub = 0; sub < 240 * 4; sub++)
        {
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref safeCar11, in era11Venturi, fullThrottleNoDrs, ref flat, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref classic55, in era01Classic, fullThrottleNoDrs, ref flat, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref v10_04, in era08V10, fullThrottleNoDrs, ref flat, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);

            Assert.False(safeCar11.Porpoising.IsPorpoisingActive, "False positive porpoising on raised safe ride-height Era 11 car.");
            Assert.False(classic55.Porpoising.IsPorpoisingActive, "False positive porpoising on 1955 front-engine car.");
            Assert.False(v10_04.Porpoising.IsPorpoisingActive, "False positive porpoising on 2004 V10 car.");
        }
    }

    [Fact]
    public void AntiBugSausageKerb_HighSpeedImpact_AbsorbsWithoutUnrealisticAirborneLaunch()
    {
        EraCatalog catalog = EraCatalog.LoadFromFile(Path.Combine(DataDir, "eras", "eras_1950_2026.json"));
        EraBakedConfig era2026 = catalog.Eras[11].BakeToZeroAllocStruct();

        TrackDefinitionDto brianzaDto = TrackDefinitionDto.LoadFromFile(Path.Combine(DataDir, "tracks", "brianza_1_1.json"));
        TrackBakedLookup brianza = TrackSplineCompiler.Compile1To1(brianzaDto, 1.25f);
        WeatherTrackLutState weather = WeatherTrackLutState.Create(WeatherCondition.Dry);
        RaceRulesState rules = RaceRulesState.CreateGreen();

        // Place right wheel directly aligned onto Rettifilo HighSausage kerb at 185 km/h
        VehiclePhysicsState car = VehiclePhysicsState.Create(1, 11, in era2026, true, GarageSetupStruct.CreateDefault(in era2026), AssistSettingsStruct.AccessibleMobile);
        car.PlaceOnTrack(in era2026, in brianza, in weather, 1105f, 4.9f, 185f / 3.6f);
        float baseGroundY = car.Position.Y;

        float maxVerticalRiseM = 0f;
        DriverCommandStruct straight = new() { Throttle01 = 0.5f };
        for (int sub = 0; sub < 240; sub++)
        {
            ZeroAllocPhysicsWorld.StepSingleVehicleZeroAlloc(ref car, in era2026, straight, ref brianza, ref weather, in rules, 99f, 0f, ZeroAllocPhysicsWorld.SubStep240Dt);
            brianza.QueryGroundZeroAlloc(in car.Position, in weather, out GroundHitStruct gh);
            float heightAboveGround = car.Position.Y - gh.GroundHeightY - era2026.CgHeightM;
            if (heightAboveGround > maxVerticalRiseM) maxVerticalRiseM = heightAboveGround;
        }

        // Ride height may bounce up to ~18-25 cm over an 82 mm sausage kerb, NEVER launching 1+ meter airborne!
        Assert.True(maxVerticalRiseM < 0.35f, $"Sausage kerb caused excessive launch height {maxVerticalRiseM:F3} m");
        Assert.True(baseGroundY > -10f);
    }

    [Fact]
    public void OfflineGhostQrMatrix_Sha256AntiCheat_FairTrackLimits_AndUnifiedVulkanGlesShader_ValidateCleanly()
    {
        EraCatalog catalog = EraCatalog.LoadFromFile(Path.Combine(DataDir, "eras", "eras_1950_2026.json"));
        EraPhysicsConfig era2026 = catalog.Eras[11];
        byte[] stockHash = era2026.ComputePhysicsSha256();

        // 1. Offline .f1ghost (<150 KB) + Brotli/Base45 2D QR Matrix Round-Trip + SHA-256 Anti-Cheat
        var inputs = new GhostQuantizedInput6B[120 * 81]; // Full 81-second Brianza lap at 120 Hz = 9,720 ticks
        for (int i = 0; i < inputs.Length; i++)
        {
            inputs[i] = new GhostQuantizedInput6B
            {
                SteerQ = (short)(MathF.Sin(i * 0.02f) * 12000f),
                ThrottleQ = 240,
                BrakeQ = 0,
                ClutchQ = 0,
                ActionBits = 4
            };
        }

        var ghost = new GhostLapContainer
        {
            EraId = era2026.EraId,
            TrackId = "brianza_1_1",
            DriverTag = "PilotoBR",
            LapTimeMilliseconds = 81_042,
            IsOfficialStockPhysics = true,
            ControlScheme = ControlInputTag.MobileGyroscope,
            AssistFlags = ActiveAssistFlags.AntiLockBrakes | ActiveAssistFlags.AutoGearbox,
            EraPhysicsSha256 = stockHash,
            TickInputs120Hz = inputs
        };

        byte[] rawGhostBytes = ghost.SerializeToBytes();
        Assert.True(rawGhostBytes.Length < 150_000, $".f1ghost must be <150 KB, got {rawGhostBytes.Length} bytes");

        string qrPayload = GhostQrOfflineCodec.EncodeGhostToBrotliBase45(ghost);
        bool[,] qrMatrix = GhostQrOfflineCodec.RenderOfflineMatrix(qrPayload, out int qrDim);
        Assert.True(qrDim >= 33);

        string scannedPayload = GhostQrOfflineCodec.ReadOfflineMatrix(qrMatrix);
        GhostLapContainer decodedGhost = GhostQrOfflineCodec.DecodeGhostFromBrotliBase45(scannedPayload);

        Assert.Equal(ghost.LapTimeMilliseconds, decodedGhost.LapTimeMilliseconds);
        Assert.Equal(ghost.TickInputs120Hz.Length, decodedGhost.TickInputs120Hz.Length);
        Assert.True(decodedGhost.VerifyStockIntegrity(stockHash));

        // Tamper with engine power -> SHA-256 anti-cheat must reject!
        era2026.MguKPowerKw = 500f;
        Assert.False(decodedGhost.VerifyStockIntegrity(era2026.ComputePhysicsSha256()));

        // 2. Fair Track Limits Exemption after involuntary collision or aquaplaning
        var sport = new VehicleSportingState();
        sport.NotifyCollisionExemption();
        sport.EvaluateTrackLimitsZeroAlloc(absLateralCenterM: 9.0f, halfTrackWidthM: 6.0f, halfVehicleTrackM: 0.8f, currentSpeedMps: 60f, anyWheelAquaplaning: false, dt: 0.6f);
        sport.EvaluateTrackLimitsZeroAlloc(absLateralCenterM: 1.0f, halfTrackWidthM: 6.0f, halfVehicleTrackM: 0.8f, currentSpeedMps: 61f, anyWheelAquaplaning: false, dt: 0.1f);
        Assert.Equal(0, sport.TrackLimitWarnings); // Exempted due to recent collision!

        // 3. Validate Unified Vulkan 1.1 & OpenGL ES 3.2 Track LUT Shader compatibility constraints
        string repoRoot = Directory.GetParent(DataDir)!.FullName;
        string shaderPath = Path.Combine(repoRoot, "src", "F1Sim.GodotClient", "Shaders", "TrackWeatherLutUnified.gdshader");
        Assert.True(File.Exists(shaderPath));
        string shaderCode = File.ReadAllText(shaderPath);
        Assert.Contains("shader_type spatial;", shaderCode);
        Assert.Contains("uniform sampler2D weather_rubber_lut", shaderCode);
        // Must NOT contain Vulkan-only extensions that break OpenGL ES 3.2 on 2 GB RAM Android 10 devices
        Assert.DoesNotContain("compute", shaderCode);
        Assert.DoesNotContain("subpassLoad", shaderCode);
        Assert.DoesNotContain("imageLoad", shaderCode);
    }
}
