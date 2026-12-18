using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using F1SimCore.Physics.Math;

namespace F1SimCore.Physics.Config;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum HudEraStyle : byte
{
    AnalogChronograph_1950_1988 = 0,
    DigitalLed_1989_2008 = 1,
    ModernOled_2009_2026 = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BrakeMaterialType : byte
{
    HistoricalDrum = 0,
    VentedSteelDisc = 1,
    CarbonCarbonDisc = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GearboxMechanismType : byte
{
    ManualHPattern = 0,
    SemiAutoPaddle = 1,
    SeamlessPaddle = 2
}

public enum ErsMapMode : byte
{
    Recharge = 0,
    Balanced = 1,
    Overtake = 2,
    Hotlap = 3
}

public enum SetupPresetKind : byte
{
    LowDrag_Brianza = 0,
    Balanced_AllRound = 1,
    MaxDownforce_Urban = 2,
    WetWeather_Safe = 3
}

/// <summary>
/// Mandatory literature &amp; telemetry validation targets for each F1 generation (Milliken &amp; Milliken / FIA).
/// Validated automatically in Etapa 1B within +-2% Vmax and +-3% Braking 300-&gt;0 km/h!
/// </summary>
public sealed class ReferenceBenchmarksConfig
{
    public string HistoricalSourceCitation { get; set; } = string.Empty;
    public float TargetVmaxKph { get; set; }
    public float TargetBraking300To0Meters { get; set; }
    public float TargetPeakLateralG { get; set; }
    public float TargetBrianzaLapTimeSec { get; set; }
    public float TargetInterlagosLapTimeSec { get; set; }
    public float TargetMonteCarloLapTimeSec { get; set; }
}

/// <summary>
/// IP-Safe Data-Driven JSON schema for all 12 Formula 1 Eras (1950–2026).
/// </summary>
public sealed class EraPhysicsConfig
{
    public bool FrontWheelDrive { get; set; }
    public string EraId { get; set; } = string.Empty;
    public int EraNumber { get; set; }
    public bool IsSprint2AnchorEra { get; set; }
    public string EraTitlePtBr { get; set; } = string.Empty;
    public int YearStart { get; set; }
    public int YearEnd { get; set; }
    public string IpSafeCarName { get; set; } = string.Empty;
    public string IpSafeTeamInspiration { get; set; } = string.Empty;
    public string HistoricalFichaPtBr { get; set; } = string.Empty;
    public uint PrimaryLiveryHex { get; set; } = 0xD41418;
    public uint SecondaryLiveryHex { get; set; } = 0xF0F2F5;
    public HudEraStyle HudStyle { get; set; }
    public int EngineCylinderCount { get; set; } = 8;

    // Chassis & Mass
    public float DryMassKg { get; set; }
    public float MaxFuelTankKg { get; set; }
    public float DefaultFuelLoadKg { get; set; }
    public float WheelbaseM { get; set; }
    public float FrontTrackM { get; set; }
    public float RearTrackM { get; set; }
    public float FrontWeightDistribution { get; set; }
    public float CgHeightM { get; set; }
    public float InertiaPitchKgM2 { get; set; }
    public float InertiaYawKgM2 { get; set; }
    public float InertiaRollKgM2 { get; set; }
    public float WheelRadiusFrontM { get; set; } = 0.33f;
    public float WheelRadiusRearM { get; set; } = 0.33f;
    public float WheelInertiaFrontKgM2 { get; set; } = 1.05f;
    public float WheelInertiaRearKgM2 { get; set; } = 1.38f;
    public float MaxSteerAngleDeg { get; set; } = 21f;
    public float PlankThicknessM { get; set; } = 0.010f;
    public bool HasTitaniumSkidBlocks { get; set; }

    // Raycast Suspension & Anti-Kerb-Launch Bump-Stop
    public float FrontSpringRateNPerM { get; set; }
    public float RearSpringRateNPerM { get; set; }
    public float SuspensionTravelM { get; set; } = 0.08f;
    public float NominalRideHeightFrontM { get; set; }
    public float NominalRideHeightRearM { get; set; }
    public float StaticCamberFrontRad { get; set; } = -0.052f; // -3.0 deg
    public float StaticCamberRearRad { get; set; } = -0.026f;  // -1.5 deg
    public float SlowBumpNsPerM { get; set; }
    public float FastBumpNsPerM { get; set; }
    public float SlowReboundNsPerM { get; set; }
    public float FastReboundNsPerM { get; set; }
    public float DamperKneeVelocityMps { get; set; } = 0.10f;
    public float FrontArbRateNPerM { get; set; }
    public float RearArbRateNPerM { get; set; }
    public float AntiDiveFraction { get; set; }
    public float AntiSquatFraction { get; set; }
    public bool HasActiveSuspension { get; set; }

    // Aerodynamics & Ground Effect
    public float FrontalAreaM2 { get; set; }
    public float BaseCd { get; set; }
    public float BaseClFront { get; set; }
    public float BaseClRear { get; set; }
    public float GroundEffectPeakMultiplier { get; set; } = 1.0f;
    public float OptimalRideHeightM { get; set; } = 0.032f;
    public float GroundEffectChokeHeightM { get; set; } = 0.014f;
    public bool HasSlidingSkirts { get; set; }
    public float SkirtUnsealHeightM { get; set; } = 0.055f;
    public float PorpoisingSensitivity { get; set; }
    public float DirtyAirDownforceLossMax { get; set; }
    public float SlipstreamDragReductionMax { get; set; } = 0.22f;
    public bool HasDrs { get; set; }
    public float DrsCdReduction { get; set; }
    public float DrsClRearReduction { get; set; }
    public bool HasBlownDiffuser { get; set; }
    public float BlownDiffuserClRearBonus { get; set; }
    public bool Has2026ActiveAeroXZ { get; set; }
    public float ModeXCdReductionFraction { get; set; }
    public float ModeXClReductionFraction { get; set; }

    // Powertrain & Hybrid
    public string EngineLayoutLabel { get; set; } = string.Empty;
    public float IdleRpm { get; set; }
    public float MaxRpm { get; set; }
    public List<float[]> TorqueCurveRpmNm { get; set; } = new();
    public float FlywheelInertiaKgM2 { get; set; } = 0.12f;
    public float EngineBrakingTorqueNm { get; set; } = 82f;
    public bool IsTurbocharged { get; set; }
    public float TurboLagTimeConstantSec { get; set; }
    public float TurboSpoolThresholdRpm { get; set; }
    public float MinBoostBar { get; set; } = 1.0f;
    public float MaxBoostBar { get; set; } = 1.0f;
    public float DefaultBoostBar { get; set; } = 1.0f;
    public bool HasMguH { get; set; }
    public bool HasKers { get; set; }
    public float KersPowerKw { get; set; }
    public float KersMaxEnergyPerLapKj { get; set; }
    public bool HasErsHybrid { get; set; }
    public float MguKPowerKw { get; set; }
    public float BatteryCapacityKj { get; set; }
    public bool Has2026Hybrid5050 { get; set; }
    public bool Has2026ManualOverride { get; set; }
    public float BaseFuelBurnKgPerMinFullThrottle { get; set; }
    public GearboxMechanismType GearboxType { get; set; }
    public float ShiftDurationSec { get; set; }
    public float FinalDriveRatio { get; set; }
    public List<float> GearRatios { get; set; } = new();
    public float ReverseGearRatio { get; set; } = 3.2f;
    public float DiffPreloadNm { get; set; }
    public float DiffPowerLockFraction { get; set; }
    public float DiffCoastLockFraction { get; set; }

    // Brakes & Tires
    public BrakeMaterialType BrakeType { get; set; }
    public float MaxBrakeTorqueFrontNm { get; set; }
    public float MaxBrakeTorqueRearNm { get; set; }
    public float DefaultBrakeBiasFront { get; set; } = 0.58f;
    public float BrakeOptimalTempC { get; set; }
    public float BrakeFadeStartTempC { get; set; }
    public TireCompoundType DefaultTireCompound { get; set; }
    public List<TireCompoundType> AllowedTireCompounds { get; set; } = new();
    public float EraMechanicalGripScale { get; set; } = 1.0f;
    public TireSupplierType TireSupplier { get; set; } = TireSupplierType.Generic;
    public float TireHeatGenerationScale { get; set; } = 1f;
    public float FrontRearThermalBias { get; set; }
    public float TireCoolingDuctEfficiency { get; set; } = 1f;
    public List<string> AllowedSetupParameters { get; set; } = new();

    public ReferenceBenchmarksConfig ReferenceBenchmarks { get; set; } = new();

    /// <summary>
    /// Computes canonical SHA-256 anti-cheat hash of physical coefficients for .f1ghost verification.
    /// </summary>
    public byte[] ComputePhysicsSha256()
    {
        var sb = new StringBuilder(512);
        sb.Append(EraId).Append('|')
          .Append(DryMassKg.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
          .Append(BaseCd.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
          .Append(BaseClFront.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
          .Append(BaseClRear.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
          .Append(GroundEffectPeakMultiplier.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
          .Append(MaxRpm.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
          .Append(EraMechanicalGripScale.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
          .Append(MguKPowerKw.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        // Preserve the canonical byte sequence of legacy neutral configurations.
        if (TireSupplier != TireSupplierType.Generic || TireHeatGenerationScale != 1f ||
            FrontRearThermalBias != 0f || TireCoolingDuctEfficiency != 1f)
            sb.Append(FormattableString.Invariant(
                $"|tires|{(byte)TireSupplier}|{TireHeatGenerationScale:R}|{FrontRearThermalBias:R}|{TireCoolingDuctEfficiency:R}"));
        return SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
    }

    internal EraPhysicsConfig CopyForSeason(List<TireCompoundType> seasonCompounds)
    {
        var copy = (EraPhysicsConfig)MemberwiseClone();
        copy.AllowedSetupParameters = new(AllowedSetupParameters);
        copy.AllowedTireCompounds = seasonCompounds;
        copy.GearRatios = new(GearRatios);
        copy.TorqueCurveRpmNm = TorqueCurveRpmNm.ConvertAll(point => (float[])point.Clone());
        return copy;
    }

    public EraBakedConfig BakeToZeroAllocStruct(bool isOfficialStock = true) =>
        EraBakedConfig.FromDto(this, isOfficialStock);
}

/// <summary>
/// Pure Unmanaged / Value-Type Baked Era Configuration Struct (0 Heap Pointers!).
/// Passed by `in` reference inside the 240 Hz Zero-Allocation physics loop.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct EraBakedConfig
{
    public bool FrontWheelDrive;
    public int EraNumber;
    public int YearStart;
    public int YearEnd;
    public int EngineCylinderCount;
    public HudEraStyle HudStyle;
    public BrakeMaterialType BrakeType;
    public GearboxMechanismType GearboxType;
    public TireCompoundType DefaultTireCompound;
    public bool IsOfficialStock;

    public float DryMassKg;
    public float MaxFuelTankKg;
    public float DefaultFuelLoadKg;
    public float WheelbaseM;
    public float FrontTrackM;
    public float RearTrackM;
    public float FrontWeightDistribution;
    public float CgHeightM;
    public float InertiaPitchKgM2;
    public float InertiaYawKgM2;
    public float InertiaRollKgM2;
    public float WheelRadiusFrontM;
    public float WheelRadiusRearM;
    public float WheelInertiaFrontKgM2;
    public float WheelInertiaRearKgM2;
    public float MaxSteerAngleRad;
    public float PlankThicknessM;
    public bool HasTitaniumSkidBlocks;

    public float FrontSpringRateNPerM;
    public float RearSpringRateNPerM;
    public float SuspensionTravelM;
    public float NominalRideHeightFrontM;
    public float NominalRideHeightRearM;
    public float StaticCamberFrontRad;
    public float StaticCamberRearRad;
    public float SlowBumpNsPerM;
    public float FastBumpNsPerM;
    public float SlowReboundNsPerM;
    public float FastReboundNsPerM;
    public float DamperKneeVelocityMps;
    public float FrontArbRateNPerM;
    public float RearArbRateNPerM;
    public float AntiDiveFraction;
    public float AntiSquatFraction;
    public bool HasActiveSuspension;

    public float FrontalAreaM2;
    public float BaseCd;
    public float BaseClFront;
    public float BaseClRear;
    public float GroundEffectPeakMultiplier;
    public float OptimalRideHeightM;
    public float GroundEffectChokeHeightM;
    public bool HasSlidingSkirts;
    public float SkirtUnsealHeightM;
    public float PorpoisingSensitivity;
    public float DirtyAirDownforceLossMax;
    public float SlipstreamDragReductionMax;
    public bool HasDrs;
    public float DrsCdReduction;
    public float DrsClRearReduction;
    public bool HasBlownDiffuser;
    public float BlownDiffuserClRearBonus;
    public bool Has2026ActiveAeroXZ;
    public float ModeXCdReductionFraction;
    public float ModeXClReductionFraction;

    public float IdleRpm;
    public float MaxRpm;
    public int TorqueCurveCount;
    public TorqueCurveInline16 TorqueCurve;
    public float FlywheelInertiaKgM2;
    public float EngineBrakingTorqueNm;
    public bool IsTurbocharged;
    public float TurboLagTimeConstantSec;
    public float TurboSpoolThresholdRpm;
    public float MinBoostBar;
    public float MaxBoostBar;
    public float DefaultBoostBar;
    public bool HasMguH;
    public bool HasKers;
    public float KersPowerKw;
    public float KersMaxEnergyPerLapKj;
    public bool HasErsHybrid;
    public float MguKPowerKw;
    public float BatteryCapacityKj;
    public bool Has2026Hybrid5050;
    public bool Has2026ManualOverride;
    public float BaseFuelBurnKgPerMinFullThrottle;
    public float ShiftDurationSec;
    public float FinalDriveRatio;
    public int ForwardGearCount;
    public FloatArray10 GearRatios;
    public float ReverseGearRatio;
    public float DiffPreloadNm;
    public float DiffPowerLockFraction;
    public float DiffCoastLockFraction;

    public float MaxBrakeTorqueFrontNm;
    public float MaxBrakeTorqueRearNm;
    public float DefaultBrakeBiasFront;
    public float BrakeOptimalTempC;
    public float BrakeFadeStartTempC;
    public float EraMechanicalGripScale;

    public uint AllowedTireCompoundsMask;
    public TireSupplierType TireSupplier;
    public float TireHeatGenerationScale = 1f;
    public float FrontRearThermalBias;
    public float TireCoolingDuctEfficiency = 1f;

    public EraBakedConfig() { }

    public readonly bool AllowsCompound(TireCompoundType compound) =>
        (uint)compound < (uint)TireCompoundSpec.CompoundCount &&
        (compound == DefaultTireCompound || (AllowedTireCompoundsMask & (1u << (int)compound)) != 0);

    public static EraBakedConfig FromDto(EraPhysicsConfig d, bool isOfficialStock = true)
    {
        static float Bounded(float value, float min, float max, float neutral) =>
            float.IsFinite(value) ? System.Math.Clamp(value, min, max) : neutral;

        var b = new EraBakedConfig
        {
            FrontWheelDrive = d.FrontWheelDrive,
            EraNumber = d.EraNumber,
            YearStart = d.YearStart,
            YearEnd = d.YearEnd,
            EngineCylinderCount = d.EngineCylinderCount,
            HudStyle = d.HudStyle,
            BrakeType = d.BrakeType,
            GearboxType = d.GearboxType,
            DefaultTireCompound = d.DefaultTireCompound,
            IsOfficialStock = isOfficialStock,

            DryMassKg = d.DryMassKg,
            MaxFuelTankKg = d.MaxFuelTankKg,
            DefaultFuelLoadKg = d.DefaultFuelLoadKg,
            WheelbaseM = d.WheelbaseM,
            FrontTrackM = d.FrontTrackM,
            RearTrackM = d.RearTrackM,
            FrontWeightDistribution = d.FrontWeightDistribution,
            CgHeightM = d.CgHeightM,
            InertiaPitchKgM2 = d.InertiaPitchKgM2,
            InertiaYawKgM2 = d.InertiaYawKgM2,
            InertiaRollKgM2 = d.InertiaRollKgM2,
            WheelRadiusFrontM = d.WheelRadiusFrontM,
            WheelRadiusRearM = d.WheelRadiusRearM,
            WheelInertiaFrontKgM2 = d.WheelInertiaFrontKgM2,
            WheelInertiaRearKgM2 = d.WheelInertiaRearKgM2,
            MaxSteerAngleRad = d.MaxSteerAngleDeg * DetMath.Deg2Rad,
            PlankThicknessM = d.PlankThicknessM,
            HasTitaniumSkidBlocks = d.HasTitaniumSkidBlocks,

            FrontSpringRateNPerM = d.FrontSpringRateNPerM,
            RearSpringRateNPerM = d.RearSpringRateNPerM,
            SuspensionTravelM = d.SuspensionTravelM,
            NominalRideHeightFrontM = d.NominalRideHeightFrontM,
            NominalRideHeightRearM = d.NominalRideHeightRearM,
            StaticCamberFrontRad = d.StaticCamberFrontRad,
            StaticCamberRearRad = d.StaticCamberRearRad,
            SlowBumpNsPerM = d.SlowBumpNsPerM,
            FastBumpNsPerM = d.FastBumpNsPerM,
            SlowReboundNsPerM = d.SlowReboundNsPerM,
            FastReboundNsPerM = d.FastReboundNsPerM,
            DamperKneeVelocityMps = d.DamperKneeVelocityMps,
            FrontArbRateNPerM = d.FrontArbRateNPerM,
            RearArbRateNPerM = d.RearArbRateNPerM,
            AntiDiveFraction = d.AntiDiveFraction,
            AntiSquatFraction = d.AntiSquatFraction,
            HasActiveSuspension = d.HasActiveSuspension,

            FrontalAreaM2 = d.FrontalAreaM2,
            BaseCd = d.BaseCd,
            BaseClFront = d.BaseClFront,
            BaseClRear = d.BaseClRear,
            GroundEffectPeakMultiplier = d.GroundEffectPeakMultiplier,
            OptimalRideHeightM = d.OptimalRideHeightM,
            GroundEffectChokeHeightM = d.GroundEffectChokeHeightM,
            HasSlidingSkirts = d.HasSlidingSkirts,
            SkirtUnsealHeightM = d.SkirtUnsealHeightM,
            PorpoisingSensitivity = d.PorpoisingSensitivity,
            DirtyAirDownforceLossMax = d.DirtyAirDownforceLossMax,
            SlipstreamDragReductionMax = d.SlipstreamDragReductionMax,
            HasDrs = d.HasDrs,
            DrsCdReduction = d.DrsCdReduction,
            DrsClRearReduction = d.DrsClRearReduction,
            HasBlownDiffuser = d.HasBlownDiffuser,
            BlownDiffuserClRearBonus = d.BlownDiffuserClRearBonus,
            Has2026ActiveAeroXZ = d.Has2026ActiveAeroXZ,
            ModeXCdReductionFraction = d.ModeXCdReductionFraction,
            ModeXClReductionFraction = d.ModeXClReductionFraction,

            IdleRpm = d.IdleRpm,
            MaxRpm = d.MaxRpm,
            FlywheelInertiaKgM2 = d.FlywheelInertiaKgM2,
            EngineBrakingTorqueNm = d.EngineBrakingTorqueNm,
            IsTurbocharged = d.IsTurbocharged,
            TurboLagTimeConstantSec = d.TurboLagTimeConstantSec,
            TurboSpoolThresholdRpm = d.TurboSpoolThresholdRpm,
            MinBoostBar = d.MinBoostBar,
            MaxBoostBar = d.MaxBoostBar,
            DefaultBoostBar = d.DefaultBoostBar,
            HasMguH = d.HasMguH,
            HasKers = d.HasKers,
            KersPowerKw = d.KersPowerKw,
            KersMaxEnergyPerLapKj = d.KersMaxEnergyPerLapKj,
            HasErsHybrid = d.HasErsHybrid,
            MguKPowerKw = d.MguKPowerKw,
            BatteryCapacityKj = d.BatteryCapacityKj,
            Has2026Hybrid5050 = d.Has2026Hybrid5050,
            Has2026ManualOverride = d.Has2026ManualOverride,
            BaseFuelBurnKgPerMinFullThrottle = d.BaseFuelBurnKgPerMinFullThrottle,
            ShiftDurationSec = d.ShiftDurationSec,
            FinalDriveRatio = d.FinalDriveRatio,
            ReverseGearRatio = d.ReverseGearRatio,
            DiffPreloadNm = d.DiffPreloadNm,
            DiffPowerLockFraction = d.DiffPowerLockFraction,
            DiffCoastLockFraction = d.DiffCoastLockFraction,

            MaxBrakeTorqueFrontNm = d.MaxBrakeTorqueFrontNm,
            MaxBrakeTorqueRearNm = d.MaxBrakeTorqueRearNm,
            DefaultBrakeBiasFront = d.DefaultBrakeBiasFront,
            BrakeOptimalTempC = d.BrakeOptimalTempC,
            BrakeFadeStartTempC = d.BrakeFadeStartTempC,
            EraMechanicalGripScale = d.EraMechanicalGripScale,
            TireSupplier = TireSupplierSpec.Get(d.TireSupplier).Id,
            TireHeatGenerationScale = Bounded(d.TireHeatGenerationScale, 0.80f, 1.22f, 1f),
            FrontRearThermalBias = Bounded(d.FrontRearThermalBias, -0.35f, 0.35f, 0f),
            TireCoolingDuctEfficiency = Bounded(d.TireCoolingDuctEfficiency, 0.82f, 1.18f, 1f)
        };

        foreach (TireCompoundType compound in d.AllowedTireCompounds)
            if ((uint)compound < (uint)TireCompoundSpec.CompoundCount)
                b.AllowedTireCompoundsMask |= 1u << (int)compound;

        int tcCount = System.Math.Min(16, d.TorqueCurveRpmNm.Count);
        b.TorqueCurveCount = tcCount;
        Span<TorqueCurvePoint> tcSpan = b.TorqueCurve;
        for (int i = 0; i < tcCount; i++)
        {
            tcSpan[i] = new TorqueCurvePoint
            {
                Rpm = d.TorqueCurveRpmNm[i][0],
                TorqueNm = d.TorqueCurveRpmNm[i][1]
            };
        }

        int gCount = System.Math.Min(10, d.GearRatios.Count);
        b.ForwardGearCount = gCount;
        Span<float> gSpan = b.GearRatios;
        for (int i = 0; i < gCount; i++)
            gSpan[i] = d.GearRatios[i];

        return b;
    }
}

/// <summary>
/// Pure Value-Type Garage Setup Struct + Quick Presets (Low Drag, Balanced, Max Downforce, Wet).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct GarageSetupStruct
{
    public TireCompoundType Compound;
    public float TirePressureBar;
    public float FuelLoadKg;
    public float BrakeBiasFront;
    public float FinalDriveScale;
    public float SpringStiffnessScale;
    public float ArbBalanceFront;
    public float RideHeightFrontM;
    public float RideHeightRearM;
    public float FrontWingScale;
    public float RearWingScale;
    public float TurboBoostBar;
    public float ActiveSuspTargetFrontM;
    public float ActiveSuspTargetRearM;
    public float DiffPowerLock;
    public float DiffCoastLock;
    public float DiffPreloadNm;
    public ErsMapMode ErsMode;
    public float ActiveAeroZBalance2026;
    public float BrakeTireDuctOpening01 = 0.50f;

    public GarageSetupStruct() { }

    public static GarageSetupStruct CreateDefault(in EraBakedConfig era)
    {
        return new GarageSetupStruct
        {
            Compound = era.DefaultTireCompound,
            TirePressureBar = era.FrontWheelDrive ? 2.4f : era.YearStart < 1970 ? 1.85f : (era.YearStart >= 2022 ? 1.55f : 1.38f),
            FuelLoadKg = era.DefaultFuelLoadKg,
            BrakeBiasFront = era.DefaultBrakeBiasFront,
            FinalDriveScale = 1.0f,
            SpringStiffnessScale = 1.0f,
            ArbBalanceFront = 0.52f,
            RideHeightFrontM = era.NominalRideHeightFrontM,
            RideHeightRearM = era.NominalRideHeightRearM,
            FrontWingScale = 1.0f,
            RearWingScale = 1.0f,
            TurboBoostBar = era.DefaultBoostBar,
            ActiveSuspTargetFrontM = era.NominalRideHeightFrontM,
            ActiveSuspTargetRearM = era.NominalRideHeightRearM,
            DiffPowerLock = era.DiffPowerLockFraction,
            DiffCoastLock = era.DiffCoastLockFraction,
            DiffPreloadNm = era.DiffPreloadNm,
            ErsMode = ErsMapMode.Balanced,
            ActiveAeroZBalance2026 = 1.0f
        };
    }

    public static GarageSetupStruct CreatePreset(in EraBakedConfig era, SetupPresetKind preset)
    {
        GarageSetupStruct s = CreateDefault(in era);
        switch (preset)
        {
            case SetupPresetKind.LowDrag_Brianza:
                s.FrontWingScale = 0.80f;
                s.RearWingScale = 0.78f;
                s.FinalDriveScale = 0.94f; // Longer gears for Brianza/Monza top speed
                break;
            case SetupPresetKind.MaxDownforce_Urban:
                s.FrontWingScale = 1.25f;
                s.RearWingScale = 1.28f;
                s.FinalDriveScale = 1.08f; // Shorter acceleration gears for Monte Carlo
                s.SpringStiffnessScale = 0.92f; // Softer mechanical compliance over street bumps
                break;
            case SetupPresetKind.WetWeather_Safe:
                s.Compound = era.YearStart < 1968 ? TireCompoundType.HistoricalBiasPly : TireCompoundType.ExtremeWet;
                s.FrontWingScale = 1.22f;
                s.RearWingScale = 1.25f;
                s.RideHeightFrontM = era.NominalRideHeightFrontM + 0.008f; // +8mm aquaplaning clearance
                s.RideHeightRearM = era.NominalRideHeightRearM + 0.009f;
                s.SpringStiffnessScale = 0.85f;
                s.BrakeBiasFront = System.Math.Max(0.51f, era.DefaultBrakeBiasFront - 0.03f);
                s.DiffPowerLock = System.Math.Max(0.20f, era.DiffPowerLockFraction - 0.15f);
                break;
        }
        if (era.YearStart >= 2014 || era.FrontWheelDrive) s.FinalDriveScale = 1f;
        if (era.BaseClFront + era.BaseClRear == 0f) s.FrontWingScale = s.RearWingScale = 1f;
        if (era.FrontWheelDrive) s.Compound = TireCompoundType.StreetPerformance;
        return s;
    }
}

public sealed class EraCatalog
{
    public string SchemaVersion { get; set; } = "2.0.0-zero-alloc-ipsafe";
    public List<EraPhysicsConfig> Eras { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    public static EraCatalog LoadFromJson(string json) =>
        JsonSerializer.Deserialize<EraCatalog>(json, JsonOpts)
        ?? throw new InvalidDataException("Failed to parse EraCatalog JSON.");

    public static EraCatalog LoadFromFile(string path) => LoadFromJson(File.ReadAllText(path));
}
