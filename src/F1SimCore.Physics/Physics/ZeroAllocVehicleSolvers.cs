using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;

namespace F1SimCore.Physics.Physics;

public enum ActiveAero2026Mode : byte
{
    ModeZ_CornerHighDownforce = 0,
    ModeX_StraightLowDrag = 1
}

/// <summary>
/// Custom per-car Force Feedback response profile (moddable via JSON).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct FfbCarProfile
{
    public float MasterGain;
    public float PneumaticTrailScale;
    public float KerbTextureGain;
    public float FlatSpotGain;
    public float SteeringGamma;

    public static FfbCarProfile Default => new()
    {
        MasterGain = 1.0f,
        PneumaticTrailScale = 1.0f,
        KerbTextureGain = 0.85f,
        FlatSpotGain = 0.75f,
        SteeringGamma = 1.0f
    };
}

[StructLayout(LayoutKind.Sequential)]
public struct WheelCornerStruct
{
    public Vec3 MountLocalPos;
    public bool IsGrounded;
    public bool HasPrevSample;
    public float CompressionM;
    public float PrevCompressionM;
    public float CompressionVelMps;
    public float RideHeightM;
    public float DynamicCamberRad;
    public float SpringForceN;
    public float DamperForceN;
    public float ArbForceN;
    public float JackingForceN;
    public float ActivePreloadM;
    public float NormalLoadFzN;

    // Pacejka & 2-Layer Thermals
    public float OmegaRadS;
    public float SpinAngleRad;
    public float SlipRatio;
    public float SlipAngleRad;
    public float FxN;
    public float FyN;
    public float MzNm;
    public float SurfaceTempC;
    public float CarcassTempC;
    public float ThermalGripMult;
    public float Wear01;
    public float FlatSpot01;
    public float Marbles01;
    public float Graining01;
    public float Blistering01;
    public bool IsLockedUp;
    public bool IsAquaplaning;

    // Per-Corner Thermal Brake Disc / Drum
    public float BrakeTempC;
    public float BrakeEfficiency01;

    public GroundHitStruct LastGroundHit;
}

[InlineArray(4)]
public struct WheelArray4
{
    private WheelCornerStruct _w0;
}

[StructLayout(LayoutKind.Sequential)]
public struct SuspensionStepOutput
{
    public float FrontRideHeightM;
    public float RearRideHeightM;
    public float RakeDeg;
    public bool PlankBottoming;
    public float TitaniumSparkIntensity01;
    public float PlankScrapeDragN;
    public float MaxKerbImpulseN;
    public float MaxKerbBumpHeightM;
    public bool AnyOnKerb;
}

[StructLayout(LayoutKind.Sequential)]
public struct AeroStepOutput
{
    public float AirDensityKgM3;
    public float FrontDownforceN;
    public float RearDownforceN;
    public float TotalDownforceN;
    public float DragForceN;
    public float EffectiveCd;
    public float GroundEffectMultiplier;
    public bool IsAeroChoked;
    public bool IsVenturiSeparated;
    public bool IsSkirtUnsealed;
    public float DirtyAirLoss01;
    public float SlipstreamTow01;
    public bool DrsActive;
    public ActiveAero2026Mode Mode2026;
}

[StructLayout(LayoutKind.Sequential)]
public struct PowertrainRuntimeStruct
{
    public float EngineRpm;
    public int CurrentGear; // -1=R, 0=N, 1..N=Fwd
    public int PendingGear;
    public float ShiftCutTimerSec;
    public float ClutchEngagement01;
    public float CurrentBoostBar;
    public float FuelRemainingKg;
    public float BatteryEnergyKj;
    public float KersUsedThisLapKj;
    public float ElectricPowerKw;
    public float IcePowerKw;
    public bool ManualOverride2026Active;
    public float OilPressureBar;
    public float CoolantTempC;
    public float OilTempC;
    public float IntakeAirTempC;
    public float ErsTempC;
    public float DirtyAirHeatFactor01;
    public float ThermalPowerScale01;
    public float CoolingEfficiency01;
}

/// <summary>
/// 100% Zero-Allocation Multi-Point Raycast Suspension, Pacejka '96 Thermal Tire,
/// Dynamic Era Aerodynamics, and Powertrain/Hybrid Solvers (0 Heap Allocations!).
/// </summary>
public static class ZeroAllocVehicleSolvers
{
    public static void SolveSuspensionAntiKerb(
        in EraBakedConfig era,
        in GarageSetupStruct setup,
        in TrackBakedLookup track,
        in WeatherTrackLutState weather,
        in Vec3 chassisPos,
        in Quat chassisRot,
        in Vec3 chassisVel,
        float rollRad,
        float prevFrontBrakeLongN,
        float prevRearDriveLongN,
        float totalMassKg,
        float dt,
        Span<WheelCornerStruct> wheels,
        out SuspensionStepOutput output) =>
        SolveSuspensionAntiKerb(in era, in setup, in track, in weather, in chassisPos, in chassisRot,
            in chassisVel, rollRad, prevFrontBrakeLongN, prevRearDriveLongN, totalMassKg, dt,
            wheels, default, out output);

    public static void SolveSuspensionAntiKerb(
        in EraBakedConfig era,
        in GarageSetupStruct setup,
        in TrackBakedLookup track,
        in WeatherTrackLutState weather,
        in Vec3 chassisPos,
        in Quat chassisRot,
        in Vec3 chassisVel,
        float rollRad,
        float prevFrontBrakeLongN,
        float prevRearDriveLongN,
        float totalMassKg,
        float dt,
        Span<WheelCornerStruct> wheels,
        in VehicleDamageState damage,
        out SuspensionStepOutput output)
    {
        Vec3 bodyUp = chassisRot.Rotate(in Vec3.Up);
        float cosTilt = MathF.Max(0.45f, bodyUp.Y);

        float frontK = era.FrontSpringRateNPerM * setup.SpringStiffnessScale;
        float rearK = era.RearSpringRateNPerM * setup.SpringStiffnessScale;
        float maxTravel = era.SuspensionTravelM;

        float frontStaticLoad = 0.5f * totalMassKg * DetMath.Gravity * era.FrontWeightDistribution;
        float rearStaticLoad = 0.5f * totalMassKg * DetMath.Gravity * (1f - era.FrontWeightDistribution);
        float frontStaticComp = System.Math.Clamp(frontStaticLoad / frontK, 0.006f, maxTravel * 0.72f);
        float rearStaticComp = System.Math.Clamp(rearStaticLoad / rearK, 0.006f, maxTravel * 0.72f);

        float maxKerbBump = 0f;
        bool anyKerb = false;

        for (int i = 0; i < 4; i++)
        {
            ref WheelCornerStruct w = ref wheels[i];
            bool isFront = i < 2;
            float targetRideH = isFront ? setup.RideHeightFrontM : setup.RideHeightRearM;
            float staticComp = isFront ? frontStaticComp : rearStaticComp;
            float restClearance = targetRideH + staticComp;

            Vec3 mountWorld = chassisPos + chassisRot.Rotate(in w.MountLocalPos);
            track.QueryGroundZeroAlloc(in mountWorld, in weather, out w.LastGroundHit);

            // A discrete racing-line label must not create a step in the dry
            // friction coefficient as one tyre crosses the edge of the rubber.
            if (!track.IsFlatProvingGround && w.LastGroundHit.Surface == SurfaceKind.RubberedRacingLine)
            {
                track.EvaluateAtDistance(w.LastGroundHit.SplineDistanceM, out SplineBakedPoint pt);
                float offset = MathF.Abs(w.LastGroundHit.SignedLateralOffsetM - pt.RacingLineLateralM);
                float coverage = 1f - DetMath.SmoothStep(0.55f, 1.85f, offset);
                w.LastGroundHit.FrictionMultiplier = DetMath.Lerp(1f, w.LastGroundHit.FrictionMultiplier, coverage);
            }

            if (w.LastGroundHit.Kerb != KerbKind.None)
            {
                anyKerb = true;
                if (w.LastGroundHit.KerbBumpHeightM > maxKerbBump)
                    maxKerbBump = w.LastGroundHit.KerbBumpHeightM;
            }

            float clearanceM = (mountWorld.Y - w.LastGroundHit.GroundHeightY) / cosTilt;
            w.RideHeightM = MathF.Max(0f, clearanceM);

            if (era.HasActiveSuspension)
            {
                float targetAct = isFront ? setup.ActiveSuspTargetFrontM : setup.ActiveSuspTargetRearM;
                float err = targetAct - w.RideHeightM;
                w.ActivePreloadM = System.Math.Clamp(w.ActivePreloadM + err * 3.8f * dt, -0.045f, 0.065f);
            }
            else
            {
                w.ActivePreloadM = 0f;
            }

            float rawComp = (restClearance + w.ActivePreloadM) - clearanceM;
            if (rawComp > 0f && (damage.WheelDetachedMask & (1 << i)) == 0)
            {
                w.IsGrounded = true;
                // Anti-Bug Sausage Kerb Penetration Cap: limits instantaneous single-substep wheel step jump
                // so hitting an 82mm sausage kerb at 240 km/h compresses progressive elastomer + hydraulic blow-off
                // instead of injecting unphysical vertical impulse that launches the car airborne!
                float clampedComp = System.Math.Clamp(rawComp, 0f, maxTravel * 1.12f);
                w.PrevCompressionM = w.HasPrevSample ? w.CompressionM : clampedComp;
                w.CompressionM = clampedComp;
                float rawVel = (w.CompressionM - w.PrevCompressionM) / MathF.Max(1e-5f, dt);
                w.CompressionVelMps = System.Math.Clamp(rawVel, -3.2f, 3.2f);
                w.HasPrevSample = true;
            }
            else
            {
                w.IsGrounded = false;
                w.PrevCompressionM = 0f;
                w.CompressionM = 0f;
                w.CompressionVelMps = 0f;
                w.HasPrevSample = true;
            }

            // Dynamic Camber Gain under suspension compression & chassis roll (Milliken & Milliken double-wishbone kinematics)
            float baseCamber = isFront ? era.StaticCamberFrontRad : era.StaticCamberRearRad;
            float sideSign = (i == 0 || i == 2) ? -1f : 1f; // Left = -1, Right = +1
            w.DynamicCamberRad = baseCamber - 0.55f * w.CompressionM + sideSign * 0.52f * rollRad
                + damage.SuspensionDamage01[i] * 0.16f;
        }

        float frontArbScale = setup.ArbBalanceFront / 0.50f;
        float rearArbScale = (1f - setup.ArbBalanceFront) / 0.50f;
        float frontArb = era.FrontArbRateNPerM * frontArbScale * (wheels[0].CompressionM - wheels[1].CompressionM);
        float rearArb = era.RearArbRateNPerM * rearArbScale * (wheels[2].CompressionM - wheels[3].CompressionM);

        float maxKerbImpulseN = 0f;
        float pitchArm = era.CgHeightM / MathF.Max(1.8f, era.WheelbaseM);

        for (int i = 0; i < 4; i++)
        {
            ref WheelCornerStruct w = ref wheels[i];
            if (!w.IsGrounded)
            {
                w.SpringForceN = 0f; w.DamperForceN = 0f; w.ArbForceN = 0f; w.JackingForceN = 0f; w.NormalLoadFzN = 0f;
                continue;
            }

            bool isFront = i < 2;
            float k = (isFront ? frontK : rearK) * (1f - 0.35f * damage.SuspensionDamage01[i]);
            float springF = k * w.CompressionM;

            // Progressive Anti-Launch Elastomer Bump-Stop (hysteretic: absorbs bump energy, returns only 30% on rebound!)
            float bumpThreshold = maxTravel * 0.80f;
            if (w.CompressionM > bumpThreshold)
            {
                float over = w.CompressionM - bumpThreshold;
                float elastomerF = (k * 2.4f) * over + (k * 16f) * over * over;
                if (w.CompressionVelMps < 0f)
                    elastomerF *= 0.30f; // Hysteretic elastomer energy dissipation prevents kerb trampoline bounce!
                springF += elastomerF;
            }
            w.SpringForceN = springF;

            // Asymmetric 4-Way Damper with Hydraulic Blow-Off Valve Cap on Sausage Kerbs
            float v = w.CompressionVelMps;
            float knee = era.DamperKneeVelocityMps;
            float dampF;
            if (v >= 0f)
            {
                dampF = v <= knee
                    ? era.SlowBumpNsPerM * v
                    : era.SlowBumpNsPerM * knee + era.FastBumpNsPerM * (v - knee);
                dampF = MathF.Min(dampF, totalMassKg * DetMath.Gravity * 1.35f); // Hydraulic high-speed blow-off valve!
            }
            else
            {
                float av = -v;
                float reb = av <= knee
                    ? era.SlowReboundNsPerM * av
                    : era.SlowReboundNsPerM * knee + era.FastReboundNsPerM * (av - knee);
                dampF = -reb;
            }
            w.DamperForceN = dampF;

            w.ArbForceN = i switch { 0 => frontArb, 1 => -frontArb, 2 => rearArb, _ => -rearArb };

            if (isFront && prevFrontBrakeLongN < 0f)
                w.JackingForceN = 0.5f * (-prevFrontBrakeLongN) * pitchArm * era.AntiDiveFraction;
            else if (!isFront && prevRearDriveLongN > 0f)
                w.JackingForceN = 0.5f * prevRearDriveLongN * pitchArm * era.AntiSquatFraction;
            else
                w.JackingForceN = 0f;

            // Cap maximum single-corner normal load at 3.8x vehicle weight so extreme kerb hits cannot launch car
            float maxCornerCap = totalMassKg * DetMath.Gravity * 2.2f;
            w.NormalLoadFzN = System.Math.Clamp(w.SpringForceN + w.DamperForceN + w.ArbForceN + w.JackingForceN, 0f, maxCornerCap);

            if (w.LastGroundHit.KerbBumpHeightM > 0.005f && w.DamperForceN > maxKerbImpulseN)
                maxKerbImpulseN = w.DamperForceN;
        }

        float frontRH = 0.5f * (wheels[0].RideHeightM + wheels[1].RideHeightM);
        float rearRH = 0.5f * (wheels[2].RideHeightM + wheels[3].RideHeightM);
        float rakeDeg = MathF.Atan2(rearRH - frontRH, MathF.Max(2f, era.WheelbaseM)) * DetMath.Rad2Deg;

        float minRH = MathF.Min(frontRH, rearRH);
        bool bottoming = minRH <= era.PlankThicknessM;
        float sparks = 0f;
        float plankDrag = 0f;
        if (bottoming)
        {
            float pen = System.Math.Clamp(era.PlankThicknessM - minRH, 0f, 0.012f);
            plankDrag = pen * 650000f * 0.20f;
            float spd = chassisVel.Length;
            if (spd > 24f)
            {
                float matScale = era.HasTitaniumSkidBlocks ? 1f : 0.45f;
                sparks = System.Math.Clamp((pen / 0.005f) * (spd / 75f) * matScale, 0f, 1f);
            }
        }

        output = new SuspensionStepOutput
        {
            FrontRideHeightM = frontRH,
            RearRideHeightM = rearRH,
            RakeDeg = rakeDeg,
            PlankBottoming = bottoming,
            TitaniumSparkIntensity01 = sparks,
            PlankScrapeDragN = plankDrag,
            MaxKerbImpulseN = maxKerbImpulseN,
            MaxKerbBumpHeightM = maxKerbBump,
            AnyOnKerb = anyKerb
        };
    }

    public static void SolvePacejkaThermalWheel(
        in EraBakedConfig era,
        in GarageSetupStruct setup,
        in TireCompoundSpec comp,
        ref WheelCornerStruct w,
        float wheelRadiusM,
        float wheelInertiaKgM2,
        float vxLocalMps,
        float vzLocalMps,
        float driveTorqueNm,
        float brakeTorqueMagNm,
        float ambientTempC,
        float trackTempC,
        float dt)
    {
        float travelM = MathF.Abs(vzLocalMps) * dt;
        if (w.LastGroundHit.PicksUpMarbles && w.NormalLoadFzN > 100f)
            w.Marbles01 = System.Math.Clamp(w.Marbles01 + travelM * 0.018f, 0f, 1f);
        else if (w.NormalLoadFzN > 100f)
            w.Marbles01 = System.Math.Clamp(w.Marbles01 - travelM * 0.0045f, 0f, 1f);

        if (w.NormalLoadFzN <= 1f)
        {
            w.SlipRatio = 0f; w.SlipAngleRad = 0f; w.FxN = 0f; w.FyN = 0f; w.MzNm = 0f;
            w.IsLockedUp = false; w.IsAquaplaning = false;
            float netT = driveTorqueNm - MathF.Sign(w.OmegaRadS) * brakeTorqueMagNm;
            w.OmegaRadS += (netT / wheelInertiaKgM2) * dt;
            return;
        }

        float vLongRef = MathF.Max(1.35f, MathF.Abs(vzLocalMps));
        float rimSpeed = w.OmegaRadS * wheelRadiusM;
        float slipRatio = System.Math.Clamp((rimSpeed - vzLocalMps) / vLongRef, -1.5f, 1.5f);

        float slipAngle = (MathF.Abs(vzLocalMps) > 0.35f || MathF.Abs(vxLocalMps) > 0.35f)
            ? -MathF.Atan2(vxLocalMps, MathF.Max(0.65f, MathF.Abs(vzLocalMps)))
            : 0f;
        slipAngle = System.Math.Clamp(slipAngle, -1.1f, 1.1f);

        float planarSpd = MathF.Sqrt(vxLocalMps * vxLocalMps + vzLocalMps * vzLocalMps);
        float lowSpeedFade = DetMath.SmoothStep(0.10f, 1.40f, planarSpd);

        w.SlipRatio = slipRatio;
        w.SlipAngleRad = slipAngle;

        float loadRatio = (w.NormalLoadFzN - comp.ReferenceLoadN) / comp.ReferenceLoadN;
        float loadSens = System.Math.Clamp(1f - comp.LoadSensitivityFactor * loadRatio, 0.72f, 1.14f);

        ref readonly var supplier = ref TireSupplierSpec.Get(era.TireSupplier);
        // Scale the grip plateau about its centre. Physical tread damage still uses
        // the compound's material thresholds, even for a narrow operating window.
        float marginC = 0.5f * (comp.OptTempMaxC - comp.OptTempMinC) * (supplier.ThermalWindowWidthScale - 1f);
        float effTempC = 0.70f * w.SurfaceTempC + 0.30f * w.CarcassTempC;
        float thermMult = EvaluateThermalWindow(in comp, effTempC, marginC, supplier.WarmupRateScale)
            * (1f - 0.12f * w.Graining01) * (1f - 0.14f * w.Blistering01);
        w.ThermalGripMult = thermMult;

        float idealPress = era.YearStart < 1970 ? 1.85f : (era.YearStart >= 2022 ? 1.55f : 1.38f);
        float pDiff = MathF.Abs(setup.TirePressureBar - idealPress);
        float pressMult = System.Math.Clamp(1f - 0.14f * pDiff * pDiff, 0.88f, 1f);

        float wearMult = 1f - 0.28f * (w.Wear01 * w.Wear01);
        if (w.Wear01 > comp.CliffStart01)
            wearMult *= 1f - 0.45f * supplier.CliffSharpnessScale * DetMath.SmoothStep(comp.CliffStart01, 1f, w.Wear01);
        float flatMult = 1f - 0.10f * w.FlatSpot01 * (0.5f + 0.5f * MathF.Sin(w.SpinAngleRad));
        float marbleMult = 1f - 0.14f * w.Marbles01;

        // Off-line standing water aquaplaning physics
        float wetMult = 1f;
        w.IsAquaplaning = false;
        float waterMm = w.LastGroundHit.StandingWaterMm;
        if (waterMm > comp.WaterDrainageCapMm)
        {
            float excessMm = waterMm - comp.WaterDrainageCapMm;
            wetMult = System.Math.Clamp(1f / (1f + 0.38f * excessMm * (planarSpd / 34f)), 0.14f, 1f);
            if (wetMult < 0.52f && planarSpd > 32f)
                w.IsAquaplaning = true;
        }

        // Dynamic Camber lateral grip modifier (optimal negative camber around -2.5 to -3.5 deg boosts cornering Fy)
        float camberFactor = System.Math.Clamp(1f - 0.18f * MathF.Abs(w.DynamicCamberRad + 0.048f), 0.90f, 1.03f);

        // Transition on the local water film, independently of aquaplaning and the weather preset.
        float supplierGrip = DetMath.Lerp(supplier.DryGripScale, supplier.WetGripScale,
            DetMath.SmoothStep(0f, 0.5f, waterMm));
        float gripBase = era.EraMechanicalGripScale * loadSens * thermMult * pressMult * wearMult * flatMult
            * marbleMult * wetMult * w.LastGroundHit.FrictionMultiplier * supplierGrip;
        float dxPeak = comp.BaseMuLong * gripBase * w.NormalLoadFzN;
        float dyPeak = comp.BaseMuLat * gripBase * camberFactor * w.NormalLoadFzN;

        float fxPure = MagicFormula(slipRatio, comp.Bx, comp.Cx, dxPeak, comp.Ex);
        // Camber is measured inward at both wheels. Mirror the thrust in chassis coordinates.
        float side = w.MountLocalPos.X < 0f ? -1f : 1f;
        float camberThrust = side * comp.CamberStiffnessPerRad * w.DynamicCamberRad * w.NormalLoadFzN * 0.12f;
        float fyPure = (MagicFormula(slipAngle, comp.By, comp.Cy, dyPeak, comp.Ey) + camberThrust) * lowSpeedFade;

        // Combined Slip Friction Ellipse
        float nx = slipRatio / MathF.Max(0.03f, comp.PeakSlipRatio);
        float ny = slipAngle / MathF.Max(0.03f, comp.PeakSlipAngleRad);
        float nTot = MathF.Sqrt(nx * nx + ny * ny);

        float fxComb, fyComb;
        if (nTot > 1e-4f)
        {
            float wx = MathF.Abs(nx) / nTot;
            float wy = MathF.Abs(ny) / nTot;
            fxComb = fxPure * MathF.Sqrt(MathF.Max(0f, 1f - 0.78f * wy * wy));
            fyComb = fyPure * MathF.Sqrt(MathF.Max(0f, 1f - 0.82f * wx * wx));

            float ux = dxPeak > 1f ? fxComb / dxPeak : 0f;
            float uy = dyPeak > 1f ? fyComb / dyPeak : 0f;
            float uRad = MathF.Sqrt(ux * ux + uy * uy);
            if (uRad > 1f) { fxComb /= uRad; fyComb /= uRad; }
        }
        else
        {
            fxComb = fxPure; fyComb = fyPure;
        }

        // A stiff tyre near rolling contact can exchange more angular impulse in one
        // explicit step than the slip allows. Bound reaction by the torque required
        // to roll at patch speed, including external drive and braking.
        float resistance = comp.RollingResistance * w.LastGroundHit.RollingDragMultiplier * w.NormalLoadFzN * wheelRadiusM;
        float rollResNm = -MathF.Sign(w.OmegaRadS) * MathF.Min(resistance, MathF.Abs(w.OmegaRadS) * wheelInertiaKgM2 / dt);
        float netTorque = driveTorqueNm + rollResNm - MathF.Sign(vzLocalMps) * brakeTorqueMagNm;
        float rollingForce = ((rimSpeed - vzLocalMps) * wheelInertiaKgM2 / (dt * wheelRadiusM) + netTorque) / wheelRadiusM;
        float stableFx = System.Math.Clamp(fxComb, MathF.Min(0f, rollingForce), MathF.Max(0f, rollingForce));
        fxComb = DetMath.Lerp(stableFx, fxComb, DetMath.SmoothStep(6f, 15f, planarSpd));
        w.FxN = fxComb;
        w.FyN = fyComb;

        float trail = comp.PneumaticTrailMaxM * MathF.Cos(comp.Ct * MathF.Atan(comp.Bt * slipAngle));
        w.MzNm = -trail * fyComb;

        // Wheel Rotational Semi-Implicit Integration
        float roadReactNm = -fxComb * wheelRadiusM;
        float omegaNoBrake = w.OmegaRadS + ((driveTorqueNm + roadReactNm + rollResNm) / wheelInertiaKgM2) * dt;

        float maxStopBrake = MathF.Abs(omegaNoBrake) * wheelInertiaKgM2 / MathF.Max(1e-6f, dt);
        float appliedBrake = MathF.Min(brakeTorqueMagNm, maxStopBrake);
        float bSign = MathF.Abs(omegaNoBrake) > 1e-4f ? -MathF.Sign(omegaNoBrake) : 0f;

        w.OmegaRadS = omegaNoBrake + (bSign * appliedBrake / wheelInertiaKgM2) * dt;
        w.SpinAngleRad = (w.SpinAngleRad + w.OmegaRadS * dt) % (2f * MathF.PI);

        bool locked = vzLocalMps > 8f && brakeTorqueMagNm > 120f && MathF.Abs(w.OmegaRadS * wheelRadiusM) < 0.18f * vzLocalMps;
        w.IsLockedUp = locked;
        if (locked)
        {
            float grind = (w.NormalLoadFzN / 4000f) * (vzLocalMps / 45f);
            w.FlatSpot01 = System.Math.Clamp(w.FlatSpot01 + 0.22f * grind * dt, 0f, 1f);
        }

        // Two-Layer Thermodynamics (Surface vs. Carcass) + Water Cooling
        float frictionW = MathF.Abs(fxComb) * MathF.Abs(rimSpeed - vzLocalMps) + MathF.Abs(fyComb) * MathF.Abs(vxLocalMps);
        UpdateTreadCondition(ref w, in comp, frictionW, nTot, travelM, dt);
        float hystW = 0.0024f * w.NormalLoadFzN * MathF.Abs(rimSpeed);
        float brakeRadW = MathF.Max(0f, (w.BrakeTempC - w.CarcassTempC) * 1.12f);

        // VehiclePhysicsState mounts FL/FR at positive Z and RL/RR at negative Z.
        // Scale generated heat only. Conduction must transfer equal energy between layers.
        float axleBias = w.MountLocalPos.Z >= 0f ? era.FrontRearThermalBias : -era.FrontRearThermalBias;
        float heatScale = supplier.WarmupRateScale * era.TireHeatGenerationScale * (1f + axleBias);
        float cooling = era.TireCoolingDuctEfficiency * (1f + 0.40f * DuctOffset(in setup));
        float waterCoolBoost = 1f + 0.45f * waterMm;
        float airW = (14f + 1.35f * planarSpd) * waterCoolBoost * (w.SurfaceTempC - ambientTempC) * cooling;
        float roadW = 28f * waterCoolBoost * (w.SurfaceTempC - trackTempC);
        float condW = comp.ConductanceSurfToCarcassWPerC * (w.SurfaceTempC - w.CarcassTempC);
        float carcAirW = (4.5f + 0.35f * planarSpd) * (w.CarcassTempC - ambientTempC) * cooling;

        float surfaceW = 0.78f * frictionW * heatScale - airW - roadW - condW;
        float carcassW = (0.22f * frictionW + hystW + brakeRadW) * heatScale + condW - carcAirW;
        w.SurfaceTempC = System.Math.Clamp(w.SurfaceTempC + surfaceW / comp.SurfaceThermalMassJPerC * dt, ambientTempC - 2f, 210f);
        w.CarcassTempC = System.Math.Clamp(w.CarcassTempC + carcassW / comp.CarcassThermalMassJPerC * dt, ambientTempC - 2f, 175f);

        float hotPen = 1f + 0.025f * MathF.Max(0f, w.SurfaceTempC - (comp.OptTempMaxC + marginC));
        float wear = (frictionW * dt * 1e-6f) * comp.WearRatePerMJ * supplier.WearRateScale
            * hotPen * (1f + 0.75f * w.Blistering01);
        w.Wear01 = System.Math.Clamp(w.Wear01 + wear, 0f, 1f);
    }

    private static void UpdateTreadCondition(ref WheelCornerStruct wheel, in TireCompoundSpec comp,
        float frictionW, float normalizedSlip, float travelM, float dt)
    {
        // Slip work already reflects the contact load. Ignore the small losses of clean rolling.
        float coldC = comp.OptTempMinC - 8f - wheel.SurfaceTempC;
        if (coldC > 0f && frictionW > 500f && wheel.NormalLoadFzN > 100f)
        {
            float shear = MathF.Min(1f, (frictionW - 500f) / 20000f);
            float growth = 0.12f * shear * MathF.Min(1f, coldC / 16f);
            wheel.Graining01 = MathF.Min(1f, wheel.Graining01 + growth * dt);
        }
        else if (wheel.Graining01 > 0f && normalizedSlip < 0.5f && wheel.NormalLoadFzN > 100f
            && wheel.SurfaceTempC >= comp.OptTempMinC && wheel.SurfaceTempC <= comp.OptTempMaxC)
        {
            // Grains scrub off with distance, never while stationary.
            wheel.Graining01 = MathF.Max(0f, wheel.Graining01 - travelM / 900f);
        }

        // Integrate carcass heat exposure in degree-seconds. Cooling stops further
        // blister growth, but only replacing the tyre removes existing damage.
        float excessC = wheel.CarcassTempC - (comp.OptTempMaxC + 12f);
        if (excessC > 0f)
            wheel.Blistering01 = MathF.Min(1f, wheel.Blistering01 + MathF.Min(20f, excessC) * 0.002f * dt);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float MagicFormula(float slip, float B, float C, float D, float E)
    {
        float bx = B * slip;
        return D * MathF.Sin(C * MathF.Atan(bx - E * (bx - MathF.Atan(bx))));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateThermalWindow(in TireCompoundSpec c, float t, float marginC, float warmupRate)
    {
        float minC = c.OptTempMinC - marginC;
        float maxC = c.OptTempMaxC + marginC;
        if (t >= minC && t <= maxC) return 1f;
        if (t < minC)
        {
            float d = System.Math.Clamp((minC - t) / 45f, 0f, 1f);
            // Faster warm-up also softens the cold penalty, without exceeding peak grip.
            float coldLossScale = 1f - 2.5f * (warmupRate - 1f);
            return 1f - c.ColdGripLossMax * d * d * coldLossScale;
        }
        float ex = System.Math.Clamp((t - maxC) / 38f, 0f, 1.25f);
        return MathF.Max(0.68f, 1f - c.OverheatGripLossMax * ex);
    }

    private static float DuctOffset(in GarageSetupStruct setup) =>
        float.IsFinite(setup.BrakeTireDuctOpening01)
            ? System.Math.Clamp(setup.BrakeTireDuctOpening01, 0f, 1f) - 0.5f : 0f;

    public static void SolveEraAerodynamics(
        in EraBakedConfig era,
        in GarageSetupStruct setup,
        bool prevVenturiSeparated,
        float fwdSpeedMps,
        float latSpeedMps,
        float frontRideHM,
        float rearRideHM,
        float maxKerbBumpM,
        float pitchRad,
        float rollRad,
        float throttle01,
        float engineRpm,
        float gapAheadSec,
        float wakeAlign01,
        bool drsPermitted,
        bool modeX2026Permitted,
        bool brakingOrHighCornering,
        float altitudeM,
        float ambientTempC,
        out AeroStepOutput aero) =>
        SolveEraAerodynamics(in era, in setup, prevVenturiSeparated, fwdSpeedMps, latSpeedMps,
            frontRideHM, rearRideHM, maxKerbBumpM, pitchRad, rollRad, throttle01, engineRpm, gapAheadSec,
            wakeAlign01, drsPermitted, modeX2026Permitted, brakingOrHighCornering, altitudeM, ambientTempC,
            default, out aero);

    public static void SolveEraAerodynamics(
        in EraBakedConfig era,
        in GarageSetupStruct setup,
        bool prevVenturiSeparated,
        float fwdSpeedMps,
        float latSpeedMps,
        float frontRideHM,
        float rearRideHM,
        float maxKerbBumpM,
        float pitchRad,
        float rollRad,
        float throttle01,
        float engineRpm,
        float gapAheadSec,
        float wakeAlign01,
        bool drsPermitted,
        bool modeX2026Permitted,
        bool brakingOrHighCornering,
        float altitudeM,
        float ambientTempC,
        in VehicleDamageState damage,
        out AeroStepOutput aero)
    {
        float rho = AirDensityKgM3(altitudeM, ambientTempC);
        float q = 0.5f * rho * (fwdSpeedMps * fwdSpeedMps + 0.35f * latSpeedMps * latSpeedMps);

        float avgRH = 0.45f * frontRideHM + 0.55f * rearRideHM;
        float geMult = 1f;
        bool choked = false;
        bool venturiSeparated = prevVenturiSeparated;
        bool skirtBroken = false;

        if (era.GroundEffectPeakMultiplier > 1.01f && (era.BaseClFront + era.BaseClRear) > 0.05f)
        {
            float hOpt = MathF.Max(0.015f, era.OptimalRideHeightM);
            // A torn diffuser stalls at higher clearance.
            float hChoke = MathF.Max(0.006f, era.GroundEffectChokeHeightM) + damage.FloorDiffuserDamage01 * 0.008f;
            float hReattach = hChoke + 0.0055f; // Boundary-layer reattachment hysteresis gap (+5.5 mm)
            float effectiveThroatH = era.PorpoisingSensitivity > 0.45f ? rearRideHM : MathF.Min(avgRH, rearRideHM);

            if (effectiveThroatH <= hChoke && fwdSpeedMps > 55f)
            {
                venturiSeparated = true;
            }
            else if (effectiveThroatH >= hReattach || fwdSpeedMps < 45f)
            {
                venturiSeparated = false;
            }

            if (venturiSeparated && era.PorpoisingSensitivity > 0.45f)
            {
                // Diffuser boundary-layer stall: suction drops sharply until chassis rebounds to hReattach!
                choked = true;
                geMult = 1f - 0.62f * System.Math.Clamp(era.PorpoisingSensitivity, 0.45f, 1f);
            }
            else if (effectiveThroatH < hChoke)
            {
                choked = true;
                float ratio = System.Math.Clamp(effectiveThroatH / hChoke, 0f, 1f);
                geMult = DetMath.Lerp(0.65f, era.GroundEffectPeakMultiplier, ratio * ratio);
            }
            else if (era.HasSlidingSkirts && (avgRH > era.SkirtUnsealHeightM || maxKerbBumpM > 0.026f || MathF.Abs(rollRad) > 0.048f))
            {
                // Era 4 (1977-1982): lateral sliding skirt unseals over kerbs -> abrupt downforce stall!
                skirtBroken = true;
                geMult = 0.38f;
            }
            else
            {
                float dh = (avgRH - hOpt) / 0.032f;
                geMult = 1f + (era.GroundEffectPeakMultiplier - 1f) * MathF.Exp(-dh * dh);
            }
        }

        geMult *= 1f - 0.45f * damage.FloorDiffuserDamage01;
        float yawRad = fwdSpeedMps > 3f ? MathF.Atan2(MathF.Abs(latSpeedMps), fwdSpeedMps) : 0f;
        float yawEff = System.Math.Clamp(1f - 0.55f * MathF.Sin(yawRad), 0.65f, 1f);
        float rollEff = System.Math.Clamp(1f - 1.4f * MathF.Abs(rollRad), 0.80f, 1f);
        float pitchShift = System.Math.Clamp(-pitchRad * 2.2f, -0.14f, 0.16f);

        float clF = era.BaseClFront * setup.FrontWingScale * geMult * yawEff * rollEff * (1f + pitchShift);
        float clR = era.BaseClRear * setup.RearWingScale * geMult * yawEff * rollEff * (1f - 0.65f * pitchShift);
        float wingCdDelta = 0.14f * era.BaseCd * ((setup.FrontWingScale - 1f) * 0.35f + (setup.RearWingScale - 1f) * 0.65f);
        float cd = MathF.Max(0.28f, era.BaseCd + wingCdDelta) * (1f + 0.22f * MathF.Sin(yawRad));

        if (era.HasBlownDiffuser && engineRpm > era.IdleRpm * 1.2f)
        {
            clR += era.BlownDiffuserClRearBonus * System.Math.Clamp(throttle01, 0f, 1f) * System.Math.Clamp(engineRpm / era.MaxRpm, 0.25f, 1f);
        }

        bool drs = false;
        ActiveAero2026Mode mode26 = ActiveAero2026Mode.ModeZ_CornerHighDownforce;
        if (era.Has2026ActiveAeroXZ)
        {
            clF *= setup.ActiveAeroZBalance2026;
            if (modeX2026Permitted && !brakingOrHighCornering && !damage.RearWingBlocked)
            {
                mode26 = ActiveAero2026Mode.ModeX_StraightLowDrag;
                cd *= (1f - era.ModeXCdReductionFraction);
                clF *= (1f - era.ModeXClReductionFraction);
                clR *= (1f - era.ModeXClReductionFraction);
            }
        }
        else if (era.HasDrs && drsPermitted && !brakingOrHighCornering && !damage.RearWingBlocked)
        {
            drs = true;
            cd = MathF.Max(0.30f, cd - era.DrsCdReduction);
            clR = MathF.Max(0.15f, clR - era.DrsClRearReduction);
        }

        float frontLoss = damage.FrontWingDamage01;
        float rearLoss = damage.RearWingDetached ? 1f : damage.RearWingDamage01;
        clF *= 1f - 0.72f * frontLoss;
        clR *= 1f - 0.66f * rearLoss;
        cd += 0.09f * frontLoss + 0.12f * rearLoss + 0.045f * damage.FloorDiffuserDamage01
            + 0.06f * (damage.SidepodLeftDamage01 + damage.SidepodRightDamage01);
        cd += 0.012f * DuctOffset(in setup); // +/-0.006 Cd, neutral at half opening.

        float dirtyLoss = 0f, tow = 0f;
        if (gapAheadSec > 0.01f && gapAheadSec < 2.0f && fwdSpeedMps > 22f)
        {
            float prox = (1f - gapAheadSec / 2.0f) * System.Math.Clamp(wakeAlign01, 0f, 1f);
            dirtyLoss = era.DirtyAirDownforceLossMax * prox;
            tow = era.SlipstreamDragReductionMax * prox;
            clF *= (1f - MathF.Min(0.65f, dirtyLoss * 1.12f));
            clR *= (1f - MathF.Min(0.60f, dirtyLoss * 0.90f));
            cd *= (1f - MathF.Min(0.40f, tow));
        }

        float fDf = q * era.FrontalAreaM2 * MathF.Max(0f, clF);
        float rDf = q * era.FrontalAreaM2 * MathF.Max(0f, clR);
        aero = new AeroStepOutput
        {
            AirDensityKgM3 = rho,
            FrontDownforceN = fDf,
            RearDownforceN = rDf,
            TotalDownforceN = fDf + rDf,
            DragForceN = q * era.FrontalAreaM2 * cd,
            EffectiveCd = cd,
            GroundEffectMultiplier = geMult,
            IsAeroChoked = choked,
            IsVenturiSeparated = venturiSeparated,
            IsSkirtUnsealed = skirtBroken,
            DirtyAirLoss01 = dirtyLoss,
            SlipstreamTow01 = tow,
            DrsActive = drs,
            Mode2026 = mode26
        };
    }

    private static float AirDensityKgM3(float altitudeM, float ambientTempC)
    {
        float tempK = ambientTempC + 273.15f;
        float pressPa = 101325f * MathF.Pow(1f - 2.25577e-5f * System.Math.Clamp(altitudeM, -100f, 4000f), 5.25588f);
        return pressPa / (287.058f * tempK);
    }

    // Lumped heat balance. Flow and thermal time constants are simulation
    // estimates, with nominal heat rejection at 185 km/h and 24 °C, sea level.
    private static void SolvePowertrainTemperatures(
        in EraBakedConfig era, ref PowertrainRuntimeStruct pt,
        in VehicleDamageState damage, in ComponentHealthState components,
        float speedKph, float load, float gapAheadSec, float dirtyAirLoss01, float wakeAlign01,
        float altitudeM, float ambientTempC, bool stopped, float dt)
    {
        float wake = 0f;
        if (gapAheadSec > 0f && gapAheadSec < 1.8f && wakeAlign01 > 0.15f)
        {
            // The hot exhaust plume also reaches cars with little aerodynamic wake loss.
            float proximity = 1f - gapAheadSec / 1.8f;
            float alignment = DetMath.InverseLerp(0.15f, 1f, wakeAlign01);
            wake = MathF.Min(1f, proximity * alignment * (1f + dirtyAirLoss01));
        }
        pt.DirtyAirHeatFactor01 = wake;
        pt.IntakeAirTempC = DetMath.Lerp(pt.IntakeAirTempC, ambientTempC + 18f * wake, dt / 1.2f);

        float relativeDensity = AirDensityKgM3(altitudeM, ambientTempC) / 1.184f;
        float airFlow = MathF.Min(1f, (0.40f + 0.60f * MathF.Min(1f, speedKph / 185f)) * relativeDensity);
        float radiatorLoss = MathF.Max(damage.SidepodLeftDamage01, damage.SidepodRightDamage01);
        if (components.Has(MechanicalFailureFlags.RadiatorLeak))
            radiatorLoss = 1f;
        pt.CoolingEfficiency01 = airFlow * (1f - 0.38f * wake) * (1f - 0.55f * radiatorLoss);

        // The radiator carries about 70% of the modeled heat transfer. The rest
        // exits through other paths (block, oil cooler). The thermostat caps
        // cooling at light load. A derated engine generates less waste heat.
        float conductance = 0.30f + 0.70f * pt.CoolingEfficiency01;
        load *= (0.8f + 0.2f * pt.EngineRpm / era.MaxRpm) * (0.65f + 0.35f * pt.ThermalPowerScale01);
        float coolantTarget = stopped ? ambientTempC : MathF.Max(91f, pt.IntakeAirTempC + (28f + 46f * load) / conductance);
        pt.CoolantTempC = DetMath.Lerp(pt.CoolantTempC, coolantTarget, dt * conductance / 14f);
        float oilTarget = stopped ? ambientTempC : pt.CoolantTempC + 15f + 3f * load;
        pt.OilTempC = DetMath.Lerp(pt.OilTempC, oilTarget, dt / 18f);
        if (era.HasKers || era.HasErsHybrid || era.Has2026Hybrid5050)
        {
            float ratedKw = era.HasKers ? era.KersPowerKw : era.MguKPowerKw;
            float electricalLoad = MathF.Abs(pt.ElectricPowerKw) / MathF.Max(1f, ratedKw);
            float ersTarget = stopped ? ambientTempC : pt.IntakeAirTempC + (12f + 22f * load + 11f * electricalLoad) / conductance;
            pt.ErsTempC = DetMath.Lerp(pt.ErsTempC, ersTarget, dt / 12f);
        }

        float excessC = MathF.Max(pt.CoolantTempC - 112f, pt.OilTempC - 128f);
        pt.ThermalPowerScale01 = DetMath.Lerp(1f, 0.68f, excessC / 26f);
    }

    public static void SolvePowertrainAndBrakes(
        in EraBakedConfig era,
        in GarageSetupStruct setup,
        ref PowertrainRuntimeStruct pt,
        ref float mechClutchGearWear01,
        out bool antiStallActive,
        bool autoGearboxAssisted,
        float throttle01,
        float brake01,
        float manualClutchDisengage01, // 0.0 = fully engaged, 1.0 = clutch pedal pressed!
        in FloatArray4 absScales,
        float tcScale01,
        bool overtakeHeld,
        float gapAheadSec,
        bool pitLimiterOn,
        float speedMps,
        Span<WheelCornerStruct> wheels,
        float ambientTempC,
        float dt,
        out float driveTorqueRL,
        out float driveTorqueRR,
        out FloatArray4 brakeTorquesOut)
        => SolvePowertrainAndBrakes(in era, in setup, ref pt, ref mechClutchGearWear01, out antiStallActive,
            autoGearboxAssisted, throttle01, brake01, manualClutchDisengage01, in absScales, tcScale01,
            overtakeHeld, gapAheadSec, pitLimiterOn, speedMps, wheels, ambientTempC, dt,
            0f, 0f, 0f, default, default, false, 0u, out driveTorqueRL, out driveTorqueRR, out brakeTorquesOut);

    public static void SolvePowertrainAndBrakes(
        in EraBakedConfig era,
        in GarageSetupStruct setup,
        ref PowertrainRuntimeStruct pt,
        ref float mechClutchGearWear01,
        out bool antiStallActive,
        bool autoGearboxAssisted,
        float throttle01,
        float brake01,
        float manualClutchDisengage01,
        in FloatArray4 absScales,
        float tcScale01,
        bool overtakeHeld,
        float gapAheadSec,
        bool pitLimiterOn,
        float speedMps,
        Span<WheelCornerStruct> wheels,
        float ambientTempC,
        float dt,
        float dirtyAirLoss01,
        float wakeAlign01,
        float altitudeM,
        in VehicleDamageState damage,
        in ComponentHealthState components,
        bool isRetiredDnf,
        uint tick,
        out float driveTorqueRL,
        out float driveTorqueRR,
        out FloatArray4 brakeTorquesOut)
    {
        isRetiredDnf |= damage.IsTerminalFailure || damage.WheelDetachedMask != 0 ||
            components.Has(MechanicalFailureFlags.IceBlownTerminal | MechanicalFailureFlags.GearboxStuckTerminal);
        float speedKph = speedMps * 3.6f;
        float throt = System.Math.Clamp(throttle01, 0f, 1f);
        float brk = System.Math.Clamp(brake01, 0f, 1f);

        if (pitLimiterOn && speedKph > 79.5f)
            throt = System.Math.Clamp(throt * (1f - 0.85f * (speedKph - 79.5f)), 0f, 0.18f);
        if (pt.FuelRemainingKg <= 0.001f || isRetiredDnf)
            throt = 0f;

        if (isRetiredDnf)
        {
            pt.PendingGear = pt.CurrentGear;
            pt.ShiftCutTimerSec = 0f;
        }
        else if (components.Has(MechanicalFailureFlags.GearboxMissingGears))
        {
            // Also catch a failure that occurs during a shift to the top ratio.
            int lastGear = System.Math.Max(1, era.ForwardGearCount - 1);
            pt.CurrentGear = System.Math.Min(pt.CurrentGear, lastGear);
            pt.PendingGear = System.Math.Min(pt.PendingGear, lastGear);
        }

        bool shiftingCut = false;
        if (pt.ShiftCutTimerSec > 0f)
        {
            pt.ShiftCutTimerSec -= dt;
            shiftingCut = true;
            if (pt.ShiftCutTimerSec <= 0f)
            {
                pt.ShiftCutTimerSec = 0f;
                pt.CurrentGear = pt.PendingGear;
                shiftingCut = false;
            }
        }

        // Manual H-Pattern mechanical wear ONLY if manual gearbox assist is OFF and player flat-shifts without lifting/clutch!
        if (!autoGearboxAssisted && shiftingCut && era.GearboxType == GearboxMechanismType.ManualHPattern && throt > 0.85f && manualClutchDisengage01 < 0.25f)
        {
            mechClutchGearWear01 = System.Math.Clamp(mechClutchGearWear01 + 0.015f * dt, 0f, 1f);
        }

        ReadOnlySpan<float> gears = era.GearRatios;
        float totalRatio = 0f;
        if (pt.CurrentGear > 0 && pt.CurrentGear <= era.ForwardGearCount)
            totalRatio = gears[pt.CurrentGear - 1] * era.FinalDriveRatio * setup.FinalDriveScale;
        else if (pt.CurrentGear == -1)
            totalRatio = -era.ReverseGearRatio * era.FinalDriveRatio * setup.FinalDriveScale;

        int driven = era.FrontWheelDrive ? 0 : 2;
        float axleOmega = 0.5f * (wheels[driven].OmegaRadS + wheels[driven + 1].OmegaRadS);
        float wheelDrivenRpm = MathF.Abs(axleOmega * totalRatio) * DetMath.RadSToRpm;

        // Manual Clutch Bite-Point + Anti-Stall Protection
        antiStallActive = false;
        float userClutchEngage = 1f - System.Math.Clamp(manualClutchDisengage01, 0f, 1f);
        float launchThreshRpm = era.IdleRpm * 1.28f;

        if (isRetiredDnf)
        {
            pt.ClutchEngagement01 = 0f;
            pt.EngineRpm = MathF.Max(0f, pt.EngineRpm - era.MaxRpm * dt);
        }
        else if (MathF.Abs(totalRatio) < 1e-4f || shiftingCut || userClutchEngage < 0.05f)
        {
            pt.ClutchEngagement01 = 0f;
            float freeRpm = era.IdleRpm + throt * (era.MaxRpm - era.IdleRpm) * 0.72f;
            pt.EngineRpm += (freeRpm - pt.EngineRpm) * MathF.Min(1f, 11f * dt);
        }
        else if (wheelDrivenRpm < launchThreshRpm)
        {
            if (wheelDrivenRpm < era.IdleRpm * 0.65f && throt < 0.08f)
            {
                antiStallActive = true;
                pt.ClutchEngagement01 = 0f;
                pt.EngineRpm = era.IdleRpm;
            }
            else
            {
                float autoSlip = System.Math.Clamp(wheelDrivenRpm / launchThreshRpm, 0.28f, 1f);
                pt.ClutchEngagement01 = MathF.Min(userClutchEngage, autoSlip);
                float slipRpm = era.IdleRpm + throt * (MathF.Min(era.MaxRpm * 0.60f, era.IdleRpm * 2.8f) - era.IdleRpm);
                pt.EngineRpm = MathF.Max(wheelDrivenRpm, slipRpm);

                // Clutch overheating wear if holding high RPM against partially slipped clutch
                if (manualClutchDisengage01 > 0.15f && manualClutchDisengage01 < 0.85f && throt > 0.8f)
                    mechClutchGearWear01 = System.Math.Clamp(mechClutchGearWear01 + 0.008f * dt, 0f, 1f);
            }
        }
        else
        {
            pt.ClutchEngagement01 = userClutchEngage;
            float blend = MathF.Min(1f, dt / MathF.Max(0.002f, era.FlywheelInertiaKgM2 * 0.035f)) * userClutchEngage;
            pt.EngineRpm = DetMath.Lerp(pt.EngineRpm, wheelDrivenRpm, blend);
        }

        if (!isRetiredDnf)
            pt.EngineRpm = System.Math.Clamp(pt.EngineRpm, era.IdleRpm * 0.85f, era.MaxRpm * 1.03f);

        float baseTorque = DetMath.EvaluateTorqueCurve(in era.TorqueCurve, era.TorqueCurveCount, pt.EngineRpm);
        float boostMult = 1f;
        if (era.IsTurbocharged)
        {
            if (isRetiredDnf || components.Has(MechanicalFailureFlags.TurboLagOrWasteGateFault))
            {
                // On fixed-boost MGU-H cars Min == Default (the setup limit).
                // A failed wastegate also loses at least 25% of gauge pressure.
                float limpBoostBar = 1f + 0.75f * (era.DefaultBoostBar - 1f);
                pt.CurrentBoostBar = MathF.Min(era.MinBoostBar, limpBoostBar);
                boostMult = pt.CurrentBoostBar / MathF.Max(0.5f, era.DefaultBoostBar);
            }
            else if (era.HasMguH)
            {
                pt.CurrentBoostBar = setup.TurboBoostBar;
                boostMult = setup.TurboBoostBar / MathF.Max(0.5f, era.DefaultBoostBar);
            }
            else
            {
                float spool = DetMath.SmoothStep(era.TurboSpoolThresholdRpm * 0.72f, era.TurboSpoolThresholdRpm * 1.22f, pt.EngineRpm);
                float targetB = era.MinBoostBar + (setup.TurboBoostBar - era.MinBoostBar) * throt * spool;
                float tau = throt > 0.25f ? MathF.Max(0.04f, era.TurboLagTimeConstantSec) : MathF.Max(0.04f, era.TurboLagTimeConstantSec * 0.35f);
                pt.CurrentBoostBar += (targetB - pt.CurrentBoostBar) * MathF.Min(1f, dt / tau);
                // The full-throttle torque curve already includes off-boost output
                // at low RPM. Compare manifold pressure to its reference at this RPM.
                float nominalBoost = DetMath.Lerp(era.MinBoostBar, era.DefaultBoostBar, spool);
                boostMult = pt.CurrentBoostBar / MathF.Max(0.5f, nominalBoost);
            }
        }
        else
        {
            pt.CurrentBoostBar = 1f;
        }

        float revLim = pt.EngineRpm >= era.MaxRpm
            ? System.Math.Clamp(1f - (pt.EngineRpm - era.MaxRpm) / (era.MaxRpm * 0.015f), 0f, 1f)
            : 1f;

        float boostFuel = era.IsTurbocharged ? MathF.Pow(MathF.Max(1f, pt.CurrentBoostBar / MathF.Max(1f, era.DefaultBoostBar)), 1.35f) : 1f;
        SolvePowertrainTemperatures(in era, ref pt, in damage, in components, speedKph, throt * boostFuel,
            gapAheadSec, dirtyAirLoss01, wakeAlign01, altitudeM, ambientTempC, isRetiredDnf, dt);

        float intakeDensityRatio = (273.15f + ambientTempC) / (273.15f + MathF.Max(ambientTempC, pt.IntakeAirTempC));
        float wearPowerLoss = 1f - 0.22f * mechClutchGearWear01;
        float iceDriveNm = baseTorque * boostMult * throt * revLim * wearPowerLoss * intakeDensityRatio * pt.ThermalPowerScale01;
        if (components.Has(MechanicalFailureFlags.IceCylinderMisfire))
            iceDriveNm *= (tick & 8u) == 0 ? 0.75f : 0.82f;
        float iceBrakeNm = (1f - throt) * era.EngineBrakingTorqueNm * (pt.EngineRpm / era.MaxRpm);
        // Engine braking only reaches the wheels on overrun. While slipping
        // against a faster engine, a starting clutch cannot pull the car backward.
        if (wheelDrivenRpm < launchThreshRpm && wheelDrivenRpm < pt.EngineRpm)
            iceBrakeNm = 0f;
        float netIceNm = shiftingCut || isRetiredDnf ? 0f : (iceDriveNm - iceBrakeNm);

        float engOmega = MathF.Max(100f, pt.EngineRpm * DetMath.RpmToRadS);
        pt.IcePowerKw = (MathF.Max(0f, netIceNm) * engOmega) * 0.001f;

        // KERS / ERS / 2026 50-50 Manual Override Mode (337 km/h)
        float elecNm = 0f;
        pt.ElectricPowerKw = 0f;
        pt.ManualOverride2026Active = false;

        bool electricEnabled = !isRetiredDnf && !components.Has(MechanicalFailureFlags.ErsMguKOffline);
        float electricScale = DetMath.Lerp(1f, 0.40f, (pt.ErsTempC - 80f) / 26f);
        if (electricEnabled && era.HasKers)
        {
            if (overtakeHeld && throt > 0.55f && !shiftingCut && pt.BatteryEnergyKj > 0.5f && pt.KersUsedThisLapKj < era.KersMaxEnergyPerLapKj)
            {
                float kw = era.KersPowerKw * electricScale;
                pt.BatteryEnergyKj = MathF.Max(0f, pt.BatteryEnergyKj - kw * dt);
                pt.KersUsedThisLapKj += kw * dt;
                pt.ElectricPowerKw = kw;
                elecNm = (kw * 1000f) / engOmega;
            }
            else if (brk > 0.15f && speedKph > 55f)
            {
                float harv = MathF.Min(era.KersPowerKw * 0.85f, brk * era.KersPowerKw);
                pt.BatteryEnergyKj = MathF.Min(era.KersMaxEnergyPerLapKj, pt.BatteryEnergyKj + harv * dt);
                pt.ElectricPowerKw = -harv;
            }
        }
        else if (electricEnabled && era.Has2026Hybrid5050)
        {
            bool mom = era.Has2026ManualOverride && overtakeHeld && gapAheadSec > 0.01f && gapAheadSec <= 1.0f;
            float modeScale = setup.ErsMode switch
            {
                ErsMapMode.Recharge => 0.35f,
                ErsMapMode.Balanced => 0.78f,
                _ => 1.0f
            };
            if (mom) modeScale = 1.0f;

            if (throt > 0.12f && !shiftingCut && pt.BatteryEnergyKj > 1f)
            {
                float taper;
                if (mom)
                {
                    pt.ManualOverride2026Active = true;
                    taper = speedKph <= 337f ? 1f : System.Math.Clamp(1f - (speedKph - 337f) / 18f, 0f, 1f);
                }
                else
                {
                    taper = speedKph <= 290f ? 1f : System.Math.Clamp(1f - (speedKph - 290f) / 55f, 0f, 1f);
                }
                float kw = era.MguKPowerKw * modeScale * throt * taper * electricScale;
                pt.BatteryEnergyKj = MathF.Max(0f, pt.BatteryEnergyKj - kw * dt);
                pt.ElectricPowerKw = kw;
                elecNm = (kw * 1000f) / engOmega;
            }
            else if ((brk > 0.08f || throt < 0.05f) && speedKph > 45f)
            {
                float regen = era.MguKPowerKw * System.Math.Clamp(brk * 0.90f + (1f - throt) * 0.22f, 0f, 1f);
                pt.BatteryEnergyKj = MathF.Min(era.BatteryCapacityKj, pt.BatteryEnergyKj + regen * dt);
                pt.ElectricPowerKw = -regen;
            }
        }
        else if (electricEnabled && era.HasErsHybrid)
        {
            float modeScale = setup.ErsMode switch
            {
                ErsMapMode.Recharge => 0.20f,
                ErsMapMode.Balanced => 0.68f,
                _ => 1.0f
            };
            if (overtakeHeld) modeScale = 1.0f;

            if (throt > 0.20f && !shiftingCut && pt.BatteryEnergyKj > 1f)
            {
                float kw = era.MguKPowerKw * modeScale * throt * electricScale;
                float draw = era.HasMguH ? 0.65f : 1.0f;
                pt.BatteryEnergyKj = MathF.Max(0f, pt.BatteryEnergyKj - kw * draw * dt);
                pt.ElectricPowerKw = kw;
                elecNm = (kw * 1000f) / engOmega;
            }
            else if (brk > 0.10f && speedKph > 50f)
            {
                float harv = era.MguKPowerKw * brk;
                pt.BatteryEnergyKj = MathF.Min(era.BatteryCapacityKj, pt.BatteryEnergyKj + harv * dt);
                pt.ElectricPowerKw = -harv;
            }
        }

        float fuelRate = (era.BaseFuelBurnKgPerMinFullThrottle / 60f) * (0.08f + 0.92f * throt) * (pt.EngineRpm / era.MaxRpm) * boostFuel;
        if (!isRetiredDnf)
            pt.FuelRemainingKg = MathF.Max(0f, pt.FuelRemainingKg - fuelRate * dt);
        pt.OilPressureBar = isRetiredDnf ? 0f : 2.1f + 4.8f * (pt.EngineRpm / era.MaxRpm);

        float axleTorque = (netIceNm + elecNm) * System.Math.Clamp(tcScale01, 0f, 1f) * totalRatio * (pt.ClutchEngagement01 > 0.05f ? MathF.Max(0.35f, pt.ClutchEngagement01) : 0f);
        float omegaDiff = wheels[driven].OmegaRadS - wheels[driven + 1].OmegaRadS;
        float ramp = axleTorque >= 0f ? setup.DiffPowerLock : setup.DiffCoastLock;
        float maxLock = setup.DiffPreloadNm + ramp * MathF.Abs(axleTorque) * 0.5f;
        float visc = isRetiredDnf ? 0f : System.Math.Clamp(omegaDiff * 145f, -maxLock, maxLock);

        driveTorqueRL = 0.5f * axleTorque - visc;
        driveTorqueRR = 0.5f * axleTorque + visc;

        // Thermal Brakes (Drum / Steel / Carbon-Carbon)
        float fScale = setup.BrakeBiasFront / MathF.Max(0.1f, era.DefaultBrakeBiasFront);
        float rScale = (1f - setup.BrakeBiasFront) / MathF.Max(0.1f, 1f - era.DefaultBrakeBiasFront);
        ReadOnlySpan<float> absSpan = absScales;

        brakeTorquesOut = default;
        Span<float> bOut = brakeTorquesOut;

        float discMass = era.BrakeType switch
        {
            BrakeMaterialType.HistoricalDrum => 1650f,
            BrakeMaterialType.VentedSteelDisc => 2900f,
            _ => 1350f
        };
        float ductCool = era.BrakeType switch
        {
            BrakeMaterialType.HistoricalDrum => 4f + 0.25f * speedMps,
            BrakeMaterialType.VentedSteelDisc => 11f + 0.95f * speedMps,
            _ => 15f + 1.85f * speedMps
        };

        for (int i = 0; i < 4; i++)
        {
            ref WheelCornerStruct w = ref wheels[i];
            bool isF = i < 2;
            float rawB = brk * (isF ? era.MaxBrakeTorqueFrontNm * fScale : era.MaxBrakeTorqueRearNm * rScale) * absSpan[i];
            float eff = 1f;

            if (era.BrakeType == BrakeMaterialType.CarbonCarbonDisc && w.BrakeTempC < 260f)
                eff = DetMath.Lerp(0.74f, 1f, DetMath.InverseLerp(80f, 260f, w.BrakeTempC));

            if (w.BrakeTempC > era.BrakeFadeStartTempC)
            {
                float span = era.BrakeType == BrakeMaterialType.HistoricalDrum ? 190f : 350f;
                float minF = era.BrakeType == BrakeMaterialType.HistoricalDrum ? 0.36f : 0.58f;
                eff *= System.Math.Clamp(1f - 0.55f * ((w.BrakeTempC - era.BrakeFadeStartTempC) / span), minF, 1f);
            }

            if (components.Has(MechanicalFailureFlags.BrakeFailure) &&
                (components.BrakeFailureMask == 0 ? isF : (components.BrakeFailureMask & (1 << i)) != 0))
                eff *= 0.08f;
            w.BrakeEfficiency01 = eff;
            float finalB = rawB * eff;
            bOut[i] = finalB;

            float heatW = finalB * MathF.Abs(w.OmegaRadS);
            float coolW = ductCool * (w.BrakeTempC - ambientTempC);
            w.BrakeTempC = System.Math.Clamp(w.BrakeTempC + ((heatW - coolW) / discMass) * dt, ambientTempC, 1350f);
        }
    }
}
