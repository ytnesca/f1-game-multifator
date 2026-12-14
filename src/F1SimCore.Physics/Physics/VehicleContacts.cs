using System;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;

namespace F1SimCore.Physics.Physics;

/// <summary>
/// Oriented 3D chassis envelopes, evaluated in grid order once all cars have
/// reached the same instant. Inertia and angular velocity live in body space.
/// </summary>
public static class VehicleContacts
{
    private const float Restitution = 0.14f;
    private const float Friction = 0.35f;
    private const float PenetrationSlopM = 0.001f;

    private readonly struct Body
    {
        public readonly Vec3 Offset, Right, Up, Forward, Half, InverseInertia;
        public readonly float InverseMass, Radius;

        public Body(in VehiclePhysicsState car, in EraBakedConfig era)
        {
            Right = car.Orientation.Rotate(Vec3.Right);
            Up = car.Orientation.Rotate(Vec3.Up);
            Forward = car.Orientation.Rotate(Vec3.Forward);
            InverseMass = 1f / (era.DryMassKg + car.Powertrain.FuelRemainingKg);
            InverseInertia = new Vec3(1f / MathF.Max(120f, era.InertiaPitchKgM2),
                1f / MathF.Max(150f, era.InertiaYawKgM2), 1f / MathF.Max(65f, era.InertiaRollKgM2));

            // Follow the generated chassis nose, rear wing, axle positions and tyre
            // widths. The road profile has longer bumpers and a higher roof.
            float frontAxle = (1f - era.FrontWeightDistribution) * era.WheelbaseM;
            float nose, tail;
            if (era.FrontWheelDrive)
            {
                nose = frontAxle + 0.88f;
                tail = 4.287f - nose;
                Half = new Vec3(1.789f / 2f, 1.46f / 2f, 4.287f / 2f);
            }
            else
            {
                nose = frontAxle + (era.YearStart < 1968 ? 0.55f : 0.78f);
                tail = era.FrontWeightDistribution * era.WheelbaseM + (era.YearStart < 1968 ? 0.42f : 0.465f);
                float widthF = era.FrontTrackM + (era.YearStart < 1966 ? 0.17f : 0.31f);
                float widthR = era.RearTrackM + (era.YearStart < 1966 ? 0.17f : era.YearStart <= 1992 ? 0.43f : 0.39f);
                Half = new Vec3(MathF.Max(widthF, widthR) * 0.5f,
                    MathF.Max(era.CgHeightM, MathF.Max(era.WheelRadiusFrontM, era.WheelRadiusRearM)),
                    (nose + tail) * 0.5f);
            }
            Offset = Forward * ((nose - tail) * 0.5f) + Up * (Half.Y - era.CgHeightM);
            Radius = Half.Length;
        }

        public Vec3 Axis(int i) => i == 0 ? Right : i == 1 ? Up : Forward;

        public float Projection(Vec3 n) => Half.X * MathF.Abs(Vec3.Dot(Right, n))
            + Half.Y * MathF.Abs(Vec3.Dot(Up, n)) + Half.Z * MathF.Abs(Vec3.Dot(Forward, n));

        // Project onto a supporting face, edge or vertex. Nearly coplanar
        // faces share the patch, preventing a tiny pitch from selecting one corner.
        public Vec3 Support(Vec3 p, Vec3 n) =>
            Right * Component(Right, p, n, Half.X) + Up * Component(Up, p, n, Half.Y)
                + Forward * Component(Forward, p, n, Half.Z);

        private static float Component(Vec3 axis, Vec3 p, Vec3 n, float extent)
        {
            float d = Vec3.Dot(axis, n);
            return MathF.Abs(d) < 0.005f ? System.Math.Clamp(Vec3.Dot(p, axis), -extent, extent)
                : MathF.CopySign(extent, d);
        }

        public Vec3 AngularDelta(Vec3 localTorque) => new(localTorque.X * InverseInertia.X,
            localTorque.Y * InverseInertia.Y, localTorque.Z * InverseInertia.Z);
    }

    /// <returns>Number of pairs with a closing impact, excluding resting overlap.</returns>
    public static int ResolveGrid(Span<VehiclePhysicsState> cars, ReadOnlySpan<EraBakedConfig> eras)
    {
        if (cars.Length < 2) return 0;
        if (cars.Length > 32) throw new ArgumentOutOfRangeException(nameof(cars));
        Span<Body> bodies = stackalloc Body[cars.Length];
        for (int i = 0; i < cars.Length; i++) bodies[i] = new Body(in cars[i], in eras[cars[i].EraIndex]);

        int hits = 0;
        for (int i = 0; i < cars.Length; i++)
        for (int j = i + 1; j < cars.Length; j++)
        {
            ref readonly Body a = ref bodies[i];
            ref readonly Body b = ref bodies[j];
            Vec3 delta = (cars[j].Position - cars[i].Position) + (b.Offset - a.Offset);
            float radius = a.Radius + b.Radius;
            if (delta.LengthSquared >= radius * radius) continue;
            if (ResolvePair(ref cars[i], ref cars[j], in a, in b, delta)) hits++;
        }
        return hits;
    }

    private static bool ResolvePair(ref VehiclePhysicsState first, ref VehiclePhysicsState second,
        in Body a, in Body b, Vec3 delta)
    {
        float depth = float.MaxValue;
        Vec3 normal = Vec3.Zero;
        Vec3 approach = first.LinearVelocityWorld - second.LinearVelocityWorld;
        float lookback = ZeroAllocPhysicsWorld.OuterDt;
        // 6 face normals + 9 edge cross products (separating axis theorem).
        for (int i = 0; i < 15; i++)
        {
            Vec3 axis;
            if (i < 6) axis = i < 3 ? a.Axis(i) : b.Axis(i - 3);
            else
            {
                axis = Vec3.Cross(a.Axis((i - 6) / 3), b.Axis(i % 3));
                float lengthSq = axis.LengthSquared;
                if (lengthSq < 1e-8f) continue;
                axis /= MathF.Sqrt(lengthSq);
            }
            float d = Vec3.Dot(delta, axis);
            float overlap = a.Projection(axis) + b.Projection(axis) - MathF.Abs(d);
            if (overlap <= 0f) return false;
            // If the cars crossed a separating plane within this tick, take
            // the last plane crossed. A fast longitudinal hit can penetrate
            // more than the chassis height in 1/120 s. Picking the shallowest
            // axis in that case would push one car upwards through the other.
            Vec3 outward = d < 0f ? -axis : axis;
            float approachSpeed = Vec3.Dot(approach, outward);
            bool crossed = overlap < approachSpeed * lookback;
            if (crossed || (lookback == ZeroAllocPhysicsWorld.OuterDt && overlap < depth))
            {
                normal = outward;
                depth = overlap;
                if (crossed) lookback = overlap / approachSpeed;
            }
        }

        // Split geometric depenetration by inverse mass without adding kinetic energy.
        float correction = MathF.Max(0f, depth - PenetrationSlopM);
        // For a new impact, backtrack the relative motion to the contact
        // plane. This also preserves orbital angular momentum for oblique hits.
        Vec3 displacement = lookback < ZeroAllocPhysicsWorld.OuterDt
            ? approach * (correction / Vec3.Dot(approach, normal)) : normal * correction;
        Vec3 shift = displacement / (a.InverseMass + b.InverseMass);
        first.Position -= shift * a.InverseMass;
        second.Position += shift * b.InverseMass;
        delta += displacement;

        // Use the same contact point on both bodies. Project in A-relative
        // coordinates to avoid precision loss far from the world origin.
        Vec3 p = delta * 0.5f;
        for (int k = 0; k < 4; k++)
        {
            Vec3 pa = a.Support(p, normal);
            Vec3 pb = delta + b.Support(pa - delta, -normal);
            p = (a.Support(pb, normal) + pb) * 0.5f;
        }
        Vec3 ra = a.Offset + p;
        Vec3 rb = b.Offset + (p - delta);
        Vec3 relative = VelocityAt(in second, rb) - VelocityAt(in first, ra);
        float closing = -Vec3.Dot(relative, normal);
        if (closing <= 0f) return false;

        float kNormal = Response(in first, in a, ra, normal) + Response(in second, in b, rb, normal);
        float impulse = (1f + Restitution) * closing / kNormal;
        Apply(ref first, in a, ra, -normal * impulse);
        Apply(ref second, in b, rb, normal * impulse);

        relative = VelocityAt(in second, rb) - VelocityAt(in first, ra);
        Vec3 tangent = relative - normal * Vec3.Dot(relative, normal);
        float slip = tangent.Length;
        if (slip > 1e-4f)
        {
            tangent /= slip;
            float kTangent = Response(in first, in a, ra, tangent) + Response(in second, in b, rb, tangent);
            Vec3 drag = tangent * MathF.Min(Friction * impulse, slip / kTangent);
            Apply(ref first, in a, ra, drag);
            Apply(ref second, in b, rb, -drag);
        }

        float dissipatedJ = 0.5f * impulse * closing * (1f - Restitution);
        AfterImpact(ref first, in a, dissipatedJ);
        AfterImpact(ref second, in b, dissipatedJ);
        return true;
    }

    private static Vec3 VelocityAt(in VehiclePhysicsState car, Vec3 lever) =>
        car.LinearVelocityWorld + Vec3.Cross(car.Orientation.Rotate(car.AngularVelocityBody), lever);

    private static float Response(in VehiclePhysicsState car, in Body body, Vec3 lever, Vec3 direction)
    {
        Vec3 torque = car.Orientation.InverseRotate(Vec3.Cross(lever, direction));
        return body.InverseMass + Vec3.Dot(torque, body.AngularDelta(torque));
    }

    private static void Apply(ref VehiclePhysicsState car, in Body body, Vec3 lever, Vec3 impulse)
    {
        car.LinearVelocityWorld += impulse * body.InverseMass;
        car.AngularVelocityBody += body.AngularDelta(car.Orientation.InverseRotate(Vec3.Cross(lever, impulse)));
    }

    private static void AfterImpact(ref VehiclePhysicsState car, in Body body, float dissipatedJ)
    {
        Vec3 local = car.Orientation.InverseRotate(car.LinearVelocityWorld);
        car.ForwardSpeedMps = local.Z;
        car.LateralSpeedMps = local.X;
        car.VerticalHeaveVelMps = local.Y;
        // Ignore very light rubs. Split normal impact energy evenly, then scale
        // severity by mass. Damage reduces available drive on subsequent ticks.
        float joulesPerKg = 0.5f * dissipatedJ * body.InverseMass;
        if (joulesPerKg < 0.25f) return;
        car.Sporting.NotifyCollisionExemption();
        car.CollisionDamage01 = MathF.Min(1f, car.CollisionDamage01 + joulesPerKg / 180f);
        car.CollisionRecoverySec = MathF.Max(car.CollisionRecoverySec, MathF.Min(1f, 0.15f + joulesPerKg / 60f));
    }
}
