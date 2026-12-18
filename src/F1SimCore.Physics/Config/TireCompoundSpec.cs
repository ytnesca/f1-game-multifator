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
    StreetPerformance = 8,
    // Append only. These IDs are shared with replays, network packets and the 32-bit mask.
    GroovedSoft = 9,
    GroovedHard = 10,
    Supersoft = 11,
    Ultrasoft = 12,
    Hypersoft = 13,
    Superhard = 14,
    PirelliC1 = 15,
    PirelliC2 = 16,
    PirelliC3 = 17,
    PirelliC4 = 18,
    PirelliC5 = 19
}

// Append only. The byte value identifies the manufacturer in replays and on the wire.
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TireSupplierType : byte
{
    Generic = 0,
    Pirelli = 1,
    Goodyear = 2,
    Bridgestone = 3,
    Michelin = 4,
    Dunlop = 5,
    Firestone = 6,
    Englebert = 7,
    Continental = 8,
    Avon = 9
}

/// <summary>Estimated construction effects relative to the selected compound.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TireSupplierSpec
{
    public readonly TireSupplierType Id;
    public readonly float DryGripScale;
    public readonly float WetGripScale;
    public readonly float WarmupRateScale;
    public readonly float ThermalWindowWidthScale;
    public readonly float WearRateScale;
    public readonly float CliffSharpnessScale;
    public readonly uint BrandAccentHex; // 0xRRGGBB, independent of the compound sidewall

    private TireSupplierSpec(TireSupplierType id, float dry, float wet, float warmup, float window,
        float wear, float cliff, uint accent)
    {
        Id = id;
        DryGripScale = dry;
        WetGripScale = wet;
        WarmupRateScale = warmup;
        ThermalWindowWidthScale = window;
        WearRateScale = wear;
        CliffSharpnessScale = cliff;
        BrandAccentHex = accent;
    }

    private static readonly TireSupplierSpec[] Table =
    {
        // Supplier                      dry    wet    heat   width  wear   cliff  accent
        new(TireSupplierType.Generic,     1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 1.00f, 0xAAAAAA),
        new(TireSupplierType.Pirelli,     1.02f, 1.00f, 1.00f, 0.90f, 1.00f, 1.12f, 0xE30613),
        new(TireSupplierType.Goodyear,    1.00f, 1.01f, 1.00f, 1.08f, 0.97f, 0.92f, 0xFFDD00),
        new(TireSupplierType.Bridgestone, 1.00f, 1.05f, 1.07f, 1.04f, 1.00f, 1.00f, 0xFFFFFF),
        new(TireSupplierType.Michelin,    1.03f, 0.96f, 0.96f, 0.98f, 0.95f, 0.96f, 0x0055A4),
        new(TireSupplierType.Dunlop,      1.00f, 1.02f, 0.92f, 1.10f, 0.90f, 0.85f, 0xFFCC00),
        new(TireSupplierType.Firestone,   1.01f, 0.99f, 0.94f, 1.08f, 0.92f, 0.85f, 0xCD202C),
        new(TireSupplierType.Englebert,   0.98f, 0.99f, 0.88f, 1.12f, 0.86f, 0.85f, 0xF3E9CE),
        new(TireSupplierType.Continental, 1.00f, 1.01f, 0.91f, 1.09f, 0.88f, 0.85f, 0xFFA500),
        new(TireSupplierType.Avon,        0.99f, 1.00f, 0.90f, 1.11f, 0.89f, 0.85f, 0xDB3238)
    };

    public static int SupplierCount => Table.Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref readonly TireSupplierSpec Get(TireSupplierType id) =>
        ref Table[(uint)id < (uint)Table.Length ? (int)id : 0];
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

    // Dry longitudinal grooves only. Rain tread is identified separately.
    public readonly byte GrooveCount;
    public readonly bool IsWetWeather;
    public readonly uint SidewallColorHex; // 0xRRGGBB, use the named role's colour for a weekend triad.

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
        GrooveCount = id is TireCompoundType.Grooved1998_2008 or TireCompoundType.GroovedSoft
            or TireCompoundType.GroovedHard ? (byte)4 : (byte)0;
        IsWetWeather = id is TireCompoundType.Intermediate or TireCompoundType.ExtremeWet;
        SidewallColorHex = id switch
        {
            TireCompoundType.GroovedSoft or TireCompoundType.Soft or TireCompoundType.Supersoft
                or TireCompoundType.PirelliC4 or TireCompoundType.PirelliC5 => 0xFF0000,
            TireCompoundType.Medium or TireCompoundType.PirelliC3 => 0xFFFF00,
            TireCompoundType.Ultrasoft => 0x800080,
            TireCompoundType.Hypersoft => 0xFF69B4,
            TireCompoundType.Superhard => 0xFF8000,
            TireCompoundType.Intermediate => 0x00C000,
            TireCompoundType.ExtremeWet => 0x0066FF,
            _ => 0xFFFFFF
        };
    }

    private static readonly TireCompoundSpec[] Table =
    {
        // 0: HistoricalBiasPly (1950–1967 narrow cross-ply diagonal tires: gentle progressive slip angle ~13 deg)
        new(TireCompoundType.HistoricalBiasPly,
            1.12f, 6.8f, 1.28f, -0.45f, 0.180f,
            1.15f, 5.4f, 1.25f, -0.55f, 0.225f, 0.12f,
            0.044f, 5.2f, 1.80f, 55f, 92f, 0.10f, 0.16f, 0.0055f, 2.5f, 0.012f),

        // 1: WideSlickClassic (1968–1982 in annual profiles)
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
            0.032f, 8.4f, 1.90f, 30f, 68f, 0.08f, 0.22f, 0.0030f, 3.40f, 0.012f),

        // 9–10: Option and Prime bracket the legacy grooved tyre (ID 2).
        new(TireCompoundType.GroovedSoft,
            1.59f, 12.1f, 1.57f, 0.10f, 0.108f,
            1.62f, 10.8f, 1.46f, -0.20f, 0.131f, 0.26f,
            0.035f, 10.0f, 2.15f, 84f, 109f, 0.17f, 0.24f, 0.0130f, 0.90f, 0.014f) { CliffStart01 = 0.74f },
        new(TireCompoundType.GroovedHard,
            1.49f, 11.5f, 1.53f, 0.06f, 0.116f,
            1.50f, 10.0f, 1.42f, -0.16f, 0.139f, 0.24f,
            0.033f, 9.6f, 2.15f, 92f, 121f, 0.20f, 0.20f, 0.0080f, 0.90f, 0.013f) { CliffStart01 = 0.82f },

        // 11–14: additional slicks for the named ranges through 2018.
        new(TireCompoundType.Supersoft,
            1.86f, 13.8f, 1.64f, 0.16f, 0.098f,
            1.90f, 12.1f, 1.50f, -0.26f, 0.123f, 0.35f,
            0.036f, 10.7f, 2.20f, 86f, 106f, 0.18f, 0.26f, 0.0175f, 0.20f, 0.0155f) { CliffStart01 = 0.73f },
        new(TireCompoundType.Ultrasoft,
            1.90f, 14.1f, 1.66f, 0.17f, 0.096f,
            1.94f, 12.4f, 1.52f, -0.27f, 0.121f, 0.36f,
            0.037f, 10.9f, 2.20f, 82f, 102f, 0.17f, 0.28f, 0.0210f, 0.20f, 0.016f) { CliffStart01 = 0.70f },
        new(TireCompoundType.Hypersoft,
            1.94f, 14.4f, 1.68f, 0.18f, 0.094f,
            1.98f, 12.7f, 1.54f, -0.28f, 0.119f, 0.37f,
            0.037f, 11.1f, 2.20f, 78f, 98f, 0.16f, 0.30f, 0.0250f, 0.20f, 0.0165f) { CliffStart01 = 0.67f },
        new(TireCompoundType.Superhard,
            1.58f, 11.7f, 1.52f, 0.09f, 0.112f,
            1.60f, 10.2f, 1.40f, -0.14f, 0.137f, 0.29f,
            0.033f, 9.3f, 2.10f, 106f, 132f, 0.23f, 0.16f, 0.0050f, 0.20f, 0.0125f) { CliffStart01 = 0.86f },

        // 15–19: model estimates anchored to Hard / Medium / Soft at C1 / C3 / C5.
        new(TireCompoundType.PirelliC1,
            1.62f, 12.0f, 1.54f, 0.10f, 0.110f,
            1.64f, 10.5f, 1.42f, -0.15f, 0.135f, 0.30f,
            0.034f, 9.5f, 2.10f, 102f, 128f, 0.22f, 0.18f, 0.0062f, 0.20f, 0.013f) { CliffStart01 = 0.84f },
        new(TireCompoundType.PirelliC2,
            1.67f, 12.4f, 1.56f, 0.11f, 0.108f,
            1.70f, 10.9f, 1.44f, -0.18f, 0.133f, 0.31f,
            0.0345f, 9.8f, 2.15f, 98f, 123f, 0.21f, 0.20f, 0.0077f, 0.20f, 0.0135f) { CliffStart01 = 0.81f },
        new(TireCompoundType.PirelliC3,
            1.72f, 12.8f, 1.58f, 0.12f, 0.105f,
            1.75f, 11.2f, 1.45f, -0.20f, 0.130f, 0.32f,
            0.035f, 10.0f, 2.20f, 95f, 118f, 0.20f, 0.22f, 0.0095f, 0.20f, 0.014f) { CliffStart01 = 0.78f },
        new(TireCompoundType.PirelliC4,
            1.77f, 13.2f, 1.60f, 0.14f, 0.103f,
            1.81f, 11.5f, 1.47f, -0.23f, 0.128f, 0.33f,
            0.0355f, 10.3f, 2.20f, 92f, 114f, 0.20f, 0.23f, 0.0118f, 0.20f, 0.0145f) { CliffStart01 = 0.75f },
        new(TireCompoundType.PirelliC5,
            1.82f, 13.5f, 1.62f, 0.15f, 0.100f,
            1.86f, 11.8f, 1.48f, -0.25f, 0.125f, 0.34f,
            0.036f, 10.5f, 2.20f, 90f, 110f, 0.20f, 0.24f, 0.0145f, 0.20f, 0.015f) { CliffStart01 = 0.72f }
    };

    public static int CompoundCount => Table.Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref readonly TireCompoundSpec Get(TireCompoundType id) => ref Table[(int)id];

    /// <summary>Assign consecutive C compounds to the white, yellow and red weekend roles.</summary>
    public static void ResolvePirelliWeekendTriad(float trackAbrasion01, out TireCompoundType hard,
        out TireCompoundType medium, out TireCompoundType soft)
    {
        hard = trackAbrasion01 switch
        {
            >= 2f / 3f => TireCompoundType.PirelliC1,
            < 1f / 3f => TireCompoundType.PirelliC3,
            _ => TireCompoundType.PirelliC2
        };
        medium = hard + 1;
        soft = hard + 2;
    }
}
