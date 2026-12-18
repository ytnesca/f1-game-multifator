using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;

namespace F1SimCore.Physics.Physics;

public enum HardwareBudgetTier : byte
{
    PcDesktopUltra_240HzAll20 = 0,
    MobileStandard60_240HzPlayer_120HzAi = 1,
    MobileEntry3Gb_30Fps_ReducedGrid = 2,
    MobileUltraLite2Gb_30Fps_6Cars_65Scale = 3
}

public enum TractionAssistLevel : byte
{
    Off = 0,
    Low = 1,
    High = 2
}

[StructLayout(LayoutKind.Sequential)]
public struct AssistSettingsStruct
{
    public TractionAssistLevel TractionControl;
    public bool AntiLockBrakes;
    public bool AutoGearbox;
    public bool AutoErsAndActiveAero;
    public bool PredictiveTouchCounterSteer;
    public bool DynamicRacingLine3D;

    public static AssistSettingsStruct ProAuthentic => default;

    public static AssistSettingsStruct AccessibleMobile => new()
    {
        TractionControl = TractionAssistLevel.Low,
        AntiLockBrakes = true,
        AutoGearbox = true,
        AutoErsAndActiveAero = true,
        PredictiveTouchCounterSteer = true,
        DynamicRacingLine3D = true
    };
}

[StructLayout(LayoutKind.Sequential)]
public struct DriverCommandStruct
{
    public float SteerMinus1To1;
    public float Throttle01;
    public float Brake01;
    public float ManualClutchDisengage01; // 0 = engaged, 0.42..0.58 = bite point, 1 = pedal depressed
    public bool UpshiftEdge;
    public bool DownshiftEdge;
    public bool AeroLowDragRequested;
    public bool OvertakeOrKersHeld;
    public bool PitLimiterActive;
}

[StructLayout(LayoutKind.Sequential)]
public struct FfbSignalStruct
{
    public float ColumnTorqueMinus1To1;
    public float KerbRumble01;
    public float FlatSpotVibration01;
    public float UndersteerDrop01;
}

[StructLayout(LayoutKind.Sequential)]
public struct RenderPoseSnapshot
{
    public Vec3 Position;
    public Quat Orientation;
    public float SteerWheelAngleRad;
    public FloatArray4 WheelSpinRad;
    public FloatArray4 SuspCompressionM;

    public static RenderPoseSnapshot Interpolate(in RenderPoseSnapshot a, in RenderPoseSnapshot b, float alpha)
    {
        float t = System.Math.Clamp(alpha, 0f, 1f);
        RenderPoseSnapshot r = new()
        {
            Position = Vec3.Lerp(in a.Position, in b.Position, t),
            Orientation = Quat.Slerp(in a.Orientation, in b.Orientation, t),
            SteerWheelAngleRad = DetMath.Lerp(a.SteerWheelAngleRad, b.SteerWheelAngleRad, t)
        };
        ReadOnlySpan<float> sa = a.WheelSpinRad, sb = b.WheelSpinRad;
        ReadOnlySpan<float> ca = a.SuspCompressionM, cb = b.SuspCompressionM;
        Span<float> sr = r.WheelSpinRad, cr = r.SuspCompressionM;
        for (int i = 0; i < 4; i++)
        {
            sr[i] = DetMath.Lerp(sa[i], sb[i], t);
            cr[i] = DetMath.Lerp(ca[i], cb[i], t);
        }
        return r;
    }
}

/// <summary>
/// Pure Unmanaged / Value-Type 6-DOF Vehicle State (0 Reference Types, 0 GC Pressure!).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct VehiclePhysicsState
{
    public int CarId;
    public int EraIndex;
    public bool IsPlayerControlled;

    public GarageSetupStruct Setup;
    public AssistSettingsStruct Assists;
    public FfbCarProfile FfbProfile;

    public Vec3 Position;
    public Quat Orientation;
    public Vec3 LinearVelocityWorld;
    public Vec3 AngularVelocityBody;

    public WheelArray4 Wheels;
    public PowertrainRuntimeStruct Powertrain;
    public SuspensionStepOutput LastSuspension;
    public AeroStepOutput LastAero;
    public FfbSignalStruct LastFfb;
    public VehicleSportingState Sporting;
    public PorpoisingDetector Porpoising;

    public float ForwardSpeedMps;
    public float LateralSpeedMps;
    public float VerticalHeaveVelMps;
    public float LongitudinalG;
    public float LateralG;
    public float SteerWheelAngleRad;
    public float EffectiveTrackGripCoeff;
    public float CollisionDamage01;
    public float CollisionRecoverySec;

    public DamageSimulationMode DamageMode;
    public VehicleDamageState Damage;
    public ComponentHealthState Components;
    public PitStopRuntimeState PitStop;
    public uint FailureSeed;
    public uint FailureTick; // 240 Hz timebase, including 120 Hz AI
    public float FailureSeverity01;
    public bool IsRetiredDnf;

    public float SplineDistanceM;
    public int CurrentLap;
    public float CurrentLapTimeSec;
    public float BestLapTimeSec;
    public float LastLapDeltaSec;

    public RenderPoseSnapshot PrevPose;
    public RenderPoseSnapshot CurrPose;

    public readonly float SpeedKph => ForwardSpeedMps * 3.6f;

    public static VehiclePhysicsState Create(
        int carId,
        int eraIndex,
        in EraBakedConfig era,
        bool isPlayer,
        in GarageSetupStruct setup,
        in AssistSettingsStruct assists)
    {
        var st = new VehiclePhysicsState
        {
            CarId = carId,
            DamageMode = DamageSimulationMode.Simulation,
            Damage = new VehicleDamageState { ChassisIntegrity01 = 1f },
            FailureSeed = 0xF1_2026u,
            EraIndex = eraIndex,
            IsPlayerControlled = isPlayer,
            Setup = setup,
            Assists = assists,
            FfbProfile = FfbCarProfile.Default,
            Orientation = Quat.Identity,
            CurrentLap = 1,
            EffectiveTrackGripCoeff = 1.0f
        };

        st.Powertrain = new PowertrainRuntimeStruct
        {
            EngineRpm = era.IdleRpm * 1.15f,
            CurrentGear = 1,
            PendingGear = 1,
            ClutchEngagement01 = 1f,
            CurrentBoostBar = era.IsTurbocharged ? era.MinBoostBar : 1f,
            FuelRemainingKg = setup.FuelLoadKg,
            BatteryEnergyKj = era.HasKers
                ? era.KersMaxEnergyPerLapKj
                : ((era.HasErsHybrid || era.Has2026Hybrid5050) ? era.BatteryCapacityKj * 0.85f : 0f),
            OilPressureBar = 5.0f,
            CoolantTempC = 86f,
            OilTempC = 98f,
            IntakeAirTempC = 24f,
            ErsTempC = era.HasKers || era.HasErsHybrid || era.Has2026Hybrid5050 ? 45f : 0f,
            ThermalPowerScale01 = 1f,
            CoolingEfficiency01 = 1f
        };

        float zF = (1f - era.FrontWeightDistribution) * era.WheelbaseM;
        float zR = -era.FrontWeightDistribution * era.WheelbaseM;
        float xF = 0.5f * era.FrontTrackM;
        float xR = 0.5f * era.RearTrackM;
        float yM = -era.CgHeightM;

        ref readonly TireCompoundSpec comp = ref TireCompoundSpec.Get(setup.Compound);
        float warmTireC = 0.5f * (comp.OptTempMinC + comp.OptTempMaxC);
        float initBrakeC = era.BrakeType == BrakeMaterialType.CarbonCarbonDisc ? 440f : 130f;

        Span<WheelCornerStruct> ws = st.Wheels;
        ws[0].MountLocalPos = new Vec3(-xF, yM, zF);
        ws[1].MountLocalPos = new Vec3(+xF, yM, zF);
        ws[2].MountLocalPos = new Vec3(-xR, yM, zR);
        ws[3].MountLocalPos = new Vec3(+xR, yM, zR);

        for (int i = 0; i < 4; i++)
        {
            ws[i].SurfaceTempC = warmTireC;
            ws[i].CarcassTempC = warmTireC - 2f;
            ws[i].ThermalGripMult = 1f;
            ws[i].BrakeTempC = initBrakeC;
            ws[i].BrakeEfficiency01 = 1f;
        }

        st.CapturePose(out st.PrevPose);
        st.CurrPose = st.PrevPose;
        return st;
    }

    public void PlaceOnTrack(
        in EraBakedConfig era,
        in TrackBakedLookup track,
        in WeatherTrackLutState weather,
        float splineDistM,
        float lateralOffsetM,
        float initialSpeedMps)
    {
        track.EvaluateAtDistance(splineDistM, out SplineBakedPoint pt);
        float yaw = MathF.Atan2(pt.ForwardTangent.X, pt.ForwardTangent.Z);
        float pitch = -MathF.Asin(System.Math.Clamp(pt.ForwardTangent.Y, -0.5f, 0.5f));
        Orientation = Quat.FromEulerRad(pitch, yaw, -pt.BankingRad);

        Vec3 baseWorld = pt.CenterPos + pt.RightVec * lateralOffsetM;
        track.QueryGroundZeroAlloc(in baseWorld, in weather, out GroundHitStruct gHit);
        float avgRideH = 0.5f * (Setup.RideHeightFrontM + Setup.RideHeightRearM);

        Position = new Vec3(baseWorld.X, gHit.GroundHeightY + era.CgHeightM + avgRideH, baseWorld.Z);
        Vec3 fwd = Orientation.Rotate(in Vec3.Forward);
        LinearVelocityWorld = fwd * initialSpeedMps;
        AngularVelocityBody = Vec3.Zero;
        ForwardSpeedMps = initialSpeedMps;
        SplineDistanceM = pt.DistanceM;

        Span<WheelCornerStruct> ws = Wheels;
        for (int i = 0; i < 4; i++)
        {
            ws[i].OmegaRadS = initialSpeedMps / (i < 2 ? era.WheelRadiusFrontM : era.WheelRadiusRearM);
            ws[i].HasPrevSample = false;
        }

        if (initialSpeedMps > 5f)
        {
            float rOmega = initialSpeedMps / (era.FrontWheelDrive ? era.WheelRadiusFrontM : era.WheelRadiusRearM);
            ReadOnlySpan<float> gears = era.GearRatios;
            int chosen = 1;
            for (int g = 0; g < era.ForwardGearCount; g++)
            {
                float rpm = rOmega * gears[g] * era.FinalDriveRatio * Setup.FinalDriveScale * DetMath.RadSToRpm;
                chosen = g + 1;
                if (rpm < era.MaxRpm * 0.90f) break;
            }
            Powertrain.CurrentGear = chosen;
            Powertrain.PendingGear = chosen;
            Powertrain.EngineRpm = System.Math.Clamp(
                rOmega * gears[chosen - 1] * era.FinalDriveRatio * Setup.FinalDriveScale * DetMath.RadSToRpm,
                era.IdleRpm,
                era.MaxRpm * 0.96f);
        }

        CapturePose(out PrevPose);
        CurrPose = PrevPose;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CapturePose(out RenderPoseSnapshot snap)
    {
        snap = new RenderPoseSnapshot
        {
            Position = Position,
            Orientation = Orientation,
            SteerWheelAngleRad = SteerWheelAngleRad
        };
        ReadOnlySpan<WheelCornerStruct> ws = Wheels;
        Span<float> sp = snap.WheelSpinRad;
        Span<float> cp = snap.SuspCompressionM;
        for (int i = 0; i < 4; i++)
        {
            sp[i] = ws[i].SpinAngleRad;
            cp[i] = ws[i].CompressionM;
        }
    }
}

/// <summary>
/// Deterministic 120 Hz / 240 Hz Zero-Allocation Simulation World Runner.
/// Supports up to 20 cars using identical physics math across PC, Mobile 60 FPS, Entry 3 GB, and Ultra-Lite 2 GB RAM!
/// </summary>
public static class ZeroAllocPhysicsWorld
{
    public const int OuterTickHz = 120;
    public const float OuterDt = 1.0f / OuterTickHz;
    public const float SubStep240Dt = 1.0f / 240.0f;

    /// <summary>
    /// Advances the entire grid by one 120 Hz tick (executing 2x 240 Hz sub-steps on Player and all PC cars,
    /// or 240 Hz on Player + 120 Hz on AI cars in Mobile profiles) with STRICT 0 BYTES HEAP ALLOCATION!
    /// </summary>
    public static void StepWorld120HzZeroAlloc(
        Span<VehiclePhysicsState> vehicles,
        ReadOnlySpan<EraBakedConfig> eraCatalogBaked,
        ReadOnlySpan<DriverCommandStruct> commands,
        ref TrackBakedLookup track,
        ref WeatherTrackLutState weather,
        ref RaceRulesState raceRules,
        ref StaticReplayRingBuffer replayRing,
        HardwareBudgetTier hardwareTier)
    {
        raceRules.StepZeroAlloc(OuterDt);
        weather.StepEnvironmentZeroAlloc(OuterDt);

        int carCount = vehicles.Length;
        for (int i = 0; i < carCount; i++)
        {
            vehicles[i].PrevPose = vehicles[i].CurrPose;
        }

        // Stack-allocated inter-car wake gap cache (max 32 cars on stack -> 0 bytes on Heap!)
        Span<float> gapAheadSec = stackalloc float[32];
        Span<float> wakeAlign01 = stackalloc float[32];
        int cappedCount = System.Math.Min(carCount, 32);
        Span<DriverCommandStruct> executed = stackalloc DriverCommandStruct[cappedCount];

        for (int i = 0; i < cappedCount; i++)
        {
            ComputeWakeAheadZeroAlloc(i, vehicles[..cappedCount], track.TotalLengthMeters, out gapAheadSec[i], out wakeAlign01[i]);
        }

        for (int i = 0; i < cappedCount; i++)
        {
            ref VehiclePhysicsState car = ref vehicles[i];
            ref readonly EraBakedConfig era = ref eraCatalogBaked[car.EraIndex];
            DriverCommandStruct cmd = commands[i];

            // Standing-start jump-start & hold logic
            if (raceRules.StartPhase != StartSequencePhase.LightsOutRacing)
            {
                if (cmd.ManualClutchDisengage01 < 0.35f && cmd.Throttle01 > 0.30f && cmd.Brake01 < 0.20f)
                {
                    // Manual clutch released early while 5 red lights are still on -> Jump Start Penalty!
                    car.Sporting.JumpStartPenalized = true;
                    car.Sporting.AccumulatedTimePenaltySec = MathF.Max(car.Sporting.AccumulatedTimePenaltySec, 5.0f);
                }
                else
                {
                    cmd.Brake01 = 1.0f;
                    cmd.Throttle01 = MathF.Min(cmd.Throttle01, 0.75f);
                }
            }

            car.CollisionRecoverySec = MathF.Max(0f, car.CollisionRecoverySec - OuterDt);
            cmd.Throttle01 *= 1f - 0.40f * car.CollisionDamage01;
            executed[i] = cmd;

            // Adaptive Frequency Scaling:
            // - PC Desktop: 240 Hz sub-stepping for ALL 20 cars
            // - Mobile Standard (60 FPS): 240 Hz sub-stepping for Player car + 120 Hz for 19 AI cars
            // - Mobile Entry / Ultra-Lite (2 GB RAM): 240 Hz for Player (or 120 Hz economy) + 120 Hz for AI
            int subSteps = (hardwareTier == HardwareBudgetTier.PcDesktopUltra_240HzAll20 || car.IsPlayerControlled)
                ? 2
                : 1;
            float subDt = OuterDt / subSteps;

            for (int sub = 0; sub < subSteps; sub++)
            {
                StepSingleVehicleZeroAlloc(
                    ref car,
                    in era,
                    cmd,
                    ref track,
                    ref weather,
                    in raceRules,
                    gapAheadSec[i],
                    wakeAlign01[i],
                    subDt);
                // Clear one-shot shift edges after first substep
                cmd.UpshiftEdge = false;
                cmd.DownshiftEdge = false;
            }
        }

        // Resolve the full field at the common 120 Hz boundary, before publishing
        // poses or recording the player's post-impact speed.
        VehicleContacts.ResolveGrid(vehicles[..cappedCount], eraCatalogBaked);
        VehicleContacts.ResolveTrackBarriers(vehicles[..cappedCount], eraCatalogBaked, in track);
        for (int i = 0; i < cappedCount; i++)
        {
            ref VehiclePhysicsState car = ref vehicles[i];
            DriverCommandStruct cmd = executed[i];
            car.CapturePose(out car.CurrPose);

            // Record Player Car into the 7.78 MB Pre-Allocated 90-Minute Ring Buffer (0 Heap Bytes!)
            if (car.IsPlayerControlled)
            {
                byte flags = 0;
                if (car.LastAero.DrsActive || car.LastAero.Mode2026 == ActiveAero2026Mode.ModeX_StraightLowDrag) flags |= 1;
                if (car.Powertrain.ManualOverride2026Active || car.Powertrain.ElectricPowerKw > 10f) flags |= 2;
                if (cmd.PitLimiterActive || car.PitStop.Phase != PitStopPhase.None) flags |= 4;
                if (car.Porpoising.IsPorpoisingActive) flags |= 8;

                byte clutchNib = (byte)System.Math.Clamp((int)(cmd.ManualClutchDisengage01 * 15f), 0, 15);
                byte gearNib = (byte)System.Math.Clamp(car.Powertrain.CurrentGear + 2, 0, 15);

                ReplayTickSample12B sample = new()
                {
                    SteerQuantized = (short)System.Math.Clamp((int)(cmd.SteerMinus1To1 * 32767f), -32767, 32767),
                    ThrottleQuantized = (byte)System.Math.Clamp((int)(cmd.Throttle01 * 255f), 0, 255),
                    BrakeQuantized = (byte)System.Math.Clamp((int)(cmd.Brake01 * 255f), 0, 255),
                    ClutchAndGearPacked = (byte)((clutchNib << 4) | gearNib),
                    FlagsPacked = flags,
                    SpeedDeciKph = (ushort)System.Math.Clamp((int)(MathF.Max(0f, car.SpeedKph) * 10f), 0, 65535),
                    SplineDistanceM = car.SplineDistanceM
                };
                replayRing.PushZeroAlloc(in sample);
            }
        }
    }

    public static void StepSingleVehicleZeroAlloc(
        ref VehiclePhysicsState car,
        in EraBakedConfig era,
        DriverCommandStruct cmd,
        ref TrackBakedLookup track,
        ref WeatherTrackLutState weather,
        in RaceRulesState raceRules,
        float gapAheadSec,
        float wakeAlign01,
        float subDt)
    {
        if (PitStopExecutionSystem.StepZeroAlloc(ref car, in era, in track, in weather, cmd.PitLimiterActive, subDt))
            return;

        ref readonly TireCompoundSpec comp = ref TireCompoundSpec.Get(car.Setup.Compound);
        Span<WheelCornerStruct> ws = car.Wheels;
        float mass = era.DryMassKg + car.Powertrain.FuelRemainingKg;

        int driven = era.FrontWheelDrive ? 0 : 2;
        float driveSlip = MathF.Max(ws[driven].SlipRatio, ws[driven + 1].SlipRatio);

        VehicleFailures.Advance(ref car, in era, cmd.Throttle01, subDt);
        if (car.IsRetiredDnf)
        {
            cmd.Throttle01 = 0f;
            cmd.UpshiftEdge = cmd.DownshiftEdge = false;
        }
        int topGear = era.ForwardGearCount - (car.Components.Has(MechanicalFailureFlags.GearboxMissingGears) ? 1 : 0);

        // Manual or Auto Gear Shifts
        if (cmd.UpshiftEdge && car.Powertrain.CurrentGear < topGear && car.Powertrain.ShiftCutTimerSec <= 0f)
        {
            RequestShiftZeroAlloc(in era, ref car.Powertrain, car.Powertrain.CurrentGear + 1);
        }
        else if (cmd.DownshiftEdge && car.Powertrain.CurrentGear > 1 && car.Powertrain.ShiftCutTimerSec <= 0f)
        {
            RequestShiftZeroAlloc(in era, ref car.Powertrain, car.Powertrain.CurrentGear - 1);
        }

        if (!car.IsRetiredDnf && car.Assists.AutoGearbox && car.Powertrain.ShiftCutTimerSec <= 0f)
        {
            if (car.Powertrain.CurrentGear >= 1 &&
                car.Powertrain.CurrentGear < topGear &&
                car.Powertrain.EngineRpm >= era.MaxRpm * 0.942f &&
                cmd.Throttle01 > 0.45f &&
                (driveSlip < 0.32f || car.Powertrain.EngineRpm >= era.MaxRpm * 0.985f))
            {
                RequestShiftZeroAlloc(in era, ref car.Powertrain, car.Powertrain.CurrentGear + 1);
            }
            else if (car.Powertrain.CurrentGear > 1 &&
                     car.Powertrain.EngineRpm <= MathF.Max(era.IdleRpm * 1.45f, era.MaxRpm * 0.60f) &&
                     (cmd.Brake01 > 0.15f || cmd.Throttle01 < 0.55f))
            {
                RequestShiftZeroAlloc(in era, ref car.Powertrain, car.Powertrain.CurrentGear - 1);
            }
        }

        Vec3 velLocal = car.Orientation.InverseRotate(in car.LinearVelocityWorld);
        car.ForwardSpeedMps = velLocal.Z;
        car.LateralSpeedMps = velLocal.X;
        car.VerticalHeaveVelMps = car.LinearVelocityWorld.Y;

        // Optional Predictive Counter-Steer Glass-Touch Stabilization Assist
        float steerInput = System.Math.Clamp(cmd.SteerMinus1To1, -1f, 1f);
        if (car.Assists.PredictiveTouchCounterSteer && car.ForwardSpeedMps > 8f)
        {
            float slipBody = MathF.Atan2(car.LateralSpeedMps, car.ForwardSpeedMps);
            steerInput = System.Math.Clamp(steerInput + slipBody * 0.55f - car.AngularVelocityBody.Y * 0.08f, -1f, 1f);
        }
        ref readonly VehicleDamageState damage = ref car.Damage;
        ReadOnlySpan<float> bent = damage.SuspensionDamage01;
        float pull = 0.035f * (bent[1] - bent[0]) + 0.012f * (bent[3] - bent[2]);
        if (!damage.FrontWingDetached)
            pull += 0.018f * (damage.FrontWingRightDamage01 - damage.FrontWingLeftDamage01)
                * DetMath.SmoothStep(5f, 60f, MathF.Abs(car.ForwardSpeedMps));
        if (car.Components.Has(MechanicalFailureFlags.HydraulicSteeringHeavy)) steerInput *= 0.55f;
        car.SteerWheelAngleRad = System.Math.Clamp(steerInput * era.MaxSteerAngleRad + pull,
            -era.MaxSteerAngleRad, era.MaxSteerAngleRad);

        car.Orientation.ToEulerRad(out float pitchRad, out _, out float rollRad);

        // 1. Multi-Point Raycast Suspension + Anti-Bug Sausage Kerb Solver
        ZeroAllocVehicleSolvers.SolveSuspensionAntiKerb(
            in era,
            in car.Setup,
            in track,
            in weather,
            in car.Position,
            in car.Orientation,
            in car.LinearVelocityWorld,
            rollRad,
            ws[0].FxN + ws[1].FxN,
            ws[2].FxN + ws[3].FxN,
            mass,
            subDt,
            ws,
            in damage,
            out car.LastSuspension);

        // 2. Dynamic Era Aerodynamics (Venturi Suction, Skirt Stall, Porpoising Choke, Dirty Air, DRS, 2026 X/Z)
        bool yellowNoAero = raceRules.ActiveFlag is FlagSignal.YellowLocalized or FlagSignal.SafetyCar or FlagSignal.RedSessionStopped;
        bool inDrsZone = !yellowNoAero && track.IsInActiveAeroZone(car.SplineDistanceM, is2026ModeX: false) && (gapAheadSec <= 1.0f || gapAheadSec >= 90f);
        bool inModeXZone = !yellowNoAero && track.IsInActiveAeroZone(car.SplineDistanceM, is2026ModeX: true);
        bool brakingOrHighG = cmd.Brake01 > 0.10f || MathF.Abs(car.LateralG) > 1.85f || MathF.Abs(steerInput) > 0.22f;

        bool aeroOpenReq = !car.IsRetiredDnf && !car.Components.Has(MechanicalFailureFlags.DrsOrActiveAeroStuck)
            && (cmd.AeroLowDragRequested || (car.Assists.AutoErsAndActiveAero && !brakingOrHighG));
        bool overtakeReq = cmd.OvertakeOrKersHeld || (car.Assists.AutoErsAndActiveAero && !brakingOrHighG && cmd.Throttle01 > 0.88f && gapAheadSec <= 1.1f);

        ZeroAllocVehicleSolvers.SolveEraAerodynamics(
            in era,
            in car.Setup,
            car.LastAero.IsVenturiSeparated,
            MathF.Max(0f, car.ForwardSpeedMps),
            car.LateralSpeedMps,
            car.LastSuspension.FrontRideHeightM,
            car.LastSuspension.RearRideHeightM,
            car.LastSuspension.MaxKerbBumpHeightM,
            pitchRad,
            rollRad,
            cmd.Throttle01,
            car.Powertrain.EngineRpm,
            gapAheadSec,
            wakeAlign01,
            drsPermitted: aeroOpenReq && inDrsZone,
            modeX2026Permitted: aeroOpenReq && inModeXZone,
            brakingOrHighCornering: brakingOrHighG,
            weather.AltitudeMeters,
            weather.AmbientTempC,
            in damage,
            out car.LastAero);

        // Update Mathematical Porpoising Oscillation Detector (Zero False Positives)
        car.Porpoising.UpdateSampleZeroAlloc(
            car.SpeedKph,
            car.LastSuspension.RearRideHeightM,
            car.VerticalHeaveVelMps,
            car.LastAero.IsAeroChoked,
            car.LastSuspension.AnyOnKerb,
            cmd.Brake01 > 0.08f,
            subDt);

        // 3. Modular TC & ABS Assists + Powertrain / Hybrid / Differential / Thermal Brakes
        float tcStrength = car.Assists.TractionControl switch
        {
            TractionAssistLevel.Low => 0.45f,
            TractionAssistLevel.High => 0.80f,
            _ => 0f
        };
        float tcScale = 1f;
        if (tcStrength > 0.01f)
        {
            float thresh = comp.PeakSlipRatio * (1.35f - 0.35f * tcStrength);
            if (driveSlip > thresh)
            {
                float cut = tcStrength * System.Math.Clamp(((driveSlip - thresh) / comp.PeakSlipRatio) * 1.45f, 0f, 0.92f);
                tcScale = System.Math.Clamp(1f - cut, 0.08f, 1f);
            }
        }

        FloatArray4 absScales = default;
        Span<float> absSpan = absScales;
        for (int i = 0; i < 4; i++)
        {
            if (!car.Assists.AntiLockBrakes)
            {
                absSpan[i] = 1f;
                continue;
            }
            float negSlip = -ws[i].SlipRatio;
            float thresh = comp.PeakSlipRatio * 1.12f;
            absSpan[i] = negSlip <= thresh
                ? 1f
                : System.Math.Clamp(1f - 0.85f * System.Math.Clamp(((negSlip - thresh) / comp.PeakSlipRatio) * 1.65f, 0f, 0.95f), 0.05f, 1f);
        }

        ZeroAllocVehicleSolvers.SolvePowertrainAndBrakes(
            in era,
            in car.Setup,
            ref car.Powertrain,
            ref car.Sporting.MechanicalGearboxClutchWear01,
            out car.Sporting.AntiStallEngaged,
            car.Assists.AutoGearbox,
            cmd.Throttle01,
            cmd.Brake01,
            cmd.ManualClutchDisengage01,
            in absScales,
            tcScale,
            overtakeReq,
            gapAheadSec,
            cmd.PitLimiterActive,
            MathF.Abs(car.ForwardSpeedMps),
            ws,
            weather.AmbientTempC,
            subDt,
            car.LastAero.DirtyAirLoss01,
            wakeAlign01,
            weather.AltitudeMeters,
            in damage,
            in car.Components,
            car.IsRetiredDnf,
            car.FailureTick,
            out float driveLeft,
            out float driveRight,
            out FloatArray4 brakeTorques);
        VehicleFailures.UpdateThermalStatus(ref car);

        // 4. Pacejka Tire Forces & 6-DOF Rigid Body Accumulation
        Vec3 gravWorld = new(0f, -DetMath.Gravity * mass, 0f);
        Vec3 gravLocal = car.Orientation.InverseRotate(in gravWorld);
        Vec3 netForceLocal = gravLocal;
        Vec3 netTorqueBody = Vec3.Zero;

        float zFront = (1f - era.FrontWeightDistribution) * era.WheelbaseM;
        float zRear = -era.FrontWeightDistribution * era.WheelbaseM;
        Vec3 fAeroF = new(0f, -car.LastAero.FrontDownforceN, 0f);
        Vec3 fAeroR = new(0f, -car.LastAero.RearDownforceN, 0f);
        float dragSign = car.ForwardSpeedMps >= 0f ? -1f : 1f;
        Vec3 fDrag = new(0f, 0f, dragSign * (car.LastAero.DragForceN + car.LastSuspension.PlankScrapeDragN));

        netForceLocal += fAeroF + fAeroR + fDrag;
        Vec3 armF = new(0f, 0f, zFront);
        Vec3 armR = new(0f, 0f, zRear);
        Vec3 armD = new(0f, 0.12f, 0f);
        netTorqueBody += Vec3.Cross(in armF, in fAeroF) + Vec3.Cross(in armR, in fAeroR) + Vec3.Cross(in armD, in fDrag);

        ReadOnlySpan<float> bSpan = brakeTorques;
        float gravelDecelMax = 0f;
        bool anyAqua = false;
        float gripSum = 0f;

        for (int i = 0; i < 4; i++)
        {
            ref WheelCornerStruct w = ref ws[i];
            bool isFront = i < 2;
            float steer = isFront ? car.SteerWheelAngleRad : 0f;
            if (isFront && MathF.Abs(steer) > 0.02f)
            {
                bool inner = (steer > 0f && i == 1) || (steer < 0f && i == 0);
                steer *= inner ? 1.08f : 0.94f;
            }

            // Toe-out at the damaged corner, including rear suspension.
            steer += ((i & 1) == 0 ? -0.06f : 0.06f) * bent[i];
            Vec3 wFwd = new(MathF.Sin(steer), 0f, MathF.Cos(steer));
            Vec3 wRight = new(MathF.Cos(steer), 0f, -MathF.Sin(steer));
            Vec3 vPatch = velLocal + Vec3.Cross(in car.AngularVelocityBody, in w.MountLocalPos);

            float vxW = Vec3.Dot(in vPatch, in wRight);
            float vzW = Vec3.Dot(in vPatch, in wFwd);
            float drvT = i == driven ? driveLeft : (i == driven + 1 ? driveRight : 0f);

            // The ground sample is rebuilt on each suspension step. Scale both the
            // force envelope and rolling torque before integrating wheel speed.
            if ((car.Components.TirePunctureMask & (1 << i)) != 0)
            {
                w.LastGroundHit.FrictionMultiplier *= 0.18f;
                w.LastGroundHit.RollingDragMultiplier *= 9f;
            }
            ZeroAllocVehicleSolvers.SolvePacejkaThermalWheel(
                in era,
                in car.Setup,
                in comp,
                ref w,
                isFront ? era.WheelRadiusFrontM : era.WheelRadiusRearM,
                isFront ? era.WheelInertiaFrontKgM2 : era.WheelInertiaRearKgM2,
                vxW,
                vzW,
                drvT,
                bSpan[i],
                weather.AmbientTempC,
                weather.TrackTempC,
                subDt);

            // Publish a puncture on the very step the tread reaches its limit.
            if (w.Wear01 >= 1f && car.DamageMode != DamageSimulationMode.Off &&
                (car.Components.TirePunctureMask & (1 << i)) == 0)
            {
                car.Components.TirePunctureMask |= (byte)(1 << i);
                VehicleFailures.UpdateStatus(ref car);
            }
            if (w.IsAquaplaning) anyAqua = true;
            gripSum += w.LastGroundHit.FrictionMultiplier * w.ThermalGripMult;

            if (w.IsGrounded)
            {
                Vec3 fTire = new Vec3(0f, w.NormalLoadFzN, 0f) + wFwd * w.FxN + wRight * w.FyN;
                netForceLocal += fTire;
                netTorqueBody += Vec3.Cross(in w.MountLocalPos, in fTire);
                if (w.LastGroundHit.GravelSinkDecelMps2 > gravelDecelMax)
                    gravelDecelMax = w.LastGroundHit.GravelSinkDecelMps2;
            }
        }
        car.EffectiveTrackGripCoeff = gripSum * 0.25f;

        if (gravelDecelMax > 0.1f && car.LinearVelocityWorld.LengthSquared > 0.25f)
            netForceLocal -= velLocal.Normalized() * (gravelDecelMax * mass);

        if (car.LastSuspension.PlankBottoming)
        {
            float minRH = MathF.Min(car.LastSuspension.FrontRideHeightM, car.LastSuspension.RearRideHeightM);
            float pen = MathF.Max(0f, era.PlankThicknessM - minRH);
            netForceLocal += new Vec3(0f, pen * 700000f - MathF.Min(0f, velLocal.Y) * 32000f, 0f);
        }

        // 5. Symplectic Semi-Implicit 6-DOF Integration
        Vec3 accelLocal = netForceLocal / mass;
        Vec3 nonGravLocal = (netForceLocal - gravLocal) / mass;
        car.LongitudinalG = nonGravLocal.Z / DetMath.Gravity;
        car.LateralG = nonGravLocal.X / DetMath.Gravity;

        car.LinearVelocityWorld += car.Orientation.Rotate(in accelLocal) * subDt;
        car.Position += car.LinearVelocityWorld * subDt;

        float ix = MathF.Max(120f, era.InertiaPitchKgM2);
        float iy = MathF.Max(150f, era.InertiaYawKgM2);
        float iz = MathF.Max(65f, era.InertiaRollKgM2);
        Vec3 iOm = new(ix * car.AngularVelocityBody.X, iy * car.AngularVelocityBody.Y, iz * car.AngularVelocityBody.Z);
        Vec3 gyro = Vec3.Cross(in car.AngularVelocityBody, in iOm);
        Vec3 rotDamp = new(car.AngularVelocityBody.X * ix * 1.45f, car.AngularVelocityBody.Y * iy * 0.90f, car.AngularVelocityBody.Z * iz * 1.85f);

        Vec3 alpha = new(
            (netTorqueBody.X - gyro.X - rotDamp.X) / ix,
            (netTorqueBody.Y - gyro.Y - rotDamp.Y) / iy,
            (netTorqueBody.Z - gyro.Z - rotDamp.Z) / iz);
        car.AngularVelocityBody += alpha * subDt;
        car.Orientation = car.Orientation.IntegrateBodyAngularVelocity(in car.AngularVelocityBody, subDt);

        // 6. Track Progress, Weather LUT Dry-Groove Update, Fair Track Limits & Detachable Boards
        car.CurrentLapTimeSec += subDt;
        track.QueryGroundZeroAlloc(in car.Position, in weather, out GroundHitStruct centerHit);

        if (!track.IsFlatProvingGround && track.TotalLengthMeters > 50f)
        {
            if (centerHit.Surface == SurfaceKind.RubberedRacingLine)
            {
                weather.RecordCarPassageOnRacingLineZeroAlloc(centerHit.SplineDistanceM / track.TotalLengthMeters, MathF.Max(0f, car.ForwardSpeedMps), subDt);
            }

            car.Sporting.EvaluateTrackLimitsZeroAlloc(
                MathF.Abs(centerHit.SignedLateralOffsetM),
                centerHit.HalfTrackWidthM,
                0.5f * era.FrontTrackM,
                MathF.Max(0f, car.ForwardSpeedMps),
                anyAqua,
                subDt);

            UpdateLapProgress(ref car, in era, in track, centerHit.SplineDistanceM);
            track.UpdateBoardsAndCheckCollisionZeroAlloc(in car.Position, in car.LinearVelocityWorld, 0.5f * era.FrontTrackM, subDt);
        }
        else
        {
            car.SplineDistanceM = centerHit.SplineDistanceM;
        }

        // 7. Force Feedback Computation (Mz Pneumatic Trail + Kerb Texture + Flat-Spots + FFBProfile)
        float rawMz = (ws[0].MzNm + ws[1].MzNm) * car.FfbProfile.PneumaticTrailScale;
        float normTorque = System.Math.Clamp(rawMz / 165f, -1f, 1f);
        if (MathF.Abs(car.FfbProfile.SteeringGamma - 1f) > 0.02f)
            normTorque = MathF.Sign(normTorque) * MathF.Pow(MathF.Abs(normTorque), car.FfbProfile.SteeringGamma);

        float avgFrontSlip = 0.5f * (MathF.Abs(ws[0].SlipAngleRad) + MathF.Abs(ws[1].SlipAngleRad));
        car.LastFfb = new FfbSignalStruct
        {
            ColumnTorqueMinus1To1 = System.Math.Clamp(normTorque * car.FfbProfile.MasterGain, -1f, 1f),
            KerbRumble01 = System.Math.Clamp((car.LastSuspension.MaxKerbImpulseN / 9500f) * car.FfbProfile.KerbTextureGain, 0f, 1f),
            FlatSpotVibration01 = System.Math.Clamp(MathF.Max(ws[0].FlatSpot01, ws[1].FlatSpot01) * (MathF.Abs(ws[0].OmegaRadS) / 140f) * car.FfbProfile.FlatSpotGain, 0f, 1f),
            UndersteerDrop01 = avgFrontSlip > comp.PeakSlipAngleRad
                ? System.Math.Clamp((avgFrontSlip - comp.PeakSlipAngleRad) / comp.PeakSlipAngleRad, 0f, 1f)
                : 0f
        };
    }

    // The pit lane may cross the timing line, even while braking to a halt.
    internal static void UpdateLapProgress(ref VehiclePhysicsState car, in EraBakedConfig era,
        in TrackBakedLookup track, float newS, bool guidedPitLane = false)
    {
        float prevS = car.SplineDistanceM;
        if (prevS > track.TotalLengthMeters * 0.85f && newS < track.TotalLengthMeters * 0.15f && (guidedPitLane || car.ForwardSpeedMps > 5f))
        {
            if (car.CurrentLapTimeSec > 20f)
            {
                float officialLap = car.CurrentLapTimeSec + car.Sporting.AccumulatedTimePenaltySec;
                if (car.BestLapTimeSec <= 0.001f || officialLap < car.BestLapTimeSec)
                {
                    car.LastLapDeltaSec = car.BestLapTimeSec > 0.001f ? (officialLap - car.BestLapTimeSec) : 0f;
                    car.BestLapTimeSec = officialLap;
                }
                else
                {
                    car.LastLapDeltaSec = officialLap - car.BestLapTimeSec;
                }
                car.Sporting.AccumulatedTimePenaltySec = 0f;
            }
            car.CurrentLap++;
            car.CurrentLapTimeSec = 0f;
            car.Powertrain.KersUsedThisLapKj = 0f;
            if (era.HasKers)
                car.Powertrain.BatteryEnergyKj = MathF.Min(era.KersMaxEnergyPerLapKj, car.Powertrain.BatteryEnergyKj + 140f);
        }
        car.SplineDistanceM = newS;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void RequestShiftZeroAlloc(in EraBakedConfig era, ref PowertrainRuntimeStruct pt, int targetGear)
    {
        int clamped = System.Math.Clamp(targetGear, -1, era.ForwardGearCount);
        if (clamped == pt.CurrentGear || pt.ShiftCutTimerSec > 0f) return;
        pt.PendingGear = clamped;
        pt.ShiftCutTimerSec = MathF.Max(0.004f, era.ShiftDurationSec);
        if (pt.ShiftCutTimerSec <= 0.012f)
            pt.CurrentGear = clamped;
    }

    private static void ComputeWakeAheadZeroAlloc(
        int idx,
        ReadOnlySpan<VehiclePhysicsState> cars,
        float trackLenM,
        out float gapSec,
        out float wakeAlign01)
    {
        gapSec = 99f;
        wakeAlign01 = 0f;
        if (cars.Length <= 1 || trackLenM <= 1f) return;

        ref readonly VehiclePhysicsState ego = ref cars[idx];
        float bestD = float.MaxValue;
        int bestJ = -1;

        for (int j = 0; j < cars.Length; j++)
        {
            if (j == idx || cars[j].PitStop.Phase != PitStopPhase.None) continue;
            float d = cars[j].SplineDistanceM - ego.SplineDistanceM;
            if (d < 0f) d += trackLenM;
            if (d > 2.2f && d < bestD) { bestD = d; bestJ = j; }
        }

        if (bestJ < 0 || bestD > 180f) return;
        gapSec = bestD / MathF.Max(15f, ego.ForwardSpeedMps);
        float dist3D = (cars[bestJ].Position - ego.Position).Length;
        float latErr = MathF.Sqrt(MathF.Max(0f, dist3D * dist3D - bestD * bestD));
        wakeAlign01 = System.Math.Clamp(1f - latErr / 3.2f, 0f, 1f);
    }

    /// <summary>
    /// 100% Zero-Allocation Physics-Based AI Driver Solver for up to 20 Cars (uses exact same physics solver!).
    /// </summary>
    public static void ComputeAiCommandZeroAlloc(
        in VehiclePhysicsState car,
        in EraBakedConfig era,
        in TrackBakedLookup track,
        in RaceRulesState rules,
        float skillFactor01,
        float gapAheadSec,
        out DriverCommandStruct cmd)
    {
        ref readonly TireCompoundSpec comp = ref TireCompoundSpec.Get(car.Setup.Compound);
        ReadOnlySpan<WheelCornerStruct> ws = car.Wheels;

        int driven = era.FrontWheelDrive ? 0 : 2;
        float driveSlip = MathF.Max(ws[driven].SlipRatio, ws[driven + 1].SlipRatio);
        float sNow = car.SplineDistanceM;
        float vNow = MathF.Max(0f, car.ForwardSpeedMps);
        float lookM = System.Math.Clamp(11f + 0.42f * vNow, 12f, 48f);

        track.EvaluateAtDistance(sNow + lookM, out SplineBakedPoint targetPt);
        float desiredLatM = targetPt.RacingLineLateralM;
        if (gapAheadSec < 0.85f && vNow > 25f)
        {
            float passSign = desiredLatM >= 0f ? -1f : 1f;
            desiredLatM = System.Math.Clamp(desiredLatM + passSign * 2.7f, -0.38f * targetPt.TrackWidthM, 0.38f * targetPt.TrackWidthM);
        }

        Vec3 aimWorld = targetPt.CenterPos + targetPt.RightVec * desiredLatM;
        Vec3 aimLocal = car.Orientation.InverseRotate(aimWorld - car.Position);
        float headAng = MathF.Atan2(aimLocal.X, MathF.Max(1f, aimLocal.Z));
        float sideslip = vNow > 4f ? MathF.Atan2(car.LateralSpeedMps, vNow) : 0f;
        float rawSteer = headAng * 1.35f + sideslip * 0.65f - car.AngularVelocityBody.Y * 0.14f;
        float steerNorm = System.Math.Clamp(rawSteer / MathF.Max(0.15f, era.MaxSteerAngleRad), -1f, 1f);

        float baseMu = comp.BaseMuLat * era.EraMechanicalGripScale * car.EffectiveTrackGripCoeff * skillFactor01;
        float mass = era.DryMassKg + car.Powertrain.FuelRemainingKg;
        float aeroK = 0.5f * 1.18f * era.FrontalAreaM2 * (era.BaseClFront + era.BaseClRear) * MathF.Max(1f, era.GroundEffectPeakMultiplier * 0.85f);

        float maxReqBrake = 0f;
        float minCornerV = 400f;

        for (int probeM = 12; probeM <= 320; probeM += 16)
        {
            track.EvaluateAtDistance(sNow + probeM, out SplineBakedPoint pr);
            float absC = MathF.Abs(pr.SignedCurvatureInvM);
            if (absC < 1e-4f) continue;

            float rM = 1f / absC;
            float denom = (mass / rM) - baseMu * aeroK;
            float vMaxC = denom <= 0.05f ? 115f : MathF.Sqrt((baseMu * mass * DetMath.Gravity) / denom);
            if (probeM <= 30) minCornerV = MathF.Min(minCornerV, vMaxC);

            if (vNow > vMaxC)
            {
                float vAvg = 0.5f * (vNow + vMaxC);
                float dfG = (aeroK * vAvg * vAvg) / (mass * DetMath.Gravity);
                float decel = DetMath.Gravity * baseMu * (0.94f + 0.70f * dfG) * (era.BrakeType == BrakeMaterialType.HistoricalDrum ? 0.80f : 0.96f);
                float needD = (vNow * vNow - vMaxC * vMaxC) / (2f * MathF.Max(5.5f, decel));
                if (needD >= probeM - 8f)
                    maxReqBrake = MathF.Max(maxReqBrake, System.Math.Clamp(needD / MathF.Max(8f, probeM), 0f, 1f));
            }
        }

        for (int z = 0; z < track.BrakingZones.Length; z++)
        {
            float dEntry = track.BrakingZones[z].EntryDistanceM - sNow;
            if (dEntry < 0f) dEntry += track.TotalLengthMeters;
            if (dEntry > 0f && dEntry <= 315f)
            {
                float eraScale = DetMath.Lerp(0.68f, 1.02f, DetMath.InverseLerp(1950f, 2026f, era.YearEnd));
                float vApex = track.BrakingZones[z].ModernApexSpeedMps * eraScale * skillFactor01;
                if (vNow > vApex + 2f)
                {
                    float vAvg = 0.5f * (vNow + vApex);
                    float dfG = (aeroK * vAvg * vAvg) / (mass * DetMath.Gravity);
                    float decel = DetMath.Gravity * baseMu * (0.94f + 0.68f * dfG);
                    float needD = (vNow * vNow - vApex * vApex) / (2f * MathF.Max(5.5f, decel));
                    if (needD >= dEntry - 6f)
                        maxReqBrake = MathF.Max(maxReqBrake, System.Math.Clamp(needD / MathF.Max(6f, dEntry), 0f, 1f));
                }
            }
        }

        // Respect Safety Car target speed delta when Safety Car is deployed
        if (rules.ActiveFlag == FlagSignal.SafetyCar && vNow > rules.SafetyCarTargetDeltaSpeedMps)
            maxReqBrake = MathF.Max(maxReqBrake, 0.35f);

        float trailCap = System.Math.Clamp(1.12f - 0.55f * MathF.Abs(steerNorm), 0.25f, 1f);
        float brakeCmd = MathF.Min(maxReqBrake, maxReqBrake > 0.85f ? 1f : trailCap);
        float throtCmd = 0f;

        if (brakeCmd < 0.05f)
        {
            throtCmd = vNow > minCornerV * 1.04f ? 0.22f : System.Math.Clamp(1.08f - 0.55f * MathF.Abs(steerNorm), 0.25f, 1f);
            if (driveSlip > comp.PeakSlipRatio * 0.82f)
            {
                float ex = (driveSlip - comp.PeakSlipRatio * 0.82f) / comp.PeakSlipRatio;
                throtCmd *= System.Math.Clamp(1f - ex * 1.85f, 0.08f, 1f);
            }
        }

        if (car.CollisionRecoverySec > 0f)
        {
            // Recover through the same steering/brake inputs as a human. The
            // chassis keeps its post-impact velocity, including any induced yaw.
            float recovery = MathF.Min(1f, car.CollisionRecoverySec * 5f);
            steerNorm = System.Math.Clamp(steerNorm + recovery *
                (0.65f * sideslip - 0.25f * car.AngularVelocityBody.Y), -1f, 1f);
            throtCmd *= 1f - recovery;
            if (vNow > 5f) brakeCmd = MathF.Max(brakeCmd, recovery * 0.32f);
        }

        bool up = false, down = false;
        if (car.Powertrain.ShiftCutTimerSec <= 0f)
        {
            if (car.Powertrain.CurrentGear < era.ForwardGearCount && car.Powertrain.EngineRpm >= era.MaxRpm * 0.96f && throtCmd > 0.35f && driveSlip < 0.28f)
                up = true;
            else if (car.Powertrain.CurrentGear > 1 && car.Powertrain.EngineRpm <= MathF.Max(era.IdleRpm * 1.45f, era.MaxRpm * 0.59f) && brakeCmd > 0.15f)
                down = true;
        }

        bool straight = MathF.Abs(steerNorm) < 0.14f && brakeCmd < 0.02f;
        cmd = new DriverCommandStruct
        {
            SteerMinus1To1 = steerNorm,
            Throttle01 = throtCmd,
            Brake01 = brakeCmd,
            ManualClutchDisengage01 = rules.StartPhase != StartSequencePhase.LightsOutRacing ? 0.50f : 0f, // Holds optimal bite point on grid!
            UpshiftEdge = up,
            DownshiftEdge = down,
            AeroLowDragRequested = straight,
            OvertakeOrKersHeld = straight && throtCmd > 0.88f && vNow > 36f,
            PitLimiterActive = false
        };
    }
}
