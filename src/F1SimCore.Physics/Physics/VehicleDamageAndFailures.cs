using System;
using System.Runtime.InteropServices;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;

namespace F1SimCore.Physics.Physics;

public enum DamageSimulationMode : byte { Off, Reduced, Simulation }

[Flags]
public enum MechanicalFailureFlags : uint
{
    None = 0,
    IceOverheatingDerate = 1 << 0,
    IceCylinderMisfire = 1 << 1,
    IceBlownTerminal = 1 << 2,
    TurboLagOrWasteGateFault = 1 << 3,
    ErsMguKOffline = 1 << 4,
    GearboxMissingGears = 1 << 5,
    GearboxStuckTerminal = 1 << 6,
    HydraulicSteeringHeavy = 1 << 7,
    DrsOrActiveAeroStuck = 1 << 8,
    BrakeFailure = 1 << 9,
    RadiatorLeak = 1 << 10,
    TirePuncture = 1 << 11
}

/// <summary>Local +X right, +Z nose. Corner indices and mask bits are FL, FR, RL, RR.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct VehicleDamageState
{
    public float FrontWingLeftDamage01, FrontWingRightDamage01;
    public bool FrontWingDetached;
    public float RearWingDamage01;
    public bool RearWingDetached;
    public float FloorDiffuserDamage01;
    public float SidepodLeftDamage01, SidepodRightDamage01;
    public FloatArray4 SuspensionDamage01;
    public byte WheelDetachedMask;
    public float ChassisIntegrity01;
    public bool IsTerminalFailure;
    public Vec3 LastImpactLocalDir;
    public float LastImpactImpulseNs;
    public int DebrisBurstCounter;

    public readonly float FrontWingDamage01 => FrontWingDetached ? 1f :
        0.5f * (FrontWingLeftDamage01 + FrontWingRightDamage01);
    public readonly bool RearWingBlocked => RearWingDetached || RearWingDamage01 > 0.45f;
}

/// <summary>Permanent wear from 0 (new) to 1 (failed). Persist together with the car seed and tick.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ComponentHealthState
{
    public float IceWear01, TurboWear01, MguKWear01, MguHWear01, BatteryWear01;
    public float GearboxWear01, HydraulicsWear01, RadiatorWear01;
    public FloatArray4 BrakeWear01;
    public byte BrakeFailureMask, TirePunctureMask;
    public MechanicalFailureFlags ActiveFailureFlags;

    public readonly bool Has(MechanicalFailureFlags flags) => (ActiveFailureFlags & flags) != 0;
}

public static class VehicleFailures
{
    // Stateless per-car stress variation. No dependency on grid traversal or other cars' RNG.
    private static float StressFactor(uint seed, int carId, uint tick)
    {
        unchecked
        {
            uint x = seed ^ ((uint)carId * 0x9e3779b9u) ^ (tick * 0x85ebca6bu);
            x = (x ^ (x >> 16)) * 0x7feb352du;
            x = (x ^ (x >> 15)) * 0x846ca68bu;
            x ^= x >> 16;
            return 0.9f + (x >> 8) * (0.2f / 16777216f);
        }
    }

    // Engineering estimates. Each four degrees of sustained excess doubles the wear rate.
    private static float HeatMultiplier(float excessC) =>
        excessC <= 0f ? 1f : MathF.Pow(2f, MathF.Min(12f, excessC * 0.25f));

    public static void Advance(ref VehiclePhysicsState car, in EraBakedConfig era, float throttle01, float dt)
    {
        ref ComponentHealthState c = ref car.Components;
        ref readonly PowertrainRuntimeStruct pt = ref car.Powertrain;
        bool electric = era.HasKers || era.HasErsHybrid || era.Has2026Hybrid5050;
        car.FailureTick += dt >= ZeroAllocPhysicsWorld.OuterDt ? 2u : 1u;
        if (car.DamageMode == DamageSimulationMode.Off || car.IsRetiredDnf) return;

        // Do not import failures from hardware absent on this vehicle.
        if (!electric) c.ActiveFailureFlags &= ~MechanicalFailureFlags.ErsMguKOffline;
        if (!era.IsTurbocharged) c.ActiveFailureFlags &= ~MechanicalFailureFlags.TurboLagOrWasteGateFault;
        if (!era.HasDrs && !era.Has2026ActiveAeroXZ)
            c.ActiveFailureFlags &= ~MechanicalFailureFlags.DrsOrActiveAeroStuck;

        float fragility = era.YearStart <= 1988 ? 2.4f : era.YearStart < 2014 ? 1.45f : 1f;
        float exposure = dt * fragility * StressFactor(car.FailureSeed, car.CarId, car.FailureTick);
        if (car.DamageMode == DamageSimulationMode.Reduced) exposure *= 0.4f;
        float load = 0.20f + 0.55f * System.Math.Clamp(throttle01, 0f, 1f)
            + 0.25f * System.Math.Clamp(pt.EngineRpm / era.MaxRpm, 0f, 1f);
        float wear = 0.00004f * exposure * load;
        float excess = MathF.Max(pt.CoolantTempC - 112f, pt.OilTempC - 128f);
        float hotWear = wear * HeatMultiplier(excess);

        c.IceWear01 = MathF.Min(1f, c.IceWear01 + hotWear);
        if (era.IsTurbocharged)
        {
            c.TurboWear01 = MathF.Min(1f, c.TurboWear01 + 1.12f * hotWear);
            if (c.TurboWear01 >= 0.85f)
                c.ActiveFailureFlags |= MechanicalFailureFlags.TurboLagOrWasteGateFault;
        }
        if (electric)
        {
            float electricWear = wear * HeatMultiplier(MathF.Max(excess * 0.65f, pt.ErsTempC - 80f));
            c.MguKWear01 = MathF.Min(1f, c.MguKWear01 + electricWear);
            c.BatteryWear01 = MathF.Min(1f, c.BatteryWear01 + 0.7f * electricWear);
            if (era.HasMguH)
            {
                c.MguHWear01 = MathF.Min(1f, c.MguHWear01 + hotWear);
                if (c.MguHWear01 >= 0.9f)
                    c.ActiveFailureFlags |= MechanicalFailureFlags.TurboLagOrWasteGateFault;
            }
            if (c.MguKWear01 >= 0.92f || c.BatteryWear01 >= 0.95f)
                c.ActiveFailureFlags |= MechanicalFailureFlags.ErsMguKOffline;
        }

        float shiftWear = pt.ShiftCutTimerSec > 0f ? 3f * wear : wear;
        c.GearboxWear01 = MathF.Min(1f, MathF.Max(car.Sporting.MechanicalGearboxClutchWear01, c.GearboxWear01 + shiftWear));
        c.HydraulicsWear01 = MathF.Min(1f, c.HydraulicsWear01 + 0.6f * shiftWear);
        c.RadiatorWear01 = MathF.Min(1f, c.RadiatorWear01 + 0.4f * hotWear);
        if ((era.HasDrs || era.Has2026ActiveAeroXZ) && (c.HydraulicsWear01 >= 0.8f || car.Damage.RearWingBlocked))
            c.ActiveFailureFlags |= MechanicalFailureFlags.DrsOrActiveAeroStuck;

        for (int i = 0; i < 4; i++)
        {
            ref readonly WheelCornerStruct wheel = ref car.Wheels[i];
            float over = MathF.Max(0f, (wheel.BrakeTempC - era.BrakeFadeStartTempC) / 200f);
            c.BrakeWear01[i] = MathF.Min(1f, c.BrakeWear01[i] + exposure * 0.025f * over * over);
            if (c.BrakeWear01[i] >= 1f) c.BrakeFailureMask |= (byte)(i < 2 ? 3 : 12);
            if (wheel.Wear01 >= 1f) c.TirePunctureMask |= (byte)(1 << i);
        }
        UpdateStatus(ref car);
    }

    // Also run at the 120 Hz contact boundary, before publishing a new pose.
    internal static void UpdateStatus(ref VehiclePhysicsState car)
    {
        ref ComponentHealthState c = ref car.Components;
        ref MechanicalFailureFlags flags = ref c.ActiveFailureFlags;
        if (c.IceWear01 >= 0.78f) flags |= MechanicalFailureFlags.IceCylinderMisfire;
        if (c.IceWear01 >= 1f) flags |= MechanicalFailureFlags.IceBlownTerminal;
        if (c.GearboxWear01 >= 0.80f) flags |= MechanicalFailureFlags.GearboxMissingGears;
        if (c.GearboxWear01 >= 1f) flags |= MechanicalFailureFlags.GearboxStuckTerminal;
        if (c.HydraulicsWear01 >= 0.70f) flags |= MechanicalFailureFlags.HydraulicSteeringHeavy;
        if (c.RadiatorWear01 >= 0.60f) flags |= MechanicalFailureFlags.RadiatorLeak;
        if (c.BrakeFailureMask != 0) flags |= MechanicalFailureFlags.BrakeFailure;
        if (c.TirePunctureMask != 0) flags |= MechanicalFailureFlags.TirePuncture;

        car.Damage.IsTerminalFailure |= car.Damage.WheelDetachedMask != 0 || car.Damage.ChassisIntegrity01 <= 0f;
        car.IsRetiredDnf |= car.Damage.IsTerminalFailure ||
            c.Has(MechanicalFailureFlags.IceBlownTerminal | MechanicalFailureFlags.GearboxStuckTerminal);
        if (car.IsRetiredDnf)
        {
            car.Powertrain.IcePowerKw = car.Powertrain.ElectricPowerKw = 0f;
            car.Powertrain.ManualOverride2026Active = false;
            car.Powertrain.ClutchEngagement01 = 0f;
            if (c.Has(MechanicalFailureFlags.IceBlownTerminal)) car.Powertrain.OilPressureBar = 0f;
        }
        UpdateThermalStatus(ref car);
    }

    internal static void UpdateThermalStatus(ref VehiclePhysicsState car)
    {
        ref ComponentHealthState c = ref car.Components;
        if (car.Powertrain.ThermalPowerScale01 < 1f)
            c.ActiveFailureFlags |= MechanicalFailureFlags.IceOverheatingDerate;
        else
            c.ActiveFailureFlags &= ~MechanicalFailureFlags.IceOverheatingDerate;
        float severity = c.Has(MechanicalFailureFlags.BrakeFailure | MechanicalFailureFlags.TirePuncture)
            ? 0.85f : (c.ActiveFailureFlags & ~MechanicalFailureFlags.IceOverheatingDerate) != 0 ? 0.6f : 0f;
        car.FailureSeverity01 = car.IsRetiredDnf ? 1f : MathF.Max(severity,
            MathF.Max(car.CollisionDamage01, 1f - car.Powertrain.ThermalPowerScale01));
    }
}
