using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace F1SimCore.Physics.Math;

/// <summary>
/// Cross-architecture deterministic 3D vector (x64 &lt;-&gt; ARM64 IEEE-754 single precision via MathF).
/// Metric convention: 1.0 unit = 1.0 meter (+X = Right, +Y = Up, +Z = Forward).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct Vec3 : IEquatable<Vec3>
{
    public readonly float X;
    public readonly float Y;
    public readonly float Z;

    public static readonly Vec3 Zero = new(0f, 0f, 0f);
    public static readonly Vec3 Up = new(0f, 1f, 0f);
    public static readonly Vec3 Down = new(0f, -1f, 0f);
    public static readonly Vec3 Right = new(1f, 0f, 0f);
    public static readonly Vec3 Forward = new(0f, 0f, 1f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vec3(float x, float y, float z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public float LengthSquared
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => X * X + Y * Y + Z * Z;
    }

    public float Length
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => MathF.Sqrt(X * X + Y * Y + Z * Z);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vec3 Normalized()
    {
        float len = Length;
        return len > 1e-8f ? new Vec3(X / len, Y / len, Z / len) : Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(in Vec3 a, in Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec3 Cross(in Vec3 a, in Vec3 b) => new(
        a.Y * b.Z - a.Z * b.Y,
        a.Z * b.X - a.X * b.Z,
        a.X * b.Y - a.Y * b.X
    );

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Distance(in Vec3 a, in Vec3 b) => (a - b).Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec3 Lerp(in Vec3 a, in Vec3 b, float t)
    {
        float c = System.Math.Clamp(t, 0f, 1f);
        return new Vec3(a.X + (b.X - a.X) * c, a.Y + (b.Y - a.Y) * c, a.Z + (b.Z - a.Z) * c);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec3 operator +(in Vec3 a, in Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec3 operator -(in Vec3 a, in Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec3 operator -(in Vec3 v) => new(-v.X, -v.Y, -v.Z);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec3 operator *(in Vec3 v, float s) => new(v.X * s, v.Y * s, v.Z * s);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec3 operator *(float s, in Vec3 v) => new(v.X * s, v.Y * s, v.Z * s);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec3 operator /(in Vec3 v, float s) => new(v.X / s, v.Y / s, v.Z / s);

    public bool Equals(Vec3 other) =>
        MathF.Abs(X - other.X) < 1e-5f && MathF.Abs(Y - other.Y) < 1e-5f && MathF.Abs(Z - other.Z) < 1e-5f;

    public override bool Equals(object? obj) => obj is Vec3 o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(X, Y, Z);
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct Quat
{
    public readonly float X;
    public readonly float Y;
    public readonly float Z;
    public readonly float W;

    public static readonly Quat Identity = new(0f, 0f, 0f, 1f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Quat(float x, float y, float z, float w)
    {
        X = x; Y = y; Z = z; W = w;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Quat Normalized()
    {
        float n = MathF.Sqrt(X * X + Y * Y + Z * Z + W * W);
        return n > 1e-8f ? new Quat(X / n, Y / n, Z / n, W / n) : Identity;
    }

    public Quat Conjugate
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(-X, -Y, -Z, W);
    }

    public static Quat FromAxisAngle(in Vec3 axis, float angleRad)
    {
        Vec3 n = axis.Normalized();
        float half = 0.5f * angleRad;
        float s = MathF.Sin(half);
        return new Quat(n.X * s, n.Y * s, n.Z * s, MathF.Cos(half)).Normalized();
    }

    public static Quat FromEulerRad(float pitchRad, float yawRad, float rollRad)
    {
        Quat qY = FromAxisAngle(Vec3.Up, yawRad);
        Quat qP = FromAxisAngle(Vec3.Right, pitchRad);
        Quat qR = FromAxisAngle(Vec3.Forward, rollRad);
        return (qY * qP * qR).Normalized();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Quat operator *(in Quat a, in Quat b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z
    );

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vec3 Rotate(in Vec3 v)
    {
        Vec3 u = new(X, Y, Z);
        float s = W;
        return 2f * Vec3.Dot(in u, in v) * u
             + (s * s - Vec3.Dot(in u, in u)) * v
             + 2f * s * Vec3.Cross(in u, in v);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vec3 InverseRotate(in Vec3 v) => Conjugate.Rotate(in v);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Quat IntegrateBodyAngularVelocity(in Vec3 omegaBody, float dt)
    {
        Quat wq = new(omegaBody.X, omegaBody.Y, omegaBody.Z, 0f);
        Quat dq = this * wq;
        return new Quat(
            X + 0.5f * dq.X * dt,
            Y + 0.5f * dq.Y * dt,
            Z + 0.5f * dq.Z * dt,
            W + 0.5f * dq.W * dt
        ).Normalized();
    }

    public static Quat Slerp(in Quat a, in Quat bIn, float t)
    {
        float c = System.Math.Clamp(t, 0f, 1f);
        Quat b = bIn;
        float dot = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;
        if (dot < 0f)
        {
            b = new Quat(-b.X, -b.Y, -b.Z, -b.W);
            dot = -dot;
        }
        if (dot > 0.9995f)
        {
            return new Quat(
                a.X + (b.X - a.X) * c,
                a.Y + (b.Y - a.Y) * c,
                a.Z + (b.Z - a.Z) * c,
                a.W + (b.W - a.W) * c).Normalized();
        }
        float th0 = MathF.Acos(System.Math.Clamp(dot, -1f, 1f));
        float th = th0 * c;
        float sinTh = MathF.Sin(th);
        float sinTh0 = MathF.Sin(th0);
        float s0 = MathF.Cos(th) - dot * sinTh / sinTh0;
        float s1 = sinTh / sinTh0;
        return new Quat(
            s0 * a.X + s1 * b.X,
            s0 * a.Y + s1 * b.Y,
            s0 * a.Z + s1 * b.Z,
            s0 * a.W + s1 * b.W).Normalized();
    }

    public void ToEulerRad(out float pitchRad, out float yawRad, out float rollRad)
    {
        Vec3 fwd = Rotate(in Vec3.Forward);
        Vec3 right = Rotate(in Vec3.Right);
        Vec3 up = Rotate(in Vec3.Up);
        yawRad = MathF.Atan2(fwd.X, fwd.Z);
        pitchRad = -MathF.Asin(System.Math.Clamp(fwd.Y, -1f, 1f));
        rollRad = MathF.Atan2(right.Y, up.Y);
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct TorqueCurvePoint
{
    public float Rpm;
    public float TorqueNm;
}

// C# 12 Zero-Allocation Fixed Inline Value Buffers (0 Heap Allocations!)
[InlineArray(4)]
public struct FloatArray4 { private float _e0; }

[InlineArray(10)]
public struct FloatArray10 { private float _e0; }

[InlineArray(16)]
public struct TorqueCurveInline16 { private TorqueCurvePoint _e0; }

[InlineArray(256)]
public struct SectorFloatLut256 { private float _e0; }

public static class DetMath
{
    public const float Gravity = 9.80665f;
    public const float Deg2Rad = MathF.PI / 180f;
    public const float Rad2Deg = 180f / MathF.PI;
    public const float RpmToRadS = 2f * MathF.PI / 60f;
    public const float RadSToRpm = 60f / (2f * MathF.PI);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Lerp(float a, float b, float t) => a + (b - a) * System.Math.Clamp(t, 0f, 1f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float InverseLerp(float a, float b, float v) =>
        MathF.Abs(b - a) > 1e-8f ? System.Math.Clamp((v - a) / (b - a), 0f, 1f) : 0f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SmoothStep(float e0, float e1, float x)
    {
        float t = InverseLerp(e0, e1, x);
        return t * t * (3f - 2f * t);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateTorqueCurve(in TorqueCurveInline16 curve, int count, float rpm)
    {
        if (count <= 0) return 0f;
        ReadOnlySpan<TorqueCurvePoint> pts = curve;
        if (rpm <= pts[0].Rpm) return pts[0].TorqueNm;
        int last = count - 1;
        if (rpm >= pts[last].Rpm) return pts[last].TorqueNm;

        for (int i = 0; i < last; i++)
        {
            float r0 = pts[i].Rpm;
            float r1 = pts[i + 1].Rpm;
            if (rpm >= r0 && rpm <= r1)
            {
                float t = (rpm - r0) / MathF.Max(1e-4f, r1 - r0);
                return pts[i].TorqueNm + (pts[i + 1].TorqueNm - pts[i].TorqueNm) * t;
            }
        }
        return pts[last].TorqueNm;
    }
}
