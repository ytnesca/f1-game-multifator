using System;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;

namespace F1SimCore.Physics.Physics;

public enum BrakeHelp : byte { Off, Low, Medium, High }
public enum GearHelp : byte { Manual, Suggested, Automatic }
public enum LineHelp : byte { Off, Corners, Full }

/// <summary>Player preferences only. No reference to career difficulty or team progression.</summary>
public struct DrivingAssists
{
    public BrakeHelp Braking;
    public bool AutomaticBraking;
    public TractionAssistLevel Traction;
    public bool Abs;
    public bool Steering;
    public bool SpinRecovery;
    public bool Stability;
    public GearHelp Gearbox;
    public LineHelp RacingLine;
    public bool PitLimiter;
    public bool Launch;
    public bool Ers;
    public bool Drs;
    public bool ModeXZ;

    public static DrivingAssists All => new()
    {
        Braking = BrakeHelp.High, AutomaticBraking = true, Traction = TractionAssistLevel.High,
        Abs = true, Steering = true, SpinRecovery = true, Stability = true, Gearbox = GearHelp.Automatic,
        RacingLine = LineHelp.Full, PitLimiter = true, Launch = true, Ers = true, Drs = true, ModeXZ = true
    };

    public static DrivingAssists Defaults(bool mobile) => new()
    {
        Gearbox = GearHelp.Automatic, RacingLine = LineHelp.Full,
        Traction = mobile ? TractionAssistLevel.Low : TractionAssistLevel.Off,
        Abs = mobile, Stability = mobile, Ers = mobile, Drs = mobile, ModeXZ = mobile, Launch = mobile
    };

    public readonly AssistSettingsStruct SolverSettings => new()
    {
        TractionControl = Traction,
        AntiLockBrakes = Abs,
        AutoGearbox = Gearbox == GearHelp.Automatic,
        PredictiveTouchCounterSteer = Stability,
        DynamicRacingLine3D = RacingLine != LineHelp.Off
        // ERS, DRS and X/Z use independent command bits, not the legacy combined switch.
    };

    public readonly int GearSuggestion(in VehiclePhysicsState car, in EraBakedConfig era)
    {
        if (Gearbox != GearHelp.Suggested) return 0;
        int gear = car.Powertrain.CurrentGear;
        if (gear < 1) return 1;
        if (gear < era.ForwardGearCount && car.Powertrain.EngineRpm > 0.94f * era.MaxRpm) return gear + 1;
        if (gear > 1 && car.Powertrain.EngineRpm < 0.60f * era.MaxRpm) return gear - 1;
        return 0;
    }

    /// <summary>Intervene at the pedals and steering wheel before recording the command, never in body velocities.</summary>
    public readonly void Apply(in VehiclePhysicsState car, in EraBakedConfig era, in TrackBakedLookup track,
        in RaceRulesState rules, ref DriverCommandStruct command)
    {
        float speed = car.ForwardSpeedMps;
        if (Steering || AutomaticBraking || Braking != BrakeHelp.Off)
        {
            ZeroAllocPhysicsWorld.ComputeAiCommandZeroAlloc(in car, in era, in track, in rules,
                0.94f, 99f, out var reference);
            if (Steering)
            {
                float weight = 0.65f * (1f - MathF.Abs(command.SteerMinus1To1));
                command.SteerMinus1To1 += (reference.SteerMinus1To1 - command.SteerMinus1To1) * weight;
            }
            float strength = AutomaticBraking ? 1f : Braking switch
            {
                BrakeHelp.Low => 0.25f, BrakeHelp.Medium => 0.54f, BrakeHelp.High => 0.8f, _ => 0f
            };
            float pressure = reference.Brake01 * strength;
            command.Throttle01 *= 1f - pressure;
            command.Brake01 = MathF.Max(command.Brake01, pressure);
        }

        if (SpinRecovery && speed > 5f)
        {
            float slip = MathF.Atan2(car.LateralSpeedMps, speed);
            float intervention = System.Math.Clamp((MathF.Abs(slip) - 0.12f) * 4f, 0f, 1f);
            float counterSteer = (slip - 0.12f * car.AngularVelocityBody.Y) / MathF.Max(0.15f, era.MaxSteerAngleRad);
            command.SteerMinus1To1 = System.Math.Clamp(DetMath.Lerp(command.SteerMinus1To1, counterSteer, intervention), -1f, 1f);
            command.Throttle01 *= 1f - 0.9f * intervention;
        }
        if (Launch && rules.StartPhase != StartSequencePhase.LightsOutRacing)
        {
            command.ManualClutchDisengage01 = 0.50f;
            command.Brake01 = 1f;
        }
        if (PitLimiter && InsidePit(in car, in track))
        {
            command.PitLimiterActive = true;
            float excess = speed - track.PitSpeedLimitMps;
            command.Throttle01 *= System.Math.Clamp(-excess / 2f, 0f, 1f);
            command.Brake01 = MathF.Max(command.Brake01, System.Math.Clamp(excess / 4f, 0f, 1f));
        }
        bool straight = MathF.Abs(command.SteerMinus1To1) < 0.18f && MathF.Abs(car.LateralG) < 1.6f
            && command.Brake01 < 0.02f && !command.PitLimiterActive && rules.ActiveFlag == FlagSignal.Green;
        if ((Drs && era.HasDrs) || (ModeXZ && era.Has2026ActiveAeroXZ))
            command.AeroLowDragRequested = straight && track.IsInActiveAeroZone(car.SplineDistanceM, era.Has2026ActiveAeroXZ);
        if (Ers && (era.HasKers || era.HasErsHybrid || era.Has2026Hybrid5050))
            command.OvertakeOrKersHeld = straight && command.Throttle01 > 0.85f && speed > 20f;
    }

    internal static bool InsidePit(in VehiclePhysicsState car, in TrackBakedLookup track)
    {
        float s = car.SplineDistanceM;
        if (track.IsFlatProvingGround || track.PitEntryM == track.PitExitM) return false;
        bool within = track.PitEntryM < track.PitExitM
            ? s >= track.PitEntryM && s <= track.PitExitM
            : s >= track.PitEntryM || s <= track.PitExitM;
        if (!within) return false;
        track.EvaluateAtDistance(s, out var axis);
        float offset = Vec3.Dot(car.Position - axis.CenterPos, axis.RightVec);
        float signed = track.PitSide == TrackEdgeSide.Right ? offset : -offset;
        return signed >= 0.5f * axis.TrackWidthM;
    }
}
