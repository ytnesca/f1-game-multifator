using System;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>
/// Real-Time Zero-Allocation DSP Engine &amp; Trackside Audio Synthesizer (44.1 kHz Stereo PCM):
/// - Synthesizes authentic firing-order harmonics for 4, 6, 8, 10, and 12-cylinder F1 engines (1950–2026)
/// - Models RPM, throttle load resonance, turbocharger compressor whistle + wastegate flutter,
///   2026 MGU-K 350 kW inverter whine, plank asphalt scrape, kerb suspension thumps, and TV trackside Doppler ambience.
/// </summary>
public partial class EngineDspSynthesizer : AudioStreamPlayer
{
    private const float MixRateHz = 44100f;

    private AudioStreamGeneratorPlayback? _playback;
    private readonly Vector2[] _pcmBatchBuffer = new Vector2[512];

    private float _phaseFundamental;
    private float _phaseHarmonic2;
    private float _phaseHarmonic3;
    private float _phaseTurboWhistle;
    private float _phaseMguK;
    private uint _lfsrNoise = 0xACE1u;

    private float _prevThrottle01;
    private float _wastegateFlutterTimer;
    public bool MuteAudio { get; set; }
    public bool TvTracksideAmbienceMix { get; set; }

    public override void _Ready()
    {
        if (DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase))
        {
            MuteAudio = true;
            return;
        }

        var gen = new AudioStreamGenerator
        {
            MixRate = MixRateHz,
            BufferLength = 0.055f // Low-latency 55 ms ring buffer
        };
        Stream = gen;
        VolumeDb = -6.0f;
        Play();
        _playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
    }

    public void PumpDspFrames(in VehiclePhysicsState car, EraPhysicsConfig eraDto, float throttleInput01, float deltaSec)
    {
        if (MuteAudio || _playback == null) return;

        // Detect sharp throttle lift on turbocharged engines for wastegate flutter!
        if (eraDto.IsTurbocharged && (_prevThrottle01 - throttleInput01) > 0.35f && car.Powertrain.CurrentBoostBar > 1.6f)
            _wastegateFlutterTimer = 0.28f;

        _prevThrottle01 = throttleInput01;
        if (_wastegateFlutterTimer > 0f)
            _wastegateFlutterTimer = MathF.Max(0f, _wastegateFlutterTimer - deltaSec);

        int framesAvailable = _playback.GetFramesAvailable();
        if (framesAvailable <= 0) return;

        // 4-stroke engine firing frequency: f0 = (RPM / 60) * (Cylinders / 2)
        int cyl = System.Math.Clamp(eraDto.EngineCylinderCount, 4, 12);
        float rpm = MathF.Max(eraDto.IdleRpm * 0.8f, car.Powertrain.EngineRpm);
        float firingHz = (rpm / 60f) * (cyl * 0.5f);

        float load = System.Math.Clamp(0.22f + 0.78f * throttleInput01, 0.15f, 1.0f);
        float boostNorm = eraDto.IsTurbocharged
            ? System.Math.Clamp((car.Powertrain.CurrentBoostBar - 1.0f) / MathF.Max(0.5f, eraDto.MaxBoostBar - 1.0f), 0f, 1f)
            : 0f;
        float turboHz = 1850f + 3400f * boostNorm;
        float mguKWhineAmp = (eraDto.HasErsHybrid || eraDto.Has2026Hybrid5050 || eraDto.HasKers)
            ? System.Math.Clamp(MathF.Abs(car.Powertrain.ElectricPowerKw) / 350f, 0f, 1f) * 0.14f
            : 0f;
        float mguKHz = 620f + (rpm * 0.18f);

        bool plankScrape = car.LastSuspension.PlankBottoming && car.SpeedKph > 90f;
        float kerbThump = System.Math.Clamp(car.LastSuspension.MaxKerbImpulseN / 12000f, 0f, 1f);
        float invSr = 1.0f / MixRateHz;

        // Harmonic timbre shaping: V10/V12 emphasize shimmering upper partials; V6/I8 emphasize deep growl
        float w1 = cyl >= 10 ? 0.42f : 0.56f;
        float w2 = cyl >= 10 ? 0.36f : 0.28f;
        float w3 = cyl >= 10 ? 0.24f : 0.14f;

        while (framesAvailable > 0)
        {
            int chunk = System.Math.Min(framesAvailable, _pcmBatchBuffer.Length);
            for (int i = 0; i < chunk; i++)
            {
                _phaseFundamental = Wrap01(_phaseFundamental + firingHz * invSr);
                _phaseHarmonic2 = Wrap01(_phaseHarmonic2 + firingHz * 2.0f * invSr);
                _phaseHarmonic3 = Wrap01(_phaseHarmonic3 + firingHz * (cyl == 10 ? 2.5f : 3.0f) * invSr);

                // Asymmetric exhaust pulse wave (rich sawtooth + sine blend under load)
                float s1 = MathF.Sin(_phaseFundamental * MathF.Tau);
                float saw = 2.0f * _phaseFundamental - 1.0f;
                float pulse = DetBlend(s1, saw, 0.38f * load);
                float s2 = MathF.Sin(_phaseHarmonic2 * MathF.Tau);
                float s3 = MathF.Sin(_phaseHarmonic3 * MathF.Tau);

                float sample = (w1 * pulse + w2 * s2 + w3 * s3) * (0.28f + 0.32f * load);

                // Turbocharger whistle + wastegate flutter
                if (eraDto.IsTurbocharged)
                {
                    _phaseTurboWhistle = Wrap01(_phaseTurboWhistle + turboHz * invSr);
                    float whistle = MathF.Sin(_phaseTurboWhistle * MathF.Tau) * (0.09f * boostNorm);
                    if (_wastegateFlutterTimer > 0f)
                    {
                        float flutterMod = 0.5f + 0.5f * MathF.Sin(_wastegateFlutterTimer * 95f);
                        whistle += NextWhiteNoise() * 0.14f * flutterMod;
                    }
                    sample += whistle;
                }

                // Hybrid MGU-K inverter whine (2009–2026)
                if (mguKWhineAmp > 0.005f)
                {
                    _phaseMguK = Wrap01(_phaseMguK + mguKHz * invSr);
                    sample += MathF.Sin(_phaseMguK * MathF.Tau) * mguKWhineAmp;
                }

                // Underfloor plank scrape & kerb rumble
                if (plankScrape)
                    sample += NextWhiteNoise() * 0.20f;
                if (kerbThump > 0.04f)
                    sample += MathF.Sin(_phaseFundamental * 0.5f * MathF.Tau) * kerbThump * 0.18f;

                // Soft saturation limiter + TV trackside stereo width
                float clean = MathF.Tanh(sample * (TvTracksideAmbienceMix ? 0.85f : 1.15f));
                float panOffset = TvTracksideAmbienceMix ? 0.08f * MathF.Sin(_phaseHarmonic2 * MathF.Tau) : 0f;
                _pcmBatchBuffer[i] = new Vector2(
                    System.Math.Clamp(clean - panOffset, -0.95f, 0.95f),
                    System.Math.Clamp(clean + panOffset, -0.95f, 0.95f));
            }

            if (chunk == _pcmBatchBuffer.Length)
            {
                _playback.PushBuffer(_pcmBatchBuffer);
            }
            else
            {
                for (int i = 0; i < chunk; i++)
                    _playback.PushFrame(_pcmBatchBuffer[i]);
            }
            framesAvailable -= chunk;
        }
    }

    private static float Wrap01(float x) => x >= 1.0f ? x - MathF.Floor(x) : x;
    private static float DetBlend(float a, float b, float t) => a + (b - a) * t;

    private float NextWhiteNoise()
    {
        _lfsrNoise ^= _lfsrNoise << 13;
        _lfsrNoise ^= _lfsrNoise >> 17;
        _lfsrNoise ^= _lfsrNoise << 5;
        return ((_lfsrNoise & 0xFFFF) / 32768.0f) - 1.0f;
    }
}
