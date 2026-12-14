using System;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>
/// Adaptive Frame Governor with Temporal Hysteresis &amp; Dedicated 3D SubViewport Scaling:
/// - Scales ONLY the 3D SubViewport (65%–100% Bilinear/FSR 1.0) while keeping the CanvasLayer PT-BR HUD at 100% native resolution!
/// - Temporal Hysteresis: drops 3D scale only after 15 consecutive frames &gt; 16.6 ms; restores only after 90 consecutive frames &lt; 13.5 ms.
/// - Supports 4 hardware tiers including Mobile Ultra-Lite 2 GB RAM (1–6 cars, 65% 3D scale, 30 FPS lock).
/// </summary>
public sealed class AdaptiveFrameGovernor
{
    public HardwareBudgetTier CurrentTier { get; private set; }
    public float Current3DScale { get; private set; } = 1.0f;
    public float RainSprayDensityScale { get; private set; } = 1.0f;
    public float SmoothedFrametimeMs { get; private set; } = 14.0f;
    public bool ThermalMitigationActive { get; private set; }
    public bool ManualEconomy30FpsLock { get; private set; }
    public int MaxRecommendedGridCars { get; private set; } = 20;

    private int _consecutiveSlowFrames;
    private int _consecutiveFastFrames;
    private float _sustainedHighLoadTimerSec;

    public static HardwareBudgetTier AutoDetectHardwareTier()
    {
        string osName = OS.GetName();
        bool isMobile = osName is "Android" or "iOS" || OS.HasFeature("mobile");
        if (!isMobile)
            return HardwareBudgetTier.PcDesktopUltra_240HzAll20;

        int threads = System.Environment.ProcessorCount;
        if (threads <= 4)
            return HardwareBudgetTier.MobileUltraLite2Gb_30Fps_6Cars_65Scale;
        if (threads <= 6)
            return HardwareBudgetTier.MobileEntry3Gb_30Fps_ReducedGrid;
        return HardwareBudgetTier.MobileStandard60_240HzPlayer_120HzAi;
    }

    public void ApplyProfile(
        HardwareBudgetTier tier,
        SubViewport? worldViewport3D,
        DirectionalLight3D? sunLight,
        WorldEnvironment? worldEnv,
        bool forceEconomy30Fps = false)
    {
        CurrentTier = tier;
        ManualEconomy30FpsLock = forceEconomy30Fps || tier == HardwareBudgetTier.MobileUltraLite2Gb_30Fps_6Cars_65Scale;
        _consecutiveSlowFrames = 0;
        _consecutiveFastFrames = 0;
        _sustainedHighLoadTimerSec = 0f;
        ThermalMitigationActive = false;

        switch (tier)
        {
            case HardwareBudgetTier.PcDesktopUltra_240HzAll20:
                Current3DScale = 1.00f;
                RainSprayDensityScale = 1.00f;
                MaxRecommendedGridCars = 20;
                Engine.MaxFps = ManualEconomy30FpsLock ? 30 : 0;
                if (sunLight != null)
                {
                    sunLight.ShadowEnabled = true;
                    sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
                    sunLight.DirectionalShadowMaxDistance = 320f;
                }
                if (worldEnv?.Environment != null)
                {
                    worldEnv.Environment.SsrEnabled = RenderingServer.GetRenderingDevice() != null;
                    worldEnv.Environment.GlowEnabled = true;
                }
                if (worldViewport3D != null)
                {
                    worldViewport3D.Msaa3D = Viewport.Msaa.Msaa2X;
                    worldViewport3D.Scaling3DMode = RenderingServer.GetRenderingDevice() == null
                        ? Viewport.Scaling3DModeEnum.Bilinear
                        : Viewport.Scaling3DModeEnum.Fsr;
                    worldViewport3D.Scaling3DScale = Current3DScale;
                }
                break;

            case HardwareBudgetTier.MobileStandard60_240HzPlayer_120HzAi:
                Current3DScale = 0.92f;
                RainSprayDensityScale = 0.70f;
                MaxRecommendedGridCars = 20;
                Engine.MaxFps = ManualEconomy30FpsLock ? 30 : 60;
                if (sunLight != null)
                {
                    sunLight.ShadowEnabled = true;
                    sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
                    sunLight.DirectionalShadowMaxDistance = 115f;
                }
                if (worldEnv?.Environment != null)
                {
                    worldEnv.Environment.SsrEnabled = false;
                    worldEnv.Environment.GlowEnabled = false;
                }
                if (worldViewport3D != null)
                {
                    worldViewport3D.Msaa3D = Viewport.Msaa.Disabled;
                    worldViewport3D.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
                    worldViewport3D.Scaling3DScale = Current3DScale;
                }
                break;

            case HardwareBudgetTier.MobileEntry3Gb_30Fps_ReducedGrid:
                Current3DScale = 0.75f;
                RainSprayDensityScale = 0.45f;
                MaxRecommendedGridCars = 12;
                Engine.MaxFps = ManualEconomy30FpsLock ? 30 : 60;
                if (sunLight != null)
                {
                    sunLight.ShadowEnabled = true;
                    sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal;
                    sunLight.DirectionalShadowMaxDistance = 75f;
                }
                if (worldEnv?.Environment != null)
                {
                    worldEnv.Environment.SsrEnabled = false;
                    worldEnv.Environment.GlowEnabled = false;
                }
                if (worldViewport3D != null)
                {
                    worldViewport3D.Msaa3D = Viewport.Msaa.Disabled;
                    worldViewport3D.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
                    worldViewport3D.Scaling3DScale = Current3DScale;
                }
                break;

            case HardwareBudgetTier.MobileUltraLite2Gb_30Fps_6Cars_65Scale:
                Current3DScale = 0.65f;
                RainSprayDensityScale = 0.25f;
                MaxRecommendedGridCars = 6;
                Engine.MaxFps = 30;
                if (sunLight != null)
                {
                    sunLight.ShadowEnabled = false;
                }
                if (worldEnv?.Environment != null)
                {
                    worldEnv.Environment.SsrEnabled = false;
                    worldEnv.Environment.GlowEnabled = false;
                }
                if (worldViewport3D != null)
                {
                    worldViewport3D.Msaa3D = Viewport.Msaa.Disabled;
                    worldViewport3D.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
                    worldViewport3D.Scaling3DScale = Current3DScale;
                }
                break;
        }
    }

    /// <summary>
    /// Evaluates frame timing with strict 15-frame step-down / 90-frame step-up hysteresis + thermal thermostat.
    /// Never alters the deterministic 120Hz/240Hz physics timestep!
    /// </summary>
    public void MonitorFrameAndGovern3DViewport(float deltaSec, SubViewport? worldViewport3D, DirectionalLight3D? sunLight)
    {
        float frameMs = deltaSec * 1000f;
        SmoothedFrametimeMs = Mathf.Lerp(SmoothedFrametimeMs, frameMs, 0.12f);

        if (CurrentTier == HardwareBudgetTier.MobileUltraLite2Gb_30Fps_6Cars_65Scale)
            return; // Locked at ultra-stable 65% / 30 FPS floor for 2 GB RAM devices

        float targetCeilingMs = ManualEconomy30FpsLock ? 33.8f : 16.6f;
        float restoreFloorMs = ManualEconomy30FpsLock ? 26.0f : 13.5f;
        float minScale = CurrentTier == HardwareBudgetTier.PcDesktopUltra_240HzAll20 ? 0.75f : 0.70f;
        float maxScale = CurrentTier == HardwareBudgetTier.PcDesktopUltra_240HzAll20 ? 1.00f :
                         (CurrentTier == HardwareBudgetTier.MobileEntry3Gb_30Fps_ReducedGrid ? 0.80f : 0.96f);

        if (frameMs > targetCeilingMs)
        {
            _consecutiveSlowFrames++;
            _consecutiveFastFrames = 0;
            _sustainedHighLoadTimerSec += deltaSec;

            // Step down ONLY after 15 consecutive slow frames (prevents hunting!)
            if (_consecutiveSlowFrames >= 15)
            {
                _consecutiveSlowFrames = 0;
                Current3DScale = Mathf.Max(minScale, Current3DScale - 0.05f);
                RainSprayDensityScale = Mathf.Max(0.25f, RainSprayDensityScale - 0.12f);
                if (worldViewport3D != null)
                    worldViewport3D.Scaling3DScale = Current3DScale;

                if (sunLight != null && Current3DScale <= minScale + 0.03f)
                    sunLight.DirectionalShadowMaxDistance = Mathf.Max(55f, sunLight.DirectionalShadowMaxDistance * 0.85f);
            }

            // Thermal thermostat: if device sustains thermal throttling > 12s continuously, engage thermal shield
            if (_sustainedHighLoadTimerSec > 12.0f && !ThermalMitigationActive)
            {
                ThermalMitigationActive = true;
                Current3DScale = Mathf.Max(0.68f, minScale);
                RainSprayDensityScale = 0.25f;
                if (worldViewport3D != null)
                    worldViewport3D.Scaling3DScale = Current3DScale;
            }
        }
        else if (frameMs < restoreFloorMs)
        {
            _consecutiveFastFrames++;
            _consecutiveSlowFrames = 0;
            _sustainedHighLoadTimerSec = Mathf.Max(0f, _sustainedHighLoadTimerSec - deltaSec * 0.5f);

            // Step up ONLY after 90 consecutive fast frames below 13.5 ms!
            if (_consecutiveFastFrames >= 90 && Current3DScale < maxScale)
            {
                _consecutiveFastFrames = 0;
                ThermalMitigationActive = false;
                Current3DScale = Mathf.Min(maxScale, Current3DScale + 0.04f);
                RainSprayDensityScale = Mathf.Min(1.0f, RainSprayDensityScale + 0.10f);
                if (worldViewport3D != null)
                    worldViewport3D.Scaling3DScale = Current3DScale;
            }
        }
        else
        {
            _consecutiveSlowFrames = 0;
            _consecutiveFastFrames = 0;
        }
    }

    public string GetProfileBadgePtBr() => CurrentTier switch
    {
        HardwareBudgetTier.PcDesktopUltra_240HzAll20 => LocalizationAndGlossaryPtBr.Tr("PC Ultra (240 Hz x 20)", "PC Ultra (240 Hz x 20)"),
        HardwareBudgetTier.MobileStandard60_240HzPlayer_120HzAi => LocalizationAndGlossaryPtBr.Tr("Mobile 60 FPS (<140 DC)", "Mobile 60 FPS (<140 DC)"),
        HardwareBudgetTier.MobileEntry3Gb_30Fps_ReducedGrid => LocalizationAndGlossaryPtBr.Tr("Mobile 3 GB Entrada", "Mobile 3 GB Entry"),
        _ => LocalizationAndGlossaryPtBr.Tr("Ultra-Leve 2 GB (30 FPS / 65%)", "Ultra-Lite 2 GB (30 FPS / 65%)")
    };
}
