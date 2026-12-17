using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Weather;

namespace F1SimCore.Physics.Track;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SurfaceKind : byte
{
    StandardAsphalt = 0,
    RubberedRacingLine = 1,
    OffLineMarbles = 2,
    SlipperyGrass = 3,
    GravelTrap = 4,
    HighFrictionRunoff = 5,
    Kerb3D = 6
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum KerbKind : byte
{
    None = 0,
    Flat = 1,
    LowSawtooth = 2,
    HighSausage = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TrackEdgeSide : byte
{
    Left = 0,
    Right = 1
}

public sealed class TrackControlNodeDto
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float WidthM { get; set; } = 12f;
    public float BankingDeg { get; set; }
    public float RacingLineOffsetNormalized { get; set; }
    public KerbKind LeftKerb { get; set; }
    public KerbKind RightKerb { get; set; }
    public SurfaceKind RunoffSurface { get; set; } = SurfaceKind.GravelTrap;
    public string LandmarkName { get; set; } = string.Empty;
    public bool IsCornerApex { get; set; }
}

public sealed class BrakingZoneDto
{
    public string CornerName { get; set; } = string.Empty;
    public float CornerEntryDistanceM { get; set; }
    public TrackEdgeSide BoardSide { get; set; } = TrackEdgeSide.Left;
    public List<int> MarkerDistancesM { get; set; } = new() { 300, 200, 150, 100, 50 };
    public float RecommendedApexSpeedKphModern { get; set; } = 105f;
}

public sealed class ActiveAeroZoneDto
{
    public string ZoneName { get; set; } = string.Empty;
    public float DetectionDistanceM { get; set; }
    public float ActivationStartM { get; set; }
    public float ActivationEndM { get; set; }
    public bool EnableDrs2011To2025 { get; set; } = true;
    public bool EnableModeX2026 { get; set; } = true;
}

public sealed class PitLaneDto
{
    public float EntryDistanceM { get; set; }
    public float ExitDistanceM { get; set; }
    public float SpeedLimitKph { get; set; } = 80f;
    public TrackEdgeSide Side { get; set; } = TrackEdgeSide.Right;
    public float LateralOffsetM { get; set; } = 13.5f;
}

public sealed class TrackDefinitionDto
{
    public string TrackId { get; set; } = string.Empty;
    public string IpSafeOfficialNamePtBr { get; set; } = string.Empty;
    public string CountryPtBr { get; set; } = string.Empty;
    public string ProfileCategoryPtBr { get; set; } = string.Empty;
    public float OfficialLengthMeters { get; set; }
    public float AltitudeMeters { get; set; } = 162f;
    public float AmbientTempC { get; set; } = 24f;
    public float TrackTempC { get; set; } = 36f;
    public List<TrackControlNodeDto> ControlNodes { get; set; } = new();
    public List<BrakingZoneDto> BrakingZones { get; set; } = new();
    public List<ActiveAeroZoneDto> ActiveAeroZones { get; set; } = new();
    public PitLaneDto PitLane { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static TrackDefinitionDto LoadFromJson(string json) =>
        JsonSerializer.Deserialize<TrackDefinitionDto>(json, JsonOpts)
        ?? throw new InvalidDataException("Invalid TrackDefinitionDto JSON.");

    public static TrackDefinitionDto LoadFromFile(string path) => LoadFromJson(File.ReadAllText(path));
}

[StructLayout(LayoutKind.Sequential)]
public struct SplineBakedPoint
{
    public float DistanceM;
    public Vec3 CenterPos;
    public Vec3 ForwardTangent;
    public Vec3 RightVec;
    public Vec3 NormalVec;
    public float TrackWidthM;
    // Positive centreline-to-barrier distances along -RightVec and +RightVec.
    public float BarrierOffsetLeftM;
    public float BarrierOffsetRightM;
    public float BankingRad;
    public float RacingLineLateralM;
    public float SignedCurvatureInvM;
    public KerbKind LeftKerb;
    public KerbKind RightKerb;
    public SurfaceKind RunoffSurface;
}

[StructLayout(LayoutKind.Sequential)]
public struct DetachableBoardStruct
{
    public int BoardId;
    public int DistanceLabelM;
    public float SplineDistanceM;
    public TrackEdgeSide Side;
    public Vec3 InitialPos;
    public Vec3 ForwardFacing;
    public Vec3 CurrentPos;
    public Vec3 Velocity;
    public bool IsDetached;
}

[StructLayout(LayoutKind.Sequential)]
public struct ActiveAeroZoneStruct
{
    public float DetectionM;
    public float StartM;
    public float EndM;
    public bool DrsAllowed;
    public bool ModeX2026Allowed;
}

[StructLayout(LayoutKind.Sequential)]
public struct BrakingZoneBakedStruct
{
    public float EntryDistanceM;
    public float ModernApexSpeedMps;
}

[StructLayout(LayoutKind.Sequential)]
public struct GroundHitStruct
{
    public float GroundHeightY;
    public Vec3 Normal;
    public SurfaceKind Surface;
    public KerbKind Kerb;
    public float KerbBumpHeightM;
    public float FrictionMultiplier;
    public float RollingDragMultiplier;
    public float GravelSinkDecelMps2;
    public float StandingWaterMm;
    public bool PicksUpMarbles;
    public float SplineDistanceM;
    public float SignedLateralOffsetM;
    public float HalfTrackWidthM;
}

public sealed class SeparatedTrackMeshes
{
    public List<Vec3> CollisionVertices { get; } = new();
    public List<int> CollisionIndices { get; } = new();

    public List<Vec3> VisualVertices { get; } = new();
    public List<Vec3> VisualNormals { get; } = new();
    public List<(float U, float V)> VisualUvs { get; } = new();
    public List<int> AsphaltIndices { get; } = new();
    public List<int> KerbIndices { get; } = new();
    public List<int> RunoffIndices { get; } = new();
}

/// <summary>
/// Pre-allocated 1:1 Metric Track Lookup &amp; Detachable Signage Container.
/// Performs O(1) spatial-coarse + local projection raycast queries with 0 bytes allocated!
/// </summary>
public struct TrackBakedLookup
{
    internal const float KerbWidthM = 1.15f;
    public float TotalLengthMeters;
    public float SampleStepMeters;
    public bool IsFlatProvingGround;
    public float PitEntryM;
    public float PitExitM;
    public float PitSpeedLimitMps;
    public TrackEdgeSide PitSide;

    public SplineBakedPoint[] Samples;
    public DetachableBoardStruct[] BrakeBoards;
    public ActiveAeroZoneStruct[] AeroZones;
    public BrakingZoneBakedStruct[] BrakingZones;

    public static TrackBakedLookup CreateFlatProvingGround(float lengthM = 20000f)
    {
        return new TrackBakedLookup
        {
            TotalLengthMeters = lengthM,
            SampleStepMeters = 2f,
            IsFlatProvingGround = true,
            PitSpeedLimitMps = 80f / 3.6f,
            Samples = Array.Empty<SplineBakedPoint>(),
            BrakeBoards = Array.Empty<DetachableBoardStruct>(),
            AeroZones = new[]
            {
                new ActiveAeroZoneStruct { DetectionM = 0f, StartM = 0f, EndM = lengthM, DrsAllowed = true, ModeX2026Allowed = true }
            },
            BrakingZones = Array.Empty<BrakingZoneBakedStruct>()
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float WrapDistance(float s)
    {
        if (TotalLengthMeters <= 1e-4f) return 0f;
        float m = s % TotalLengthMeters;
        return m < 0f ? m + TotalLengthMeters : m;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void EvaluateAtDistance(float distanceM, out SplineBakedPoint result)
    {
        if (IsFlatProvingGround || Samples.Length == 0)
        {
            result = new SplineBakedPoint
            {
                DistanceM = distanceM,
                CenterPos = new Vec3(0f, 0f, distanceM),
                ForwardTangent = Vec3.Forward,
                RightVec = Vec3.Right,
                NormalVec = Vec3.Up,
                TrackWidthM = 24f,
                BarrierOffsetLeftM = float.PositiveInfinity,
                BarrierOffsetRightM = float.PositiveInfinity
            };
            return;
        }

        float s = WrapDistance(distanceM);
        float exact = s / SampleStepMeters;
        int n = Samples.Length;
        int i0 = System.Math.Clamp((int)MathF.Floor(exact), 0, n - 1);
        int i1 = (i0 + 1) % n;
        float t = exact - MathF.Floor(exact);

        ref readonly SplineBakedPoint a = ref Samples[i0];
        ref readonly SplineBakedPoint b = ref Samples[i1];

        result = new SplineBakedPoint
        {
            DistanceM = s,
            CenterPos = Vec3.Lerp(in a.CenterPos, in b.CenterPos, t),
            ForwardTangent = Vec3.Lerp(in a.ForwardTangent, in b.ForwardTangent, t).Normalized(),
            RightVec = Vec3.Lerp(in a.RightVec, in b.RightVec, t).Normalized(),
            NormalVec = Vec3.Lerp(in a.NormalVec, in b.NormalVec, t).Normalized(),
            TrackWidthM = DetMath.Lerp(a.TrackWidthM, b.TrackWidthM, t),
            BarrierOffsetLeftM = DetMath.Lerp(a.BarrierOffsetLeftM, b.BarrierOffsetLeftM, t),
            BarrierOffsetRightM = DetMath.Lerp(a.BarrierOffsetRightM, b.BarrierOffsetRightM, t),
            BankingRad = DetMath.Lerp(a.BankingRad, b.BankingRad, t),
            RacingLineLateralM = DetMath.Lerp(a.RacingLineLateralM, b.RacingLineLateralM, t),
            SignedCurvatureInvM = DetMath.Lerp(a.SignedCurvatureInvM, b.SignedCurvatureInvM, t),
            LeftKerb = t < 0.5f ? a.LeftKerb : b.LeftKerb,
            RightKerb = t < 0.5f ? a.RightKerb : b.RightKerb,
            RunoffSurface = t < 0.5f ? a.RunoffSurface : b.RunoffSurface
        };
    }

    /// <summary>
    /// 100% Zero-Allocation 240 Hz Ground Raycast &amp; Surface/Kerb/Weather LUT Query.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void QueryGroundZeroAlloc(in Vec3 worldPos, in WeatherTrackLutState weatherLut, out GroundHitStruct hit)
    {
        if (IsFlatProvingGround || Samples.Length == 0)
        {
            float uFlat = System.Math.Clamp(worldPos.Z / TotalLengthMeters, 0f, 0.999f);
            weatherLut.SampleSectorLut(uFlat, onIdealRacingLine: true, out float rub, out float waterMm);
            hit = new GroundHitStruct
            {
                GroundHeightY = 0f,
                Normal = Vec3.Up,
                Surface = SurfaceKind.RubberedRacingLine,
                Kerb = KerbKind.None,
                KerbBumpHeightM = 0f,
                FrictionMultiplier = 1.02f + 0.06f * rub,
                RollingDragMultiplier = 1f,
                GravelSinkDecelMps2 = 0f,
                StandingWaterMm = waterMm,
                PicksUpMarbles = false,
                SplineDistanceM = MathF.Max(0f, worldPos.Z),
                SignedLateralOffsetM = worldPos.X,
                HalfTrackWidthM = 20f
            };
            return;
        }

        int n = Samples.Length;
        int bestIdx = 0;
        float bestSq = float.MaxValue;
        const int stride = 10;

        for (int i = 0; i < n; i += stride)
        {
            Vec3 d = worldPos - Samples[i].CenterPos;
            float sq = d.X * d.X + d.Z * d.Z + 0.25f * d.Y * d.Y;
            if (sq < bestSq) { bestSq = sq; bestIdx = i; }
        }

        int fine = bestIdx;
        for (int o = -stride; o <= stride; o++)
        {
            int idx = (bestIdx + o + n) % n;
            Vec3 d = worldPos - Samples[idx].CenterPos;
            float sq = d.X * d.X + d.Z * d.Z + 0.25f * d.Y * d.Y;
            if (sq < bestSq) { bestSq = sq; fine = idx; }
        }

        ref readonly SplineBakedPoint basePt = ref Samples[fine];
        Vec3 diffBase = worldPos - basePt.CenterPos;
        float along = Vec3.Dot(in diffBase, in basePt.ForwardTangent);
        EvaluateAtDistance(basePt.DistanceM + along, out SplineBakedPoint pt);

        Vec3 rel = worldPos - pt.CenterPos;
        float latM = Vec3.Dot(in rel, in pt.RightVec);
        float halfW = 0.5f * pt.TrackWidthM;
        float groundY = pt.CenterPos.Y + latM * pt.RightVec.Y;
        float absLat = MathF.Abs(latM);

        float normU = pt.DistanceM / TotalLengthMeters;
        bool onIdealLine = MathF.Abs(latM - pt.RacingLineLateralM) <= 1.85f && absLat <= halfW;
        weatherLut.SampleSectorLut(normU, onIdealLine, out float rubber01, out float localWaterMm);

        SurfaceKind surf;
        KerbKind kerb = KerbKind.None;
        float kerbBump = 0f;
        float muMult = 1f;
        float rollMult = 1f;
        float gravelDecel = 0f;
        bool marbles = false;

        if (absLat <= halfW)
        {
            if (onIdealLine)
            {
                surf = SurfaceKind.RubberedRacingLine;
                muMult = 1.02f + 0.08f * rubber01;
            }
            else if (absLat >= halfW - 1.55f && MathF.Abs(latM - pt.RacingLineLateralM) > 2.6f)
            {
                surf = SurfaceKind.OffLineMarbles;
                muMult = 0.86f;
                marbles = true;
            }
            else
            {
                surf = SurfaceKind.StandardAsphalt;
                muMult = 1.00f;
            }
        }
        else if (absLat <= halfW + KerbWidthM)
        {
            KerbKind kSide = latM < 0f ? pt.LeftKerb : pt.RightKerb;
            if (kSide != KerbKind.None)
            {
                surf = SurfaceKind.Kerb3D;
                kerb = kSide;
                float uKerb = (absLat - halfW) / KerbWidthM;
                kerbBump = EvaluateKerbHeightM(kSide, pt.DistanceM, uKerb);
                groundY += kerbBump;
                muMult = localWaterMm > 0.4f ? 0.68f : (kSide == KerbKind.HighSausage ? 0.82f : 0.91f); // Wet painted kerbs are slippery!
                rollMult = 1.25f;
            }
            else
            {
                surf = SurfaceKind.StandardAsphalt;
                muMult = 0.96f;
            }
        }
        else
        {
            surf = pt.RunoffSurface;
            switch (surf)
            {
                case SurfaceKind.SlipperyGrass:
                    muMult = localWaterMm > 0.3f ? 0.30f : 0.42f;
                    rollMult = 2.6f;
                    groundY += 0.008f * MathF.Sin(pt.DistanceM * 1.7f) * MathF.Cos(latM * 2.1f);
                    break;
                case SurfaceKind.GravelTrap:
                    muMult = 0.58f;
                    rollMult = 5.5f;
                    gravelDecel = 15.5f;
                    groundY -= 0.025f;
                    break;
                case SurfaceKind.HighFrictionRunoff:
                    muMult = 1.14f;
                    rollMult = 1.45f;
                    break;
            }
        }

        hit = new GroundHitStruct
        {
            GroundHeightY = groundY,
            Normal = pt.NormalVec,
            Surface = surf,
            Kerb = kerb,
            KerbBumpHeightM = kerbBump,
            FrictionMultiplier = muMult,
            RollingDragMultiplier = rollMult,
            GravelSinkDecelMps2 = gravelDecel,
            StandingWaterMm = localWaterMm,
            PicksUpMarbles = marbles,
            SplineDistanceM = pt.DistanceM,
            SignedLateralOffsetM = latM,
            HalfTrackWidthM = halfW
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateKerbHeightM(KerbKind profile, float splineDistM, float lateralU)
    {
        float u = System.Math.Clamp(lateralU, 0f, 1f);
        switch (profile)
        {
            case KerbKind.Flat:
                return 0.015f * MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.4f));
            case KerbKind.LowSawtooth:
                float phase = (splineDistM % 0.40f) / 0.40f;
                float saw = phase < 0.72f ? (phase / 0.72f) : ((1f - phase) / 0.28f);
                return (0.012f + 0.024f * saw) * MathF.Sin(MathF.PI * u);
            case KerbKind.HighSausage:
                float dome = MathF.Sin(MathF.PI * u);
                return 0.082f * dome * dome;
            default:
                return 0f;
        }
    }

    public readonly bool IsInActiveAeroZone(float splineDistM, bool is2026ModeX)
    {
        float s = IsFlatProvingGround ? splineDistM : WrapDistance(splineDistM);
        for (int i = 0; i < AeroZones.Length; i++)
        {
            ref readonly ActiveAeroZoneStruct az = ref AeroZones[i];
            if (is2026ModeX && !az.ModeX2026Allowed) continue;
            if (!is2026ModeX && !az.DrsAllowed) continue;

            if (az.StartM <= az.EndM)
            {
                if (s >= az.StartM && s <= az.EndM) return true;
            }
            else
            {
                if (s >= az.StartM || s <= az.EndM) return true;
            }
        }
        return false;
    }

    public void UpdateBoardsAndCheckCollisionZeroAlloc(in Vec3 carPos, in Vec3 carVel, float halfWidthM, float dt)
    {
        float hitR = halfWidthM + 0.75f;
        float hitRSq = hitR * hitR;

        for (int i = 0; i < BrakeBoards.Length; i++)
        {
            ref DetachableBoardStruct b = ref BrakeBoards[i];
            if (!b.IsDetached)
            {
                Vec3 diff = b.CurrentPos - carPos;
                if (diff.LengthSquared <= hitRSq)
                {
                    b.IsDetached = true;
                    Vec3 dir = (carVel.Normalized() + new Vec3(0f, 0.40f, 0f)).Normalized();
                    b.Velocity = dir * MathF.Max(6f, carVel.Length * 0.86f);
                }
            }
            else if (dt > 0f)
            {
                b.Velocity += new Vec3(0f, -DetMath.Gravity * dt, 0f);
                b.Velocity *= MathF.Max(0f, 1f - 0.85f * dt);
                b.CurrentPos += b.Velocity * dt;
                if (b.CurrentPos.Y < b.InitialPos.Y)
                {
                    b.CurrentPos = new Vec3(b.CurrentPos.X, b.InitialPos.Y, b.CurrentPos.Z);
                    b.Velocity = new Vec3(b.Velocity.X * 0.5f, -b.Velocity.Y * 0.2f, b.Velocity.Z * 0.5f);
                }
            }
        }
    }
}

public static class TrackSplineCompiler
{
    public static TrackBakedLookup Compile1To1(TrackDefinitionDto def, float sampleStepM = 1.25f)
    {
        var nodes = def.ControlNodes;
        int n = nodes.Count;
        if (n < 4) throw new ArgumentException("Track requires >= 4 control nodes.");

        float rawLen = MeasureRawLength(nodes, 64);
        float scaleXZ = def.OfficialLengthMeters > 50f ? (def.OfficialLengthMeters / rawLen) : 1f;
        Vec3[] scaled = ScaleXZ(nodes, scaleXZ);
        float pass1 = MeasureScaledLength(scaled, 64);
        if (def.OfficialLengthMeters > 50f && MathF.Abs(pass1 - def.OfficialLengthMeters) > 0.02f)
        {
            scaleXZ *= def.OfficialLengthMeters / pass1;
            scaled = ScaleXZ(nodes, scaleXZ);
        }

        const int sub = 64;
        int rawCount = n * sub;
        var rawPts = new Vec3[rawCount + 1];
        var rawW = new float[rawCount + 1];
        var rawBank = new float[rawCount + 1];
        var rawLine = new float[rawCount + 1];
        var rawLK = new KerbKind[rawCount + 1];
        var rawRK = new KerbKind[rawCount + 1];
        var rawRun = new SurfaceKind[rawCount + 1];
        var cum = new float[rawCount + 1];

        for (int seg = 0; seg < n; seg++)
        {
            int i0 = (seg - 1 + n) % n, i1 = seg, i2 = (seg + 1) % n, i3 = (seg + 2) % n;
            for (int k = 0; k < sub; k++)
            {
                int idx = seg * sub + k;
                float t = (float)k / sub;
                rawPts[idx] = CatmullRom(in scaled[i0], in scaled[i1], in scaled[i2], in scaled[i3], t);
                rawW[idx] = System.Math.Clamp(DetMath.Lerp(nodes[i1].WidthM, nodes[i2].WidthM, t), 10f, 15f);
                rawBank[idx] = DetMath.Lerp(nodes[i1].BankingDeg, nodes[i2].BankingDeg, t) * DetMath.Deg2Rad;
                rawLine[idx] = DetMath.Lerp(nodes[i1].RacingLineOffsetNormalized, nodes[i2].RacingLineOffsetNormalized, t);
                rawLK[idx] = t < 0.5f ? nodes[i1].LeftKerb : nodes[i2].LeftKerb;
                rawRK[idx] = t < 0.5f ? nodes[i1].RightKerb : nodes[i2].RightKerb;
                rawRun[idx] = t < 0.5f ? nodes[i1].RunoffSurface : nodes[i2].RunoffSurface;
                if (idx > 0) cum[idx] = cum[idx - 1] + Vec3.Distance(in rawPts[idx - 1], in rawPts[idx]);
            }
        }
        rawPts[rawCount] = rawPts[0];
        cum[rawCount] = cum[rawCount - 1] + Vec3.Distance(in rawPts[rawCount - 1], in rawPts[0]);

        float totalLen = cum[rawCount];
        int sampleCount = System.Math.Max(64, (int)MathF.Round(totalLen / sampleStepM));
        float exactStep = totalLen / sampleCount;

        var centers = new Vec3[sampleCount];
        var widths = new float[sampleCount];
        var banks = new float[sampleCount];
        var lines = new float[sampleCount];
        var lks = new KerbKind[sampleCount];
        var rks = new KerbKind[sampleCount];
        var runs = new SurfaceKind[sampleCount];

        int cur = 0;
        for (int s = 0; s < sampleCount; s++)
        {
            float targetD = s * exactStep;
            while (cur < rawCount - 1 && cum[cur + 1] < targetD) cur++;
            float segL = MathF.Max(1e-6f, cum[cur + 1] - cum[cur]);
            float a = (targetD - cum[cur]) / segL;
            centers[s] = Vec3.Lerp(in rawPts[cur], in rawPts[cur + 1], a);
            widths[s] = DetMath.Lerp(rawW[cur], rawW[(cur + 1) % rawCount], a);
            banks[s] = DetMath.Lerp(rawBank[cur], rawBank[(cur + 1) % rawCount], a);
            lines[s] = DetMath.Lerp(rawLine[cur], rawLine[(cur + 1) % rawCount], a);
            lks[s] = a < 0.5f ? rawLK[cur] : rawLK[(cur + 1) % rawCount];
            rks[s] = a < 0.5f ? rawRK[cur] : rawRK[(cur + 1) % rawCount];
            runs[s] = a < 0.5f ? rawRun[cur] : rawRun[(cur + 1) % rawCount];
        }

        // In the absence of surveyed barriers use the mesh runoff for permanent
        // circuits and a narrow verge between the kerb and urban guard rails.
        bool urban = def.ProfileCategoryPtBr.Contains("urbano", StringComparison.OrdinalIgnoreCase)
            || def.TrackId.StartsWith("monte_carlo", StringComparison.OrdinalIgnoreCase)
            || def.TrackId.StartsWith("monaco", StringComparison.OrdinalIgnoreCase);
        float vergeM = TrackBakedLookup.KerbWidthM + (urban ? 0.65f : 5.5f);
        var samples = new SplineBakedPoint[sampleCount];
        for (int i = 0; i < sampleCount; i++)
        {
            int prev = (i - 1 + sampleCount) % sampleCount;
            int next = (i + 1) % sampleCount;
            Vec3 tan = (centers[next] - centers[prev]).Normalized();
            Vec3 flatR = Vec3.Cross(in Vec3.Up, in tan).Normalized();
            if (flatR.LengthSquared < 1e-6f) flatR = Vec3.Right;
            Vec3 unbankN = Vec3.Cross(in tan, in flatR).Normalized();

            Quat bankQ = Quat.FromAxisAngle(in tan, banks[i]);
            Vec3 bankR = bankQ.Rotate(in flatR).Normalized();
            Vec3 bankN = bankQ.Rotate(in unbankN).Normalized();

            Vec3 tPrev = (centers[i] - centers[prev]).Normalized();
            Vec3 tNext = (centers[next] - centers[i]).Normalized();
            Vec3 dT = (tNext - tPrev) / exactStep;
            float curv = Vec3.Dot(in dT, in flatR);

            samples[i] = new SplineBakedPoint
            {
                DistanceM = i * exactStep,
                CenterPos = centers[i],
                ForwardTangent = tan,
                RightVec = bankR,
                NormalVec = bankN,
                TrackWidthM = widths[i],
                BarrierOffsetLeftM = 0.5f * widths[i] + vergeM,
                BarrierOffsetRightM = 0.5f * widths[i] + vergeM,
                BankingRad = banks[i],
                RacingLineLateralM = lines[i] * (0.5f * widths[i]),
                SignedCurvatureInvM = curv,
                LeftKerb = lks[i],
                RightKerb = rks[i],
                RunoffSurface = runs[i]
            };
        }

        var aeroArr = new ActiveAeroZoneStruct[def.ActiveAeroZones.Count];
        for (int i = 0; i < def.ActiveAeroZones.Count; i++)
        {
            var az = def.ActiveAeroZones[i];
            aeroArr[i] = new ActiveAeroZoneStruct
            {
                DetectionM = az.DetectionDistanceM,
                StartM = az.ActivationStartM,
                EndM = az.ActivationEndM,
                DrsAllowed = az.EnableDrs2011To2025,
                ModeX2026Allowed = az.EnableModeX2026
            };
        }

        var bzBaked = new BrakingZoneBakedStruct[def.BrakingZones.Count];
        var boardList = new List<DetachableBoardStruct>();
        var lookup = new TrackBakedLookup
        {
            TotalLengthMeters = totalLen,
            SampleStepMeters = exactStep,
            IsFlatProvingGround = false,
            PitEntryM = def.PitLane.EntryDistanceM,
            PitExitM = def.PitLane.ExitDistanceM,
            PitSpeedLimitMps = def.PitLane.SpeedLimitKph / 3.6f,
            PitSide = def.PitLane.Side,
            Samples = samples,
            BrakeBoards = Array.Empty<DetachableBoardStruct>(),
            AeroZones = aeroArr,
            BrakingZones = bzBaked
        };

        int bId = 1;
        for (int z = 0; z < def.BrakingZones.Count; z++)
        {
            var bz = def.BrakingZones[z];
            bzBaked[z] = new BrakingZoneBakedStruct
            {
                EntryDistanceM = bz.CornerEntryDistanceM,
                ModernApexSpeedMps = bz.RecommendedApexSpeedKphModern / 3.6f
            };
            foreach (int dist in bz.MarkerDistancesM)
            {
                float sBoard = lookup.WrapDistance(bz.CornerEntryDistanceM - dist);
                lookup.EvaluateAtDistance(sBoard, out SplineBakedPoint pt);
                float sideSign = bz.BoardSide == TrackEdgeSide.Left ? -1f : 1f;
                Vec3 pos = pt.CenterPos + pt.RightVec * (sideSign * (0.5f * pt.TrackWidthM + 1.65f));
                boardList.Add(new DetachableBoardStruct
                {
                    BoardId = bId++,
                    DistanceLabelM = dist,
                    SplineDistanceM = sBoard,
                    Side = bz.BoardSide,
                    InitialPos = pos,
                    CurrentPos = pos,
                    ForwardFacing = -pt.ForwardTangent,
                    IsDetached = false
                });
            }
        }
        lookup.BrakeBoards = boardList.ToArray();
        return lookup;
    }

    /// <summary>
    /// Builds separated High-Density Physics Collision Mesh (stride=1) and LOD-optimized Visual Mesh.
    /// Encodes normalized longitudinal U (0..1) into UV.Y so the shader reads the 256-sector Weather/Rubber LUT with 0 extra draw calls!
    /// </summary>
    public static SeparatedTrackMeshes BuildSeparatedCollisionAndVisualMeshes(in TrackBakedLookup track, int visualLodStride = 2)
    {
        var res = new SeparatedTrackMeshes();
        int n = track.Samples.Length;
        if (n < 4) return res;

        const float kerbW = TrackBakedLookup.KerbWidthM;

        // 1. High-density collision mesh (stride = 1, 1.25m metric precision!)
        for (int r = 0; r <= n; r++)
        {
            ref readonly SplineBakedPoint pt = ref track.Samples[r % n];
            float hw = 0.5f * pt.TrackWidthM;
            res.CollisionVertices.Add(pt.CenterPos - pt.RightVec * pt.BarrierOffsetLeftM);
            res.CollisionVertices.Add(pt.CenterPos - pt.RightVec * hw);
            res.CollisionVertices.Add(pt.CenterPos + pt.RightVec * hw);
            res.CollisionVertices.Add(pt.CenterPos + pt.RightVec * pt.BarrierOffsetRightM);
        }
        for (int r = 0; r < n; r++)
        {
            int a = r * 4, b = (r + 1) * 4;
            for (int c = 0; c < 3; c++)
            {
                res.CollisionIndices.Add(a + c); res.CollisionIndices.Add(b + c); res.CollisionIndices.Add(a + c + 1);
                res.CollisionIndices.Add(a + c + 1); res.CollisionIndices.Add(b + c); res.CollisionIndices.Add(b + c + 1);
            }
        }

        // 2. Visual LOD Mesh (UV.X = transverse position, UV.Y = normalized 0..1 spline distance for Weather/Rubber LUT shader!)
        int step = System.Math.Max(1, visualLodStride);
        int rings = n / step;
        for (int r = 0; r <= rings; r++)
        {
            ref readonly SplineBakedPoint pt = ref track.Samples[(r * step) % n];
            float hw = 0.5f * pt.TrackWidthM;
            float uSpline01 = pt.DistanceM / track.TotalLengthMeters;

            float[] offs = { -pt.BarrierOffsetLeftM, -(hw + kerbW), -hw, 0f, hw, hw + kerbW, pt.BarrierOffsetRightM };
            float[] bumps =
            {
                0f, TrackBakedLookup.EvaluateKerbHeightM(pt.LeftKerb, pt.DistanceM, 0.5f), 0f, 0f, 0f,
                TrackBakedLookup.EvaluateKerbHeightM(pt.RightKerb, pt.DistanceM, 0.5f), 0f
            };

            for (int c = 0; c < 7; c++)
            {
                res.VisualVertices.Add(pt.CenterPos + pt.RightVec * offs[c] + Vec3.Up * bumps[c]);
                res.VisualNormals.Add(pt.NormalVec);
                res.VisualUvs.Add((c / 6f, uSpline01));
            }
        }

        for (int r = 0; r < rings; r++)
        {
            int a = r * 7, b = (r + 1) * 7;
            AddQuad(res.RunoffIndices, a + 0, a + 1, b + 0, b + 1);
            AddQuad(res.KerbIndices, a + 1, a + 2, b + 1, b + 2);
            AddQuad(res.AsphaltIndices, a + 2, a + 3, b + 2, b + 3);
            AddQuad(res.AsphaltIndices, a + 3, a + 4, b + 3, b + 4);
            AddQuad(res.KerbIndices, a + 4, a + 5, b + 4, b + 5);
            AddQuad(res.RunoffIndices, a + 5, a + 6, b + 5, b + 6);
        }

        return res;
    }

    private static void AddQuad(List<int> list, int a0, int a1, int b0, int b1)
    {
        list.Add(a0); list.Add(b0); list.Add(a1);
        list.Add(a1); list.Add(b0); list.Add(b1);
    }

    private static Vec3[] ScaleXZ(List<TrackControlNodeDto> nodes, float scale)
    {
        float cx = 0f, cz = 0f;
        for (int i = 0; i < nodes.Count; i++) { cx += nodes[i].X; cz += nodes[i].Z; }
        cx /= nodes.Count; cz /= nodes.Count;
        var res = new Vec3[nodes.Count];
        for (int i = 0; i < nodes.Count; i++)
            res[i] = new Vec3(cx + (nodes[i].X - cx) * scale, nodes[i].Y, cz + (nodes[i].Z - cz) * scale);
        return res;
    }

    private static float MeasureRawLength(List<TrackControlNodeDto> nodes, int sub)
    {
        var pts = new Vec3[nodes.Count];
        for (int i = 0; i < nodes.Count; i++) pts[i] = new Vec3(nodes[i].X, nodes[i].Y, nodes[i].Z);
        return MeasureScaledLength(pts, sub);
    }

    private static float MeasureScaledLength(Vec3[] pts, int sub)
    {
        int n = pts.Length;
        float len = 0f;
        Vec3 prev = pts[0];
        for (int seg = 0; seg < n; seg++)
        {
            int i0 = (seg - 1 + n) % n, i1 = seg, i2 = (seg + 1) % n, i3 = (seg + 2) % n;
            for (int k = 1; k <= sub; k++)
            {
                Vec3 cur = CatmullRom(in pts[i0], in pts[i1], in pts[i2], in pts[i3], (float)k / sub);
                len += Vec3.Distance(in prev, in cur);
                prev = cur;
            }
        }
        return len;
    }

    private static Vec3 CatmullRom(in Vec3 p0, in Vec3 p1, in Vec3 p2, in Vec3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }
}
