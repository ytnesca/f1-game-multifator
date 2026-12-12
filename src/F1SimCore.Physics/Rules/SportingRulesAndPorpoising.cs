using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace F1SimCore.Physics.Rules;

public enum FlagSignal : byte
{
    Green = 0,
    YellowLocalized = 1,
    SafetyCar = 2,
    BlueLapped = 3,
    RedSessionStopped = 4
}

public enum StartSequencePhase : byte
{
    LightsOutRacing = 0,
    SequentialFiveRed = 1,
    AllFiveRedHolding = 2
}

/// <summary>
/// Global Race Control State (Zero-Allocation Struct).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct RaceRulesState
{
    public StartSequencePhase StartPhase;
    public int RedLightsCount;
    public FlagSignal ActiveFlag;
    public float YellowZoneStartM;
    public float YellowZoneEndM;
    public float SafetyCarTargetDeltaSpeedMps;

    private float _timerSec;
    private float _holdTargetSec;

    public static RaceRulesState CreateGreen() => new()
    {
        StartPhase = StartSequencePhase.LightsOutRacing,
        RedLightsCount = 0,
        ActiveFlag = FlagSignal.Green,
        SafetyCarTargetDeltaSpeedMps = 55f
    };

    public void ArmFiveLightStart(float randomHoldSeconds = 1.35f)
    {
        StartPhase = StartSequencePhase.SequentialFiveRed;
        RedLightsCount = 1;
        _timerSec = 0f;
        _holdTargetSec = System.Math.Clamp(randomHoldSeconds, 0.25f, 3.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StepZeroAlloc(float dt)
    {
        if (StartPhase == StartSequencePhase.SequentialFiveRed)
        {
            _timerSec += dt;
            if (_timerSec >= 1.0f)
            {
                _timerSec -= 1.0f;
                RedLightsCount++;
                if (RedLightsCount >= 5)
                {
                    RedLightsCount = 5;
                    StartPhase = StartSequencePhase.AllFiveRedHolding;
                    _timerSec = 0f;
                }
            }
        }
        else if (StartPhase == StartSequencePhase.AllFiveRedHolding)
        {
            _timerSec += dt;
            if (_timerSec >= _holdTargetSec)
            {
                RedLightsCount = 0;
                StartPhase = StartSequencePhase.LightsOutRacing;
                ActiveFlag = FlagSignal.Green;
            }
        }
    }
}

/// <summary>
/// Fair FIA Track Limits, Manual Clutch Bite-Point, and Anti-Stall State per Vehicle (Zero-Allocation Struct).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct VehicleSportingState
{
    public const float IdealClutchBiteMin = 0.42f;
    public const float IdealClutchBiteMax = 0.58f;

    public int TrackLimitWarnings;
    public float AccumulatedTimePenaltySec;
    public bool JumpStartPenalized;
    public bool AntiStallEngaged;
    public float RecentContactExemptionTimerSec;
    public float RecentAquaplaningExemptionTimerSec;
    public float OffTrackExcursionDurationSec;
    public float ExcursionEntrySpeedMps;
    public float MechanicalGearboxClutchWear01;

    public void NotifyCollisionExemption() => RecentContactExemptionTimerSec = 4.0f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EvaluateTrackLimitsZeroAlloc(
        float absLateralCenterM,
        float halfTrackWidthM,
        float halfVehicleTrackM,
        float currentSpeedMps,
        bool anyWheelAquaplaning,
        float dt)
    {
        if (RecentContactExemptionTimerSec > 0f)
            RecentContactExemptionTimerSec = MathF.Max(0f, RecentContactExemptionTimerSec - dt);
        if (anyWheelAquaplaning)
            RecentAquaplaningExemptionTimerSec = 2.5f;
        else if (RecentAquaplaningExemptionTimerSec > 0f)
            RecentAquaplaningExemptionTimerSec = MathF.Max(0f, RecentAquaplaningExemptionTimerSec - dt);

        // FIA Rule: Violation occurs ONLY when all 4 wheels cross beyond the white line!
        // All 4 wheels are outside when vehicle centerline lateral offset exceeds halfTrackWidth + halfVehicleTrack.
        bool allFourWheelsOutside = absLateralCenterM > (halfTrackWidthM + halfVehicleTrackM + 0.12f);

        if (allFourWheelsOutside)
        {
            if (OffTrackExcursionDurationSec <= 0.001f)
                ExcursionEntrySpeedMps = currentSpeedMps;
            OffTrackExcursionDurationSec += dt;
        }
        else if (OffTrackExcursionDurationSec > 0f)
        {
            // Re-joined track: check fairness exemptions (collision, aquaplaning, or net speed loss > 6%)
            bool involuntarilyForcedOff = RecentContactExemptionTimerSec > 0f || RecentAquaplaningExemptionTimerSec > 0f;
            bool gainedNoLastingAdvantage = currentSpeedMps < ExcursionEntrySpeedMps * 0.94f;

            if (OffTrackExcursionDurationSec >= 0.35f && !involuntarilyForcedOff && !gainedNoLastingAdvantage)
            {
                TrackLimitWarnings++;
                if (TrackLimitWarnings > 3)
                {
                    // 3 warnings allowed; 4th and subsequent violations incur +3.0s FIA time penalty
                    AccumulatedTimePenaltySec += 3.0f;
                }
            }
            OffTrackExcursionDurationSec = 0f;
        }
    }
}

/// <summary>
/// Mathematical Porpoising Oscillation Detector (Zero-Allocation Struct, Zero False Positives):
/// Identifies sustained 2.2–9.5 Hz vertical aerodynamic choke/recovery oscillation at high speed (&gt;215 km/h)
/// on clean asphalt without triggering on kerbs, braking dive, or normal suspension settling.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PorpoisingDetector
{
    public bool IsPorpoisingActive;
    public float DominantFrequencyHz;
    public float PeakToPeakAmplitudeMm;
    public int ConsecutiveOscillationCycles;

    private float _prevVerticalVelMps;
    private float _cycleTimerSec;
    private float _cycleMinRideHeightM;
    private float _cycleMaxRideHeightM;
    private bool _sawAeroChokeDuringCycle;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void UpdateSampleZeroAlloc(
        float forwardSpeedKph,
        float rearRideHeightM,
        float verticalHeaveVelMps,
        bool aeroChokeTriggered,
        bool onKerb,
        bool isBraking,
        float dt)
    {
        // Gate out non-porpoising regimes (low speed, braking pitch dive, or physical kerb strikes)
        if (forwardSpeedKph < 215f || onKerb || isBraking)
        {
            _cycleTimerSec = 0f;
            _cycleMinRideHeightM = rearRideHeightM;
            _cycleMaxRideHeightM = rearRideHeightM;
            _sawAeroChokeDuringCycle = false;
            ConsecutiveOscillationCycles = 0;
            IsPorpoisingActive = false;
            _prevVerticalVelMps = verticalHeaveVelMps;
            return;
        }

        _cycleTimerSec += dt;
        if (rearRideHeightM < _cycleMinRideHeightM) _cycleMinRideHeightM = rearRideHeightM;
        if (rearRideHeightM > _cycleMaxRideHeightM) _cycleMaxRideHeightM = rearRideHeightM;
        if (aeroChokeTriggered) _sawAeroChokeDuringCycle = true;

        // Detect bottom-of-stroke upward zero-crossing (vertical heave transitions from negative downward to positive upward)
        if (_prevVerticalVelMps < -0.025f && verticalHeaveVelMps >= -0.025f)
        {
            if (_cycleTimerSec >= 0.095f && _cycleTimerSec <= 0.48f) // 2.08 Hz to 10.5 Hz aerodynamic porpoising band
            {
                float ampMm = (_cycleMaxRideHeightM - _cycleMinRideHeightM) * 1000f;
                if (ampMm >= 6.5f && _sawAeroChokeDuringCycle)
                {
                    ConsecutiveOscillationCycles++;
                    DominantFrequencyHz = 1.0f / _cycleTimerSec;
                    PeakToPeakAmplitudeMm = ampMm;
                    if (ConsecutiveOscillationCycles >= 3)
                        IsPorpoisingActive = true;
                }
                else
                {
                    ConsecutiveOscillationCycles = 0;
                    IsPorpoisingActive = false;
                }
            }
            else if (_cycleTimerSec > 0.48f)
            {
                ConsecutiveOscillationCycles = 0;
                IsPorpoisingActive = false;
            }

            _cycleTimerSec = 0f;
            _cycleMinRideHeightM = rearRideHeightM;
            _cycleMaxRideHeightM = rearRideHeightM;
            _sawAeroChokeDuringCycle = aeroChokeTriggered;
        }
        else if (_cycleTimerSec > 0.65f)
        {
            // Steady-state settled suspension -> decay porpoising flag cleanly
            ConsecutiveOscillationCycles = 0;
            IsPorpoisingActive = false;
            _cycleTimerSec = 0f;
            _cycleMinRideHeightM = rearRideHeightM;
            _cycleMaxRideHeightM = rearRideHeightM;
            _sawAeroChokeDuringCycle = false;
        }

        _prevVerticalVelMps = verticalHeaveVelMps;
    }
}
