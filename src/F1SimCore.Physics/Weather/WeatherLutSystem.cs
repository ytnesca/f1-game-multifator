using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using F1SimCore.Physics.Math;
using F1SimCore.Physics.Config;

namespace F1SimCore.Physics.Weather;

public enum WeatherCondition : byte
{
    Dry = 0,
    LightDrizzle = 1,
    HeavyRain = 2
}

/// <summary>
/// Zero-Allocation 256-sector Longitudinal Track Surface LUT:
/// - Tracks progressive rubbering-in and dry racing-line groove formation under rain
/// - Feeds directly into a single 256x1 LUT texture uniform on the track shader (0 extra draw calls!).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct WeatherTrackLutState
{
    public WeatherCondition Condition;
    public float AmbientTempC;
    public float TrackTempC;
    public float AltitudeMeters;
    public float RainIntensityMmPerMin;
    public float BaseStandingWaterMm;
    private float _drainagePerSecond;
    private float _evaporationPerSecond;

    // Load the geographic profile only at a session/weather boundary.
    public void ApplyCircuitClimate(string trackId)
    {
        string? key = trackId switch
        {
            "brianza_1_1" => "monza",
            "monte_carlo_1_1" => "monaco",
            _ => null
        };
        if (key == null) return;
        using var climates = SeasonProfiles.ReadProfile("Climates.json");
        var p = climates.RootElement.GetProperty(key);
        AmbientTempC = p.GetProperty("ambient_c").GetSingle();
        AltitudeMeters = p.GetProperty("altitude_m").GetSingle();
        float rain = Condition switch { WeatherCondition.LightDrizzle => 0.35f, WeatherCondition.HeavyRain => 1f, _ => 0f };
        if (rain > 0f) TrackTempC = AmbientTempC + 2f;
        RainIntensityMmPerMin = rain * p.GetProperty("peak_rain_mm_h").GetSingle() / 60f;
        _drainagePerSecond = p.GetProperty("drainage_per_s").GetSingle();
        _evaporationPerSecond = 0.006f * (1f - p.GetProperty("humidity").GetSingle()) * AmbientTempC / 25f;
        BaseStandingWaterMm = RainIntensityMmPerMin / (60f * _drainagePerSecond);
    }

    /// <summary>0.0 (green asphalt) to 1.0 (heavily rubbered racing groove)</summary>
    public SectorFloatLut256 SectorRubber01;

    /// <summary>0.0 (flooded equal to off-line) to 1.0 (swept dry racing line trail)</summary>
    public SectorFloatLut256 SectorDryGroove01;

    public static WeatherTrackLutState Create(WeatherCondition cond, float ambientTempC = 24f, float trackTempC = 36f, float altitudeM = 162f)
    {
        var st = new WeatherTrackLutState
        {
            Condition = cond,
            AmbientTempC = ambientTempC,
            TrackTempC = cond == WeatherCondition.Dry ? trackTempC : ambientTempC + 2f,
            AltitudeMeters = altitudeM,
            RainIntensityMmPerMin = cond switch
            {
                WeatherCondition.LightDrizzle => 0.45f,
                WeatherCondition.HeavyRain => 2.20f,
                _ => 0f
            },
            BaseStandingWaterMm = cond switch
            {
                WeatherCondition.LightDrizzle => 1.6f,
                WeatherCondition.HeavyRain => 5.4f,
                _ => 0f
            }
        };

        float initRubber = cond == WeatherCondition.HeavyRain ? 0.08f : 0.28f;
        Span<float> rub = st.SectorRubber01;
        Span<float> dry = st.SectorDryGroove01;
        for (int i = 0; i < 256; i++)
        {
            rub[i] = initRubber;
            dry[i] = cond == WeatherCondition.Dry ? 1f : 0.05f;
        }
        return st;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StepEnvironmentZeroAlloc(float dt)
    {
        float targetBaseWater = Condition switch
        {
            WeatherCondition.LightDrizzle => 1.6f,
            WeatherCondition.HeavyRain => 5.4f,
            _ => 0f
        };

        float rate = targetBaseWater > BaseStandingWaterMm ? 0.035f : 0.015f;
        if (_drainagePerSecond > 0f)
        {
            rate = _drainagePerSecond + (RainIntensityMmPerMin > 0f ? 0f : _evaporationPerSecond);
            targetBaseWater = RainIntensityMmPerMin / (60f * rate);
        }
        BaseStandingWaterMm += (targetBaseWater - BaseStandingWaterMm) * System.Math.Min(1f, rate * dt);

        if (RainIntensityMmPerMin > 0.01f)
        {
            // Active rain gradually refills the dry groove if cars stop passing over it
            float refill = RainIntensityMmPerMin * 0.008f * dt;
            Span<float> dry = SectorDryGroove01;
            for (int i = 0; i < 256; i++)
                dry[i] = System.Math.Max(0f, dry[i] - refill);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RecordCarPassageOnRacingLineZeroAlloc(float normalizedSplineU01, float speedMps, float dt)
    {
        int idx = ((int)(normalizedSplineU01 * 256f)) & 255;
        Span<float> rub = SectorRubber01;
        Span<float> dry = SectorDryGroove01;

        if (BaseStandingWaterMm < 0.35f)
            rub[idx] = System.Math.Min(1f, rub[idx] + 0.0045f * dt);

        if (BaseStandingWaterMm > 0.02f && speedMps > 12f)
        {
            // Tires evacuate up to 30-85 L/s of water, carving a drier racing line trail!
            float sweep = 0.085f * (speedMps / 60f) * dt;
            dry[idx] = System.Math.Min(0.82f, dry[idx] + sweep);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void SampleSectorLut(float normalizedSplineU01, bool onIdealRacingLine, out float rubber01, out float localWaterDepthMm)
    {
        int idx = ((int)(normalizedSplineU01 * 256f)) & 255;
        ReadOnlySpan<float> rub = SectorRubber01;
        ReadOnlySpan<float> dry = SectorDryGroove01;

        rubber01 = onIdealRacingLine ? rub[idx] : rub[idx] * 0.25f;
        if (BaseStandingWaterMm <= 0.001f)
        {
            localWaterDepthMm = 0f;
        }
        else if (onIdealRacingLine)
        {
            // Dry trail along ideal line holds much shallower water film than off-line asphalt
            localWaterDepthMm = BaseStandingWaterMm * (1f - 0.78f * dry[idx]);
        }
        else
        {
            // Off-line puddles carry 115% standing water depth -> real off-line aquaplaning hazard!
            localWaterDepthMm = BaseStandingWaterMm * 1.15f;
        }
    }
}
