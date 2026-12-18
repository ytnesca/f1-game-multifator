using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace F1SimCore.Physics.Config;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TireCompoundType : byte
{
    HistoricalBiasPly = 0,
    WideSlickClassic = 1,
    Grooved1998_2008 = 2,
    Soft = 3,
    Medium = 4,
    Hard = 5,
    Intermediate = 6,
    ExtremeWet = 7,
    StreetPerformance = 8
}

/// <summary>
/// Pure value-type Pacejka '96 &amp; Two-Layer Thermal parameters (Zero-Allocation lookup by byte enum).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TireCompoundSpec
{
    public readonly TireCompoundType Id;
    public readonly float ReferenceLoadN;
    public readonly float LoadSensitivityFactor;

    // Pacejka Longitudinal Fx
    public readonly float BaseMuLong;
    public readonly float Bx;
    public readonly float Cx;
    public readonly float Ex;
    public readonly float PeakSlipRatio;

    // Pacejka Lateral Fy & Dynamic Camber Thrust
    public readonly float BaseMuLat;
    public readonly float By;
    public readonly float Cy;
    public readonly float Ey;
    public readonly float PeakSlipAngleRad;
    public readonly float CamberStiffnessPerRad;

    // Self-Aligning Moment Mz (Force Feedback)
    public readonly float PneumaticTrailMaxM;
    public readonly float Bt;
    public readonly float Ct;

    // Two-Layer Thermal Model (Surface vs. Carcass)
    public readonly float OptTempMinC;
    public readonly float OptTempMaxC;
    public readonly float ColdGripLossMax;
    public readonly float OverheatGripLossMax;
    public readonly float SurfaceThermalMassJPerC;
    public readonly float CarcassThermalMassJPerC;
    public readonly float ConductanceSurfToCarcassWPerC;

    // Wear & Aquaplaning Drainage
    public readonly float WearRatePerMJ;
    public float CliffStart01 { get; init; } = 0.78f;
    public readonly float WaterDrainageCapMm;
    public readonly float RollingResistance;

    public TireCompoundSpec(
        TireCompoundType id,
        float baseMuLong, float bx, float cx, float ex, float peakSlipRatio,
        float baseMuLat, float by, float cy, float ey, float peakSlipAngleRad, float camberStiff,
        float trailM, float bt, float ct,
        float optMinC, float optMaxC, float coldLoss, float hotLoss,
        float wearPerMJ, float waterMm, float rollRes)
    {
        Id = id;
        ReferenceLoadN = 4000f;
        LoadSensitivityFactor = 0.082f;
        BaseMuLong = baseMuLong; Bx = bx; Cx = cx; Ex = ex; PeakSlipRatio = peakSlipRatio;
        BaseMuLat = baseMuLat; By = by; Cy = cy; Ey = ey; PeakSlipAngleRad = peakSlipAngleRad;
        CamberStiffnessPerRad = camberStiff;
        PneumaticTrailMaxM = trailM; Bt = bt; Ct = ct;
        OptTempMinC = optMinC; OptTempMaxC = optMaxC;
        ColdGripLossMax = coldLoss; OverheatGripLossMax = hotLoss;
        SurfaceThermalMassJPerC = 1950f;
        CarcassThermalMassJPerC = 7800f;
        ConductanceSurfToCarcassWPerC = 96f;
        WearRatePerMJ = wearPerMJ;
        WaterDrainageCapMm = waterMm;
        RollingResistance = rollRes;
    }

    private static readonly TireCompoundSpec[] Table =
    {
        // 0: HistoricalBiasPly (1950–1967 narrow cross-ply diagonal tires: gentle progressive slip angle ~13 deg)
        new(TireCompoundType.HistoricalBiasPly,
            1.12f, 6.8f, 1.28f, -0.45f, 0.180f,
            1.15f, 5.4f, 1.25f, -0.55f, 0.225f, 0.12f,
            0.044f, 5.2f, 1.80f, 55f, 92f, 0.10f, 0.16f, 0.0055f, 2.5f, 0.012f),

        // 1: WideSlickClassic (1968–1997 wide bias/radial slicks)
        new(TireCompoundType.WideSlickClassic,
            1.68f, 11.8f, 1.54f, 0.08f, 0.112f,
            1.72f, 10.4f, 1.44f, -0.22f, 0.138f, 0.28f,
            0.037f, 9.4f, 2.10f, 82f, 110f, 0.16f, 0.20f, 0.0105f, 0.25f, 0.014f),

        // 2: Grooved1998_2008 (4 longitudinal dry grooves per FIA 1998–2008 regulations)
        new(TireCompoundType.Grooved1998_2008,
            1.54f, 11.8f, 1.55f, 0.08f, 0.112f,
            1.56f, 10.4f, 1.44f, -0.18f, 0.135f, 0.25f,
            0.034f, 9.8f, 2.15f, 88f, 115f, 0.18f, 0.22f, 0.0105f, 0.90f, 0.0135f),

        // 3: Soft Slick (C5 Red)
        new(TireCompoundType.Soft,
            1.82f, 13.5f, 1.62f, 0.15f, 0.100f,
            1.86f, 11.8f, 1.48f, -0.25f, 0.125f, 0.34f,
            0.036f, 10.5f, 2.20f, 90f, 110f, 0.20f, 0.24f, 0.0145f, 0.20f, 0.015f),

        // 4: Medium Slick (C3 Yellow)
        new(TireCompoundType.Medium,
            1.72f, 12.8f, 1.58f, 0.12f, 0.105f,
            1.75f, 11.2f, 1.45f, -0.20f, 0.130f, 0.32f,
            0.035f, 10.0f, 2.20f, 95f, 118f, 0.20f, 0.22f, 0.0095f, 0.20f, 0.014f),

        // 5: Hard Slick (C1 White)
        new(TireCompoundType.Hard,
            1.62f, 12.0f, 1.54f, 0.10f, 0.110f,
            1.64f, 10.5f, 1.42f, -0.15f, 0.135f, 0.30f,
            0.034f, 9.5f, 2.10f, 102f, 128f, 0.22f, 0.18f, 0.0062f, 0.20f, 0.013f),

        // 6: Intermediate (Green)
        new(TireCompoundType.Intermediate,
            1.46f, 10.5f, 1.48f, 0.05f, 0.125f,
            1.48f, 9.4f, 1.38f, -0.10f, 0.150f, 0.22f,
            0.038f, 8.5f, 2.00f, 55f, 85f, 0.14f, 0.26f, 0.0170f, 3.20f, 0.016f),

        // 7: ExtremeWet (Blue Full Wet)
        new(TireCompoundType.ExtremeWet,
            1.32f, 9.2f, 1.42f, 0.00f, 0.140f,
            1.34f, 8.2f, 1.34f, -0.05f, 0.165f, 0.18f,
            0.040f, 7.8f, 1.95f, 38f, 68f, 0.12f, 0.28f, 0.0210f, 8.50f, 0.018f),

        // Road summer tyre, effective friction and thermal window at touring pressures.
        new(TireCompoundType.StreetPerformance,
            1.02f, 10.8f, 1.48f, 0.10f, 0.130f,
            1.04f, 8.5f, 1.34f, -0.10f, 0.155f, 0.12f,
            0.032f, 8.4f, 1.90f, 30f, 68f, 0.08f, 0.22f, 0.0030f, 3.40f, 0.012f)
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref readonly TireCompoundSpec Get(TireCompoundType id) => ref Table[(int)id];
}
