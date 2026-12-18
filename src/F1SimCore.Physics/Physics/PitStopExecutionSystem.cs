using System;
using System.Runtime.InteropServices;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Contracts;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;

namespace F1SimCore.Physics.Physics;

public enum PitStopPhase : byte { None, EnteringLane, StoppingInBox, Servicing, ExitingLane }

[StructLayout(LayoutKind.Sequential)]
public struct PitStopRuntimeState
{
    public PitStopPhase Phase;
    public PitStopOrderStruct Order;
    public float RemainingStationarySec;
    public PitStopExecutionResult LastResult;
    public int PitStopsCompleted;
    public bool Requested;
    public float HumanErrorProbability01;
    public uint DeterministicSeed;

    // Accumulate from the entry line, not world coordinates near the end of a long lap.
    internal double ProgressM, ElapsedSec;
    internal float LateralM;
}

public static class PitStopExecutionSystem
{
    private static bool RefuelingAllowed(in EraBakedConfig era) =>
        !era.FrontWheelDrive && era.YearStart is >= 1994 and <= 2009;

    // Fixed draws in [0,1). Changing the wing order never rerolls the crew delay.
    private static float Draw(ref uint state)
    {
        unchecked
        {
            state += 0x9e3779b9u;
            uint x = state;
            x = (x ^ (x >> 16)) * 0x7feb352du;
            x = (x ^ (x >> 15)) * 0x846ca68bu;
            return ((x ^ (x >> 16)) >> 8) * (1f / 16777216f);
        }
    }

    public static PitStopExecutionResult ComputeRealisticPitStopDuration(in EraBakedConfig era,
        in PitStopOrderStruct order, float humanErrorProbability01, uint deterministicSeed)
    {
        float variation = Draw(ref deterministicSeed);
        // Intermediate eras are estimates for manual and early pneumatic changes.
        float seconds = era.YearStart switch
        {
            <= 1967 => 22f + 8f * variation,
            <= 1982 => 12f + 6f * variation,
            <= 1993 => 4.5f + 2f * variation,
            <= 2009 => 7.5f + 2.5f * variation,
            _ => 2.1f + 0.7f * variation
        };
        bool delayed = Draw(ref deterministicSeed) < humanErrorProbability01;
        float delay = delayed ? 0.6f + 2.4f * Draw(ref deterministicSeed) : 0f;
        if (order.RepairFrontWing) seconds += 5.5f + 1.5f * variation;
        return new PitStopExecutionResult
        {
            HadWheelGunDelay = delayed,
            HumanCrewErrorDelaySec = delay,
            TotalStationaryTimeSec = seconds + delay
        };
    }

    /// <summary>Queue a single order. A car must reach the pit side before its stall to start.</summary>
    public static bool TryRequestStop(ref VehiclePhysicsState car, in EraBakedConfig era,
        in PitStopOrderStruct order, float humanErrorProbability01, uint deterministicSeed)
    {
        ref var pit = ref car.PitStop;
        if (car.IsRetiredDnf || pit.Phase != PitStopPhase.None || pit.Requested ||
            !era.AllowsCompound(order.NextCompound) || !float.IsFinite(order.FrontWingAngleDelta) ||
            !float.IsFinite(order.RefuelTargetKg) || !float.IsFinite(humanErrorProbability01)) return false;

        pit.Order = order;
        pit.HumanErrorProbability01 = System.Math.Clamp(humanErrorProbability01, 0f, 1f);
        pit.DeterministicSeed = deterministicSeed;
        pit.Requested = true;
        return true;
    }

    // Guided corridor. The supplied tracks define entry, exit and side, but no individual stalls.
    // Space stalls seven metres apart around the midpoint, scaling down on short lanes.
    private static float StallM(float length, int carId)
    {
        int slot = (int)((uint)carId % 20);
        return 0.5f * length + (slot <= 10 ? slot : slot - 20) * MathF.Min(7f, length * 0.03f);
    }

    internal static bool StepZeroAlloc(ref VehiclePhysicsState car, in EraBakedConfig era, in TrackBakedLookup track,
        in WeatherTrackLutState weather, bool limiterActive, float dt)
    {
        ref var pit = ref car.PitStop;
        if (pit.Phase == PitStopPhase.None && !limiterActive && !pit.Requested) return false;
        if (track.IsFlatProvingGround || track.PitEntryM == track.PitExitM || track.PitSpeedLimitMps <= 0f ||
            car.IsRetiredDnf || car.Damage.IsTerminalFailure)
        {
            pit.Phase = PitStopPhase.None;
            pit.RemainingStationarySec = 0f;
            return false;
        }
        float length = track.WrapDistance(track.PitExitM - track.PitEntryM);
        float box = StallM(length, car.CarId);
        float side = track.PitSide == TrackEdgeSide.Right ? 1f : -1f;
        if (pit.Phase == PitStopPhase.None)
        {
            if (!DrivingAssists.InsidePit(in car, in track)) return false;
            float progress = track.WrapDistance(car.SplineDistanceM - track.PitEntryM);
            if (progress >= box || car.ForwardSpeedMps < 0f) return false;
            if (!pit.Requested)
            {
                // Existing limiter input provides a usable default until the strategy UI submits an order.
                var order = new PitStopOrderStruct
                {
                    NextCompound = car.Setup.Compound,
                    RefuelTargetKg = car.Setup.FuelLoadKg,
                    RepairFrontWing = car.Damage.FrontWingDamage01 > 0f
                };
                uint seed = car.FailureSeed ^ (uint)car.CarId ^ ((uint)pit.PitStopsCompleted * 0x9e3779b9u);
                if (!TryRequestStop(ref car, in era, in order, 0.02f, seed)) return false;
            }
            track.EvaluateAtDistance(car.SplineDistanceM, out var entry);
            pit.LateralM = side * Vec3.Dot(car.Position - entry.CenterPos, entry.RightVec);
            pit.ProgressM = progress;
            pit.Requested = false;
            pit.Phase = PitStopPhase.EnteringLane;
            car.Powertrain.CurrentGear = car.Powertrain.PendingGear = 1;
            car.Powertrain.ShiftCutTimerSec = 0f;
            car.Powertrain.IcePowerKw = car.Powertrain.ElectricPowerKw = 0f;
            car.Powertrain.ManualOverride2026Active = false;
            car.Powertrain.ClutchEngagement01 = 0f;
            car.Sporting.OffTrackExcursionDurationSec = 0f;
            car.LastAero = default;
            car.LastFfb = default;
        }

        car.CurrentLapTimeSec += dt;
        car.FailureTick += dt >= ZeroAllocPhysicsWorld.OuterDt ? 2u : 1u;
        if (pit.Phase == PitStopPhase.Servicing)
        {
            pit.ElapsedSec += dt;
            pit.RemainingStationarySec = MathF.Max(0f, pit.LastResult.TotalStationaryTimeSec - (float)pit.ElapsedSec);
            if (pit.RemainingStationarySec <= 0f)
            {
                ApplyService(ref car, in era, weather.AmbientTempC);
                pit.PitStopsCompleted++;
                pit.Phase = PitStopPhase.ExitingLane;
            }
            return true;
        }

        bool exiting = pit.Phase == PitStopPhase.ExitingLane;
        float limit = track.PitSpeedLimitMps;
        float speed = System.Math.Clamp(car.ForwardSpeedMps, 0f, limit);
        float remaining = (exiting ? length : box) - (float)pit.ProgressM;
        const float deceleration = 6f;
        if (!exiting && remaining <= speed * speed / (2f * deceleration) + 1f)
            pit.Phase = PitStopPhase.StoppingInBox;
        float target = exiting ? limit : MathF.Min(limit, MathF.Sqrt(2f * deceleration * MathF.Max(0f, remaining)));
        speed = MathF.Min(speed + 4.5f * dt, target);
        bool reached = remaining <= speed * dt + 0.0001f;
        if (reached)
        {
            pit.ProgressM = exiting ? length : box;
            if (!exiting)
            {
                speed = 0f;
                pit.Phase = PitStopPhase.Servicing;
                pit.LastResult = ComputeRealisticPitStopDuration(in era, in pit.Order,
                    pit.HumanErrorProbability01, pit.DeterministicSeed);
                pit.ElapsedSec = 0;
                pit.RemainingStationarySec = pit.LastResult.TotalStationaryTimeSec;
            }
        }
        else pit.ProgressM += speed * dt;

        float s = exiting && reached ? track.PitExitM : track.WrapDistance(track.PitEntryM + (float)pit.ProgressM);
        track.EvaluateAtDistance(s, out var pt);
        float edge = 0.5f * pt.TrackWidthM;
        float wall = side > 0 ? pt.BarrierOffsetRightM : pt.BarrierOffsetLeftM;
        float lane = MathF.Min(edge + 2.5f, wall - 1.2f);
        // Blend back onto the asphalt over the last 45 metres. Keep the limiter through the exit line.
        float blend = exiting ? DetMath.SmoothStep(0f, 45f, length - (float)pit.ProgressM) : 1f;
        float desired = DetMath.Lerp(edge - 1.5f, lane, blend);
        pit.LateralM += System.Math.Clamp(desired - pit.LateralM, -4f * dt, 4f * dt);
        SetGuidedPose(ref car, in era, in pt, side * pit.LateralM, speed, dt);
        ZeroAllocPhysicsWorld.UpdateLapProgress(ref car, in era, in track, s, guidedPitLane: true);
        if (exiting && reached) pit.Phase = PitStopPhase.None;
        return true;
    }

    private static void SetGuidedPose(ref VehiclePhysicsState car, in EraBakedConfig era,
        in SplineBakedPoint pt, float offset, float speed, float dt)
    {
        float clearance = era.CgHeightM + 0.5f * (car.Setup.RideHeightFrontM + car.Setup.RideHeightRearM);
        car.Position = pt.CenterPos + pt.RightVec * offset + Vec3.Up * clearance;
        car.Orientation = Quat.FromEulerRad(-MathF.Asin(System.Math.Clamp(pt.ForwardTangent.Y, -0.5f, 0.5f)),
            MathF.Atan2(pt.ForwardTangent.X, pt.ForwardTangent.Z), -pt.BankingRad);
        car.LinearVelocityWorld = pt.ForwardTangent * speed;
        car.AngularVelocityBody = Vec3.Zero;
        car.ForwardSpeedMps = speed;
        car.LateralSpeedMps = car.VerticalHeaveVelMps = car.SteerWheelAngleRad = 0f;
        car.LongitudinalG = car.LateralG = 0f;
        car.Powertrain.EngineRpm = MathF.Max(era.IdleRpm, speed / era.WheelRadiusRearM *
            era.GearRatios[0] * era.FinalDriveRatio * car.Setup.FinalDriveScale * DetMath.RadSToRpm);
        for (int i = 0; i < 4; i++)
        {
            ref var wheel = ref car.Wheels[i];
            wheel.OmegaRadS = speed / (i < 2 ? era.WheelRadiusFrontM : era.WheelRadiusRearM);
            wheel.SpinAngleRad = (wheel.SpinAngleRad + wheel.OmegaRadS * dt) % (2f * MathF.PI);
            wheel.SlipRatio = wheel.SlipAngleRad = wheel.FxN = wheel.FyN = wheel.MzNm = 0f;
            wheel.IsLockedUp = wheel.IsAquaplaning = wheel.HasPrevSample = false;
        }
    }

    private static void ApplyService(ref VehiclePhysicsState car, in EraBakedConfig era, float ambientC)
    {
        ref readonly var order = ref car.PitStop.Order;
        car.Setup.Compound = era.AllowsCompound(order.NextCompound) ? order.NextCompound : era.DefaultTireCompound;
        ref readonly var spec = ref TireCompoundSpec.Get(car.Setup.Compound);
        // Blanket era estimate. Full wets and the road car start at ambient.
        bool blankets = era.YearStart >= 1985 && !era.FrontWheelDrive && spec.Id != TireCompoundType.ExtremeWet;
        float temp = blankets ? MathF.Min(spec.OptTempMinC, era.YearStart >= 2022 ? 70f : 90f) : ambientC;
        for (int i = 0; i < 4; i++)
        {
            ref var w = ref car.Wheels[i];
            w.Wear01 = w.FlatSpot01 = w.Marbles01 = w.Graining01 = w.Blistering01 = 0f;
            w.SurfaceTempC = w.CarcassTempC = temp;
            w.ThermalGripMult = 1f;
        }
        car.Components.TirePunctureMask = 0;
        car.Components.ActiveFailureFlags &= ~MechanicalFailureFlags.TirePuncture;

        ref var d = ref car.Damage;
        if (order.RepairFrontWing && d.FrontWingDamage01 > 0f)
        {
            d.FrontWingLeftDamage01 = d.FrontWingRightDamage01 = 0f;
            d.FrontWingDetached = false;
            // Retain structural damage and other broken parts. A repair must not increase the summary.
            float residual = MathF.Max(1f - d.ChassisIntegrity01, d.RearWingDetached ? 1f : d.RearWingDamage01);
            residual = MathF.Max(residual, MathF.Max(d.SidepodLeftDamage01, d.SidepodRightDamage01));
            residual = MathF.Max(residual, d.FloorDiffuserDamage01);
            for (int i = 0; i < 4; i++) residual = MathF.Max(residual, d.SuspensionDamage01[i]);
            car.CollisionDamage01 = MathF.Min(car.CollisionDamage01, residual);
        }
        if (era.YearStart >= 1968 && !era.FrontWheelDrive && order.FrontWingAngleDelta != 0f)
            car.Setup.FrontWingScale = System.Math.Clamp(car.Setup.FrontWingScale + order.FrontWingAngleDelta, 0.70f, 1.35f);
        if (RefuelingAllowed(in era) && order.RefuelTargetKg > car.Powertrain.FuelRemainingKg)
        {
            car.Powertrain.FuelRemainingKg = MathF.Min(era.MaxFuelTankKg, order.RefuelTargetKg);
            car.Setup.FuelLoadKg = car.Powertrain.FuelRemainingKg;
        }
        VehicleFailures.UpdateStatus(ref car);
    }
}
