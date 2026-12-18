using System;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Track;

namespace F1SimCore.Physics.Physics;

/// <summary>
/// Oriented 3D chassis envelopes, evaluated in grid order once all cars have
/// reached the same instant. Inertia and angular velocity live in body space.
/// </summary>
public static class VehicleContacts
{
    private const float Restitution = 0.14f;
    private const float BarrierRestitution = 0.18f;
    private const float Friction = 0.35f;
    private const float PenetrationSlopM = 0.001f;

    private readonly struct Body
    {
        public readonly Vec3 Offset, Right, Up, Forward, Half, InverseInertia;
        public readonly float InverseMass, Radius;
        public readonly bool HasWings, FrontRadiator, FrontGearbox;

        public Body(in VehiclePhysicsState car, in EraBakedConfig era)
        {
            Right = car.Orientation.Rotate(Vec3.Right);
            Up = car.Orientation.Rotate(Vec3.Up);
            Forward = car.Orientation.Rotate(Vec3.Forward);
            InverseMass = 1f / (era.DryMassKg + car.Powertrain.FuelRemainingKg);
            HasWings = era.YearStart >= 1968 && !era.FrontWheelDrive;
            FrontRadiator = era.FrontWheelDrive || era.YearStart < 1968;
            FrontGearbox = era.FrontWheelDrive;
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
            // The guided pit lane is a separate corridor from the racing surface.
            if (cars[i].PitStop.Phase != PitStopPhase.None || cars[j].PitStop.Phase != PitStopPhase.None) continue;
            ref readonly Body a = ref bodies[i];
            ref readonly Body b = ref bodies[j];
            Vec3 delta = (cars[j].Position - cars[i].Position) + (b.Offset - a.Offset);
            float radius = a.Radius + b.Radius;
            if (delta.LengthSquared >= radius * radius) continue;
            if (ResolvePair(ref cars[i], ref cars[j], in a, in b, delta)) hits++;
        }
        return hits;
    }

    /// <returns>Number of closing wall impacts, excluding resting penetration.</returns>
    public static int ResolveTrackBarriers(Span<VehiclePhysicsState> cars,
        ReadOnlySpan<EraBakedConfig> eras, in TrackBakedLookup track)
    {
        if (track.IsFlatProvingGround || track.Samples.Length == 0) return 0;
        int hits = 0;
        foreach (ref var car in cars)
        {
            if (car.PitStop.Phase != PitStopPhase.None) continue;
            Body body = new(in car, in eras[car.EraIndex]);
            if (ResolveBarrier(ref car, in body, in track)) hits++;
        }
        return hits;
    }

    private static bool ResolveBarrier(ref VehiclePhysicsState car, in Body body, in TrackBakedLookup track)
    {
        // The last substep projected the centre onto the spline. Sample each
        // corner at its own longitudinal position to follow changes in width,
        // curvature and banking without a global nearest-point search.
        track.EvaluateAtDistance(car.SplineDistanceM, out var centre);
        Vec3 offset = car.Position - centre.CenterPos + body.Offset;
        float lateral = Vec3.Dot(offset, centre.RightVec);
        if (MathF.Min(centre.BarrierOffsetLeftM + lateral, centre.BarrierOffsetRightM - lateral)
            > body.Radius + 1f) return false;

        Vec3 lever = default, outward = default;
        float shift = 0f, weight = 0f;
        for (int i = 0; i < 4; i++)
        {
            Vec3 corner = body.Right * ((i & 1) == 0 ? -body.Half.X : body.Half.X)
                + body.Forward * (i < 2 ? body.Half.Z : -body.Half.Z);
            float along = Vec3.Dot(offset + corner, centre.ForwardTangent);
            track.EvaluateAtDistance(centre.DistanceM + along, out var pt);
            Vec3 arm = body.Offset + corner;
            float signed = Vec3.Dot(car.Position - pt.CenterPos + arm, pt.RightVec);
            float wall = signed < 0f ? pt.BarrierOffsetLeftM : pt.BarrierOffsetRightM;
            float penetration = MathF.Abs(signed) - wall;
            if (wall <= 0f || penetration <= 0f) continue;

            // Estimate the centre of pressure of a compliant barrier. A flat
            // head-on hit must not spin the car about an arbitrary corner.
            lever += arm * penetration;
            outward += pt.RightVec * MathF.CopySign(penetration, signed);
            weight += penetration;

            // A single purely lateral translation keeps all four longitudinal
            // samples valid. Correct for the different normals in tight bends.
            float depth = penetration / MathF.Max(0.1f, Vec3.Dot(centre.RightVec, pt.RightVec));
            if (depth > MathF.Abs(shift)) shift = MathF.CopySign(depth, signed);
        }
        if (weight <= 0f) return false;
        car.Position -= centre.RightVec * (shift + MathF.CopySign(PenetrationSlopM, shift));
        lever /= weight;
        outward = outward.Normalized();
        float closing = Vec3.Dot(VelocityAt(in car, lever), outward);
        if (closing <= 0f) return false;

        float impulse = (1f + BarrierRestitution) * closing / Response(in car, in body, lever, outward);
        Apply(ref car, in body, lever, -outward * impulse);
        float dissipatedJ = 0.5f * impulse * closing * (1f - BarrierRestitution);

        Vec3 velocity = VelocityAt(in car, lever);
        Vec3 tangent = velocity - outward * Vec3.Dot(velocity, outward);
        float slip = tangent.Length;
        if (slip > 1e-4f)
        {
            tangent /= slip;
            float k = Response(in car, in body, lever, tangent);
            float scrape = MathF.Min(Friction * impulse, slip / k);
            Apply(ref car, in body, lever, -tangent * scrape);
            // A small fraction of the sliding work abrades the bodywork.
            dissipatedJ += 0.10f * scrape * (slip - 0.5f * k * scrape);
        }
        AfterImpact(ref car, in body, lever, outward, impulse, dissipatedJ);
        return true;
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
        AfterImpact(ref first, in a, ra, normal, impulse, dissipatedJ * 0.5f);
        AfterImpact(ref second, in b, rb, -normal, impulse, dissipatedJ * 0.5f);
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

    private static void AfterImpact(ref VehiclePhysicsState car, in Body body, Vec3 lever, Vec3 outward,
        float impulse, float dissipatedJ)
    {
        Vec3 local = car.Orientation.InverseRotate(car.LinearVelocityWorld);
        car.ForwardSpeedMps = local.Z;
        car.LateralSpeedMps = local.X;
        car.VerticalHeaveVelMps = local.Y;
        float joulesPerKg = dissipatedJ * body.InverseMass;
        if (joulesPerKg < 0.25f) return;
        car.Sporting.NotifyCollisionExemption();
        car.CollisionRecoverySec = MathF.Max(car.CollisionRecoverySec, MathF.Min(1f, 0.15f + joulesPerKg / 60f));
        if (car.DamageMode == DamageSimulationMode.Off) return;
        if (car.DamageMode == DamageSimulationMode.Reduced) joulesPerKg *= 0.4f;

        ref VehicleDamageState d = ref car.Damage;
        ref ComponentHealthState c = ref car.Components;
        d.LastImpactLocalDir = car.Orientation.InverseRotate(lever).Normalized();
        d.LastImpactImpulseNs = impulse;

        // Locate the patch relative to the envelope, not the offset centre of
        // mass. Resolve corner strikes into the two adjacent crush zones.
        Vec3 patch = car.Orientation.InverseRotate(lever - body.Offset);
        Vec3 normal = car.Orientation.InverseRotate(outward);
        float x = System.Math.Clamp(patch.X / body.Half.X, -1f, 1f);
        float z = System.Math.Clamp(patch.Z / body.Half.Z, -1f, 1f);
        // Ignore the solver's millimetre of contact slop when selecting which
        // suspension is hit. A side hit must not also bend the opposite wheels.
        if (MathF.Abs(x) > 0.995f) x = MathF.CopySign(1f, x);
        if (MathF.Abs(z) > 0.995f) z = MathF.CopySign(1f, z);
        if (MathF.Abs(x) < 0.005f) x = 0f;
        if (MathF.Abs(z) < 0.005f) z = 0f;
        float side = joulesPerKg * MathF.Abs(x) * (0.20f + 0.80f * MathF.Abs(normal.X));
        float end = joulesPerKg * MathF.Abs(z) * (0.30f + 0.70f * MathF.Abs(normal.Z));
        float front = z > 0f ? end : 0f;
        float rear = z < 0f ? end : 0f;
        float left = 1f - MathF.Max(0f, x);
        float right = 1f + MathF.Min(0f, x);

        // Estimated full-damage thresholds in J/kg. Wing mounts fail before
        // a wishbone, and the monocoque is the last line of protection.
        if (body.HasWings)
        {
            d.FrontWingLeftDamage01 = MathF.Min(1f, d.FrontWingLeftDamage01 + left * front / 72f);
            d.FrontWingRightDamage01 = MathF.Min(1f, d.FrontWingRightDamage01 + right * front / 72f);
            if (!d.FrontWingDetached && MathF.Max(d.FrontWingLeftDamage01, d.FrontWingRightDamage01) >= 1f)
            {
                d.FrontWingDetached = true;
                d.DebrisBurstCounter++;
            }
            d.RearWingDamage01 = MathF.Min(1f, d.RearWingDamage01 + rear / 90f);
            if (!d.RearWingDetached && d.RearWingDamage01 >= 1f)
            {
                d.RearWingDetached = true;
                d.DebrisBurstCounter++;
            }
        }
        d.FloorDiffuserDamage01 = MathF.Min(1f, d.FloorDiffuserDamage01 + (rear + 0.4f * side) / 225f);
        if (x < 0f) d.SidepodLeftDamage01 = MathF.Min(1f, d.SidepodLeftDamage01 + side / 95f);
        else d.SidepodRightDamage01 = MathF.Min(1f, d.SidepodRightDamage01 + side / 95f);
        d.ChassisIntegrity01 = MathF.Max(0f, d.ChassisIntegrity01 - joulesPerKg / 650f);

        float radiator = body.FrontRadiator ? front : side;
        float gearbox = body.FrontGearbox ? front : rear;
        c.RadiatorWear01 = MathF.Min(1f, c.RadiatorWear01 + radiator / 120f);
        c.GearboxWear01 = MathF.Min(1f, c.GearboxWear01 + gearbox / 275f);
        c.HydraulicsWear01 = MathF.Min(1f, c.HydraulicsWear01 + (side + 0.25f * front) / 235f);

        for (int i = 0; i < 4; i++)
        {
            float axleShare = i < 2 ? 0.5f + 0.5f * z : 0.5f - 0.5f * z;
            float load = (side + 0.20f * end) * axleShare * ((i & 1) == 0 ? left : right);
            ref float suspension = ref d.SuspensionDamage01[i];
            suspension = MathF.Min(1f, suspension + load / 120f);
            byte bit = (byte)(1 << i);
            if (suspension > 0.65f) c.TirePunctureMask |= bit;
            if (suspension > 0.85f && (d.WheelDetachedMask & bit) == 0)
            {
                d.WheelDetachedMask |= bit;
                d.DebrisBurstCounter++;
            }
        }
        car.CollisionDamage01 = MathF.Min(1f, car.CollisionDamage01 + joulesPerKg / 180f);
        VehicleFailures.UpdateStatus(ref car);
    }
}
