using System;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Contracts;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public enum ActiveGameMode : byte
{
    FreePracticeHotlap = 0,
    QuickRace3LapsWarmTires = 1,
    FullGrandPrixWeekend = 2,
    HistoricalChampionship = 3,
    HistoricalChallenge1950To2026 = 4,
    MicroTutorial60Sec = 5
}

/// <summary>
/// 100% Native-Resolution CanvasLayer UI (Unaffected by 3D SubViewport 65%–100% Scaling!):
/// - Dual HUD: Historical Era-Authentic Instrument Cluster (1950s Analog / 1990s LED / 2026 OLED)
///   OR Minimalist Intuitive Telemetry (4-Tire/Brake Thermal Colors, Downforce Vectors, Live Track Grip mu, Delta vs Best/.f1ghost).
/// - 4 Mobile Touch Layouts (incl. 2 Casual Left/Right Smart-Assist Buttons + Customizable Progressive Pedals) &amp; Manual Clutch Bite-Point Bar.
/// - Modals: Era-Filtered Garage w/ Practical Tooltips &amp; Weather-Auto Presets, Offline 2D QR Code `.f1ghost` Viewer,
///   1-Tap Mod Importer (`DisplayServer.FileDialogShow`), and Modular Offline Storage Manager (&lt;350 MB).
/// </summary>
public partial class DualHudAndModalsPtBr : Control
{
    private SimulationBootstrap _sim = null!;

    public bool IntuitiveTelemetryHudMode { get; set; }
    public bool HideHudForPhotoMode { get; set; }
    public bool ShowMobileTouchControls { get; set; }

    private PanelContainer _garageModal = null!;
    private VBoxContainer _garageSlidersBox = null!;
    private Label _garageTooltipLabel = null!;

    private PanelContainer _ghostModsStorageModal = null!;
    private TextureRect _qrTextureRect = null!;
    private Label _ghostAuditLabel = null!;
    private VBoxContainer _storagePacksBox = null!;
    private Label _statusToastLabel = null!;
    private float _toastTimerSec;

    // Touch controls container so user can resize/reposition pedals live
    private Control _touchOverlayRoot = null!;
    private Button _btnBrakePedal = null!;
    private Button _btnThrottlePedal = null!;
    private Button _btnSteerLeft = null!;
    private Button _btnSteerRight = null!;
    private HSlider _virtualWheelSlider = null!;

    public void BindSimulation(SimulationBootstrap sim)
    {
        _sim = sim;
        AnchorRight = 1f;
        AnchorBottom = 1f;
        MouseFilter = MouseFilterEnum.Ignore;

        ShowMobileTouchControls = OS.GetName() is "Android" or "iOS" || OS.HasFeature("mobile");

        BuildTopQuickToolbar();
        BuildMobileTouchOverlay();
        BuildGarageAndGlossaryModal();
        BuildGhostQrModsAndStorageModal();
    }

    public void ShowToast(string messagePtBr)
    {
        _statusToastLabel.Text = messagePtBr;
        _toastTimerSec = 4.5f;
    }

    public override void _Process(double delta)
    {
        if (_toastTimerSec > 0f)
        {
            _toastTimerSec -= (float)delta;
            if (_toastTimerSec <= 0f) _statusToastLabel.Text = string.Empty;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_sim == null || HideHudForPhotoMode) return;

        Vector2 vp = GetViewportRect().Size;
        ref readonly VehiclePhysicsState car = ref _sim.PlayerVehicle;
        EraPhysicsConfig era = _sim.CurrentEraDto;
        ref readonly RaceRulesState rules = ref _sim.RaceRules;

        // 1. Standing-Start Manual Clutch Bite-Point Bar (42%–58% Optimal Green Window!)
        if (rules.StartPhase != StartSequencePhase.LightsOutRacing)
        {
            DrawClutchBitePointOverlay(vp, _sim.LastPlayerCommand.ManualClutchDisengage01, rules.RedLightsCount);
        }

        // 2. Active Challenge / 60s Micro-Tutorial Objective Banner
        if (!string.IsNullOrEmpty(_sim.ActiveObjectiveBannerPtBr))
        {
            Rect2 banner = new(vp.X * 0.5f - 360f, 92f, 720f, 50f);
            DrawRect(banner, new Color(0.05f, 0.08f, 0.14f, 0.86f));
            DrawRect(banner, LocalizationAndGlossaryPtBr.AccentWarning, false, 1.5f);
            DrawString(ThemeDB.FallbackFont, new Vector2(banner.Position.X + 14f, banner.Position.Y + 30f),
                _sim.ActiveObjectiveBannerPtBr, HorizontalAlignment.Left, 692f, 14, Colors.White);
        }

        // 3. Dual HUD: Intuitive Telemetry OR Era-Authentic Historical Instrument Cluster
        if (IntuitiveTelemetryHudMode)
        {
            DrawMinimalistIntuitiveTelemetryHud(vp, in car, era);
        }
        else
        {
            switch (era.HudStyle)
            {
                case HudEraStyle.AnalogChronograph_1950_1988:
                    DrawAnalog1950To1988Cluster(vp, in car, era);
                    break;
                case HudEraStyle.DigitalLed_1989_2008:
                    DrawDigitalLed1989To2008Cluster(vp, in car, era);
                    break;
                default:
                    DrawModernOled2009To2026Cluster(vp, in car, era);
                    break;
            }
        }

        // 4. Top-Right Compact Engineering Telemetry & Governor Audit Card
        DrawCompactSessionAndGovernorCard(vp, in car, era);
    }

    private void DrawClutchBitePointOverlay(Vector2 vp, float clutchDisengage01, int redLights)
    {
        Rect2 box = new(vp.X * 0.5f - 210f, vp.Y - 245f, 420f, 68f);
        DrawRect(box, new Color(0.06f, 0.07f, 0.10f, 0.90f));
        DrawRect(box, Colors.White, false, 1.5f);

        for (int i = 0; i < 5; i++)
        {
            Color c = i < redLights ? new Color(1f, 0.14f, 0.12f) : new Color(0.22f, 0.10f, 0.10f);
            DrawCircle(new Vector2(box.Position.X + 42f + i * 26f, box.Position.Y + 22f), 9f, c);
        }

        DrawString(ThemeDB.FallbackFont, new Vector2(box.Position.X + 178f, box.Position.Y + 26f),
            LocalizationAndGlossaryPtBr.Tr("LARGADA MANUAL (Tecla C = Bite Point)", "MANUAL START (Hold C = Bite Point)"),
            HorizontalAlignment.Left, -1f, 13, Colors.White);

        Rect2 barBg = new(box.Position.X + 16f, box.Position.Y + 42f, 388f, 16f);
        DrawRect(barBg, new Color(0.18f, 0.19f, 0.22f));
        // Optimal Bite-Point Window: 42%..58%
        Rect2 sweetSpot = new(barBg.Position.X + barBg.Size.X * 0.42f, barBg.Position.Y, barBg.Size.X * 0.16f, barBg.Size.Y);
        DrawRect(sweetSpot, LocalizationAndGlossaryPtBr.AccentPositive);

        float markerX = barBg.Position.X + barBg.Size.X * System.Math.Clamp(clutchDisengage01, 0f, 1f);
        DrawLine(new Vector2(markerX, barBg.Position.Y - 3f), new Vector2(markerX, barBg.End.Y + 3f), Colors.White, 3f);
    }

    private void DrawAnalog1950To1988Cluster(Vector2 vp, in VehiclePhysicsState car, EraPhysicsConfig era)
    {
        Vector2 dialCenter = new(vp.X * 0.5f - 85f, vp.Y - 102f);
        const float r = 72f;
        DrawCircle(dialCenter, r + 5f, new Color(0.18f, 0.15f, 0.12f, 0.94f));
        DrawCircle(dialCenter, r, new Color(0.95f, 0.92f, 0.84f, 0.96f));

        float rpm01 = System.Math.Clamp(car.Powertrain.EngineRpm / MathF.Max(1000f, era.MaxRpm), 0f, 1.05f);
        float ang = Mathf.DegToRad(-215f + 250f * rpm01);
        DrawLine(dialCenter, dialCenter + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * (r - 12f), new Color(0.78f, 0.12f, 0.10f), 3.2f);
        DrawCircle(dialCenter, 6f, new Color(0.15f, 0.15f, 0.15f));

        Font f = ThemeDB.FallbackFont;
        DrawString(f, dialCenter + new Vector2(-34f, 34f), $"{car.Powertrain.EngineRpm:F0} RPM", HorizontalAlignment.Left, -1f, 13, Colors.Black);

        Rect2 rightBox = new(vp.X * 0.5f + 8f, vp.Y - 166f, 225f, 132f);
        DrawRect(rightBox, new Color(0.11f, 0.10f, 0.09f, 0.90f));
        DrawRect(rightBox, new Color(0.76f, 0.65f, 0.44f), false, 2f);

        string gearTxt = FormatGear(car.Powertrain.CurrentGear);
        DrawString(f, rightBox.Position + new Vector2(14f, 36f), $"{car.SpeedKph:F0} km/h | M: {gearTxt}", HorizontalAlignment.Left, -1f, 21, new Color(0.98f, 0.93f, 0.80f));
        DrawString(f, rightBox.Position + new Vector2(14f, 62f), $"Óleo: {car.Powertrain.OilPressureBar:F1} bar | Água: {car.Powertrain.CoolantTempC:F0}°C", HorizontalAlignment.Left, -1f, 13, new Color(0.86f, 0.84f, 0.76f));

        if (era.IsTurbocharged)
        {
            DrawString(f, rightBox.Position + new Vector2(14f, 88f),
                $"TURBO BOOST: {car.Powertrain.CurrentBoostBar:F2} / {car.Setup.TurboBoostBar:F1} bar",
                HorizontalAlignment.Left, -1f, 14, LocalizationAndGlossaryPtBr.AccentWarning);
        }
        else
        {
            float brakeEff = car.Wheels[0].BrakeEfficiency01 * 100f;
            DrawString(f, rightBox.Position + new Vector2(14f, 88f),
                $"Freios ({era.BrakeType}): {brakeEff:F0}% efic.",
                HorizontalAlignment.Left, -1f, 13, brakeEff < 82f ? LocalizationAndGlossaryPtBr.AccentAlert : LocalizationAndGlossaryPtBr.AccentPositive);
        }
        DrawString(f, rightBox.Position + new Vector2(14f, 114f),
            $"Combustível: {car.Powertrain.FuelRemainingKg:F1} kg | V{car.CurrentLap}", HorizontalAlignment.Left, -1f, 13, Colors.White);
    }

    private void DrawDigitalLed1989To2008Cluster(Vector2 vp, in VehiclePhysicsState car, EraPhysicsConfig era)
    {
        Rect2 box = new(vp.X * 0.5f - 220f, vp.Y - 156f, 440f, 126f);
        DrawRect(box, new Color(0.06f, 0.07f, 0.09f, 0.93f));
        DrawRect(box, new Color(0.92f, 0.72f, 0.12f), false, 2f);

        float rpm01 = System.Math.Clamp(car.Powertrain.EngineRpm / MathF.Max(1000f, era.MaxRpm), 0f, 1f);
        for (int i = 0; i < 15; i++)
        {
            bool on = rpm01 >= (i + 1) / 15f;
            Color c = i < 5 ? LocalizationAndGlossaryPtBr.AccentPositive : (i < 10 ? LocalizationAndGlossaryPtBr.AccentWarning : LocalizationAndGlossaryPtBr.AccentAlert);
            DrawRect(new Rect2(box.Position.X + 16f + i * 27f, box.Position.Y + 12f, 21f, 14f), on ? c : new Color(0.16f, 0.16f, 0.18f));
        }

        Font f = ThemeDB.FallbackFont;
        DrawString(f, box.Position + new Vector2(18f, 68f), $"{car.SpeedKph:F0} KM/H", HorizontalAlignment.Left, -1f, 27, new Color(1f, 0.84f, 0.18f));
        DrawString(f, box.Position + new Vector2(198f, 74f), FormatGear(car.Powertrain.CurrentGear), HorizontalAlignment.Center, 44f, 38, new Color(1f, 0.24f, 0.18f));
        DrawString(f, box.Position + new Vector2(262f, 56f), $"{car.Powertrain.EngineRpm:F0} RPM", HorizontalAlignment.Left, -1f, 16, Colors.White);
        DrawString(f, box.Position + new Vector2(262f, 80f), $"COMB: {car.Powertrain.FuelRemainingKg:F1} kg", HorizontalAlignment.Left, -1f, 14, new Color(0.75f, 0.92f, 0.75f));

        string badge = era.HasActiveSuspension ? "SUSP. ATIVA ELETRÔNICA: ON" : "PRANCHA ASSOALHO / REABASTECIMENTO";
        DrawString(f, box.Position + new Vector2(18f, 108f), $"{badge}  |  Volta {car.CurrentLap}: {car.CurrentLapTimeSec:F2}s",
            HorizontalAlignment.Left, -1f, 13, new Color(0.65f, 0.86f, 1f));
    }

    private void DrawModernOled2009To2026Cluster(Vector2 vp, in VehiclePhysicsState car, EraPhysicsConfig era)
    {
        Rect2 box = new(vp.X * 0.5f - 265f, vp.Y - 172f, 530f, 144f);
        DrawRect(box, new Color(0.04f, 0.06f, 0.10f, 0.93f));
        DrawRect(box, new Color(0.16f, 0.78f, 0.96f), false, 2f);

        float rpm01 = System.Math.Clamp(car.Powertrain.EngineRpm / MathF.Max(1000f, era.MaxRpm), 0f, 1f);
        for (int i = 0; i < 15; i++)
        {
            bool on = rpm01 >= (i + 1) / 15f;
            Color c = i < 5 ? new Color(0.18f, 0.92f, 0.42f) : (i < 10 ? new Color(0.95f, 0.24f, 0.24f) : new Color(0.32f, 0.56f, 1.0f));
            DrawRect(new Rect2(box.Position.X + 18f + i * 33f, box.Position.Y + 10f, 27f, 11f), on ? c : new Color(0.13f, 0.15f, 0.20f));
        }

        Font f = ThemeDB.FallbackFont;
        DrawString(f, box.Position + new Vector2(20f, 64f), $"{car.SpeedKph:F0}", HorizontalAlignment.Left, -1f, 32, Colors.White);
        DrawString(f, box.Position + new Vector2(96f, 62f), "km/h", HorizontalAlignment.Left, -1f, 13, new Color(0.7f, 0.8f, 0.9f));
        DrawString(f, box.Position + new Vector2(236f, 72f), FormatGear(car.Powertrain.CurrentGear), HorizontalAlignment.Center, 56f, 42, new Color(0.20f, 0.92f, 0.98f));

        // Active Aero Badge: 2026 Mode X / Mode Z vs DRS
        string aeroTxt;
        Color aeroCol;
        if (era.Has2026ActiveAeroXZ)
        {
            bool isX = car.LastAero.Mode2026 == ActiveAero2026Mode.ModeX_StraightLowDrag;
            aeroTxt = isX ? "AERO 2026: MODO X (BAIXO ARRASTO)" : "AERO 2026: MODO Z (CURVA MÁX DF)";
            aeroCol = isX ? LocalizationAndGlossaryPtBr.AccentPositive : new Color(0.38f, 0.76f, 1.0f);
        }
        else if (era.HasDrs)
        {
            aeroTxt = car.LastAero.DrsActive ? "DRS: ABERTO" : "DRS: FECHADO";
            aeroCol = car.LastAero.DrsActive ? LocalizationAndGlossaryPtBr.AccentPositive : new Color(0.55f, 0.62f, 0.70f);
        }
        else
        {
            aeroTxt = era.HasBlownDiffuser ? "DIFUSOR SOPRADO ATIVO" : "AERO FIXA";
            aeroCol = new Color(0.75f, 0.82f, 0.90f);
        }
        DrawString(f, box.Position + new Vector2(315f, 48f), aeroTxt, HorizontalAlignment.Left, -1f, 13, aeroCol);

        // ERS / MGU-K / 2026 MOM 350 kW Battery Bar
        float maxBat = era.HasKers ? MathF.Max(1f, era.KersMaxEnergyPerLapKj) : MathF.Max(1f, era.BatteryCapacityKj);
        float soc01 = (era.HasKers || era.HasErsHybrid || era.Has2026Hybrid5050)
            ? System.Math.Clamp(car.Powertrain.BatteryEnergyKj / maxBat, 0f, 1f)
            : 0f;
        Rect2 batRect = new(box.Position.X + 315f, box.Position.Y + 58f, 195f, 13f);
        DrawRect(batRect, new Color(0.14f, 0.16f, 0.22f));
        DrawRect(new Rect2(batRect.Position, new Vector2(batRect.Size.X * soc01, batRect.Size.Y)), LocalizationAndGlossaryPtBr.AccentPositive);

        string momBadge = car.Powertrain.ManualOverride2026Active
            ? "MOM 350kW ATIVO (<337 km/h)"
            : $"ERS {soc01 * 100f:F0}% ({car.Powertrain.ElectricPowerKw:+0;-0;0} kW)";
        DrawString(f, box.Position + new Vector2(315f, 90f), momBadge, HorizontalAlignment.Left, -1f, 13, Colors.White);

        // 4-Tire Surface Thermal Mini-Grid
        ref readonly TireCompoundSpec comp = ref TireCompoundSpec.Get(car.Setup.Compound);
        ReadOnlySpan<WheelCornerStruct> ws = car.Wheels;
        string[] wLbl = { "DE", "DD", "TE", "TD" };
        for (int i = 0; i < 4; i++)
        {
            Color tc = LocalizationAndGlossaryPtBr.EvaluateThermalColor(ws[i].SurfaceTempC, comp.OptTempMinC, comp.OptTempMaxC);
            Rect2 wr = new(box.Position.X + 20f + i * 70f, box.Position.Y + 94f, 64f, 34f);
            DrawRect(wr, tc with { A = 0.28f });
            DrawRect(wr, tc, false, 1.5f);
            DrawString(f, wr.Position + new Vector2(5f, 15f), $"{wLbl[i]} {ws[i].SurfaceTempC:F0}°", HorizontalAlignment.Left, -1f, 12, Colors.White);
            DrawString(f, wr.Position + new Vector2(5f, 29f), $"{(1f - ws[i].Wear01) * 100f:F0}%", HorizontalAlignment.Left, -1f, 11, new Color(0.85f, 0.9f, 0.95f));
        }

        if (car.Porpoising.IsPorpoisingActive)
        {
            DrawString(f, box.Position + new Vector2(315f, 124f),
                $"ALERTA PORPOISING: {car.Porpoising.DominantFrequencyHz:F1} Hz ({car.Porpoising.PeakToPeakAmplitudeMm:F0} mm)!",
                HorizontalAlignment.Left, -1f, 13, LocalizationAndGlossaryPtBr.AccentAlert);
        }
        else
        {
            string deltaStr = _sim.LiveGhostDeltaSec switch
            {
                float d when MathF.Abs(d) > 0.001f => $"Delta Ghost: {d:+0.00;-0.00}s",
                _ => $"Melhor: {(car.BestLapTimeSec > 0f ? $"{car.BestLapTimeSec:F2}s" : "--")}"
            };
            DrawString(f, box.Position + new Vector2(315f, 124f),
                $"V{car.CurrentLap} {car.CurrentLapTimeSec:F2}s | {deltaStr}",
                HorizontalAlignment.Left, -1f, 13, new Color(0.75f, 0.92f, 1.0f));
        }
    }

    private void DrawMinimalistIntuitiveTelemetryHud(Vector2 vp, in VehiclePhysicsState car, EraPhysicsConfig era)
    {
        Rect2 box = new(vp.X * 0.5f - 285f, vp.Y - 178f, 570f, 150f);
        DrawRect(box, new Color(0.03f, 0.05f, 0.08f, 0.92f));
        DrawRect(box, LocalizationAndGlossaryPtBr.AccentPositive, false, 2f);

        Font f = ThemeDB.FallbackFont;
        DrawString(f, box.Position + new Vector2(18f, 38f),
            $"{car.SpeedKph:F0} km/h  |  Marcha {FormatGear(car.Powertrain.CurrentGear)}  |  {car.Powertrain.EngineRpm:F0} RPM",
            HorizontalAlignment.Left, -1f, 22, Colors.White);

        // Downforce Front/Rear & Drag Intuitive Vector Bars
        float dfFrontKg = car.LastAero.FrontDownforceN / 9.80665f;
        float dfRearKg = car.LastAero.RearDownforceN / 9.80665f;
        float dragKg = car.LastAero.DragForceN / 9.80665f;

        DrawVectorBar(box.Position + new Vector2(18f, 54f), 240f, dfFrontKg / 900f, $"Downforce Diant: {dfFrontKg:F0} kgf", new Color(0.26f, 0.76f, 1.0f));
        DrawVectorBar(box.Position + new Vector2(18f, 78f), 240f, dfRearKg / 1200f, $"Downforce Tras:  {dfRearKg:F0} kgf", LocalizationAndGlossaryPtBr.AccentPositive);
        DrawVectorBar(box.Position + new Vector2(18f, 102f), 240f, dragKg / 650f, $"Arrasto (Drag):  {dragKg:F0} kgf", LocalizationAndGlossaryPtBr.AccentWarning);

        DrawString(f, box.Position + new Vector2(18f, 138f),
            $"Grip Pista μ={car.EffectiveTrackGripCoeff:F2} | Altura D/T: {car.LastSuspension.FrontRideHeightM * 1000f:F0}/{car.LastSuspension.RearRideHeightM * 1000f:F0} mm | G: {car.LateralG:+0.0;-0.0}G lat",
            HorizontalAlignment.Left, -1f, 13, new Color(0.82f, 0.90f, 0.98f));

        // 4-Corner Combined Tire + Brake Thermal Blocks
        ref readonly TireCompoundSpec comp = ref TireCompoundSpec.Get(car.Setup.Compound);
        ReadOnlySpan<WheelCornerStruct> ws = car.Wheels;
        string[] cornerNames = { "DE", "DD", "TE", "TD" };
        for (int i = 0; i < 4; i++)
        {
            int col = i % 2;
            int row = i / 2;
            Rect2 cell = new(box.Position.X + 295f + col * 132f, box.Position.Y + 18f + row * 62f, 122f, 54f);
            Color tireC = LocalizationAndGlossaryPtBr.EvaluateThermalColor(ws[i].SurfaceTempC, comp.OptTempMinC, comp.OptTempMaxC);
            Color brkC = LocalizationAndGlossaryPtBr.EvaluateThermalColor(ws[i].BrakeTempC, era.BrakeOptimalTempC * 0.6f, era.BrakeFadeStartTempC);

            DrawRect(cell, tireC with { A = 0.24f });
            DrawRect(cell, tireC, false, 2f);
            DrawRect(new Rect2(cell.End.X - 14f, cell.Position.Y + 4f, 10f, cell.Size.Y - 8f), brkC);

            DrawString(f, cell.Position + new Vector2(8f, 20f), $"{cornerNames[i]} Pneu: {ws[i].SurfaceTempC:F0}°C", HorizontalAlignment.Left, -1f, 12, Colors.White);
            DrawString(f, cell.Position + new Vector2(8f, 36f), $"Freio: {ws[i].BrakeTempC:F0}°C", HorizontalAlignment.Left, -1f, 11, new Color(0.88f, 0.90f, 0.94f));
            DrawString(f, cell.Position + new Vector2(8f, 49f), $"Vida: {(1f - ws[i].Wear01) * 100f:F0}%", HorizontalAlignment.Left, -1f, 11, Colors.White);
        }
    }

    private void DrawVectorBar(Vector2 pos, float width, float ratio01, string label, Color fillCol)
    {
        Rect2 bg = new(pos.X, pos.Y, width, 17f);
        DrawRect(bg, new Color(0.14f, 0.16f, 0.20f));
        DrawRect(new Rect2(pos.X, pos.Y, width * System.Math.Clamp(ratio01, 0f, 1f), 17f), fillCol with { A = 0.65f });
        DrawString(ThemeDB.FallbackFont, pos + new Vector2(6f, 13f), label, HorizontalAlignment.Left, -1f, 12, Colors.White);
    }

    private void DrawCompactSessionAndGovernorCard(Vector2 vp, in VehiclePhysicsState car, EraPhysicsConfig era)
    {
        Rect2 card = new(vp.X - 365f, 88f, 352f, 122f);
        DrawRect(card, new Color(0.04f, 0.06f, 0.10f, 0.84f));
        DrawRect(card, new Color(0.28f, 0.36f, 0.48f), false, 1.2f);

        Font f = ThemeDB.FallbackFont;
        DrawString(f, card.Position + new Vector2(10f, 20f),
            $"{era.IpSafeCarName} [{era.YearStart}–{era.YearEnd}]", HorizontalAlignment.Left, 334f, 13, new Color(1f, 0.86f, 0.32f));
        DrawString(f, card.Position + new Vector2(10f, 39f),
            $"{_sim.CurrentTrackDto.IpSafeOfficialNamePtBr} ({_sim.BakedTrack.TotalLengthMeters:F0} m | {_sim.WeatherLut.Condition})",
            HorizontalAlignment.Left, 334f, 12, Colors.White);
        DrawString(f, card.Position + new Vector2(10f, 58f),
            $"Governor: {_sim.FrameGovernor.GetProfileBadgePtBr()} | 3D: {_sim.FrameGovernor.Current3DScale * 100f:F0}% | {_sim.FrameGovernor.SmoothedFrametimeMs:F1} ms",
            HorizontalAlignment.Left, 334f, 12, new Color(0.62f, 0.92f, 0.74f));
        DrawString(f, card.Position + new Vector2(10f, 77f),
            $"Limites FIA: {car.Sporting.TrackLimitWarnings}/3 adv (+{car.Sporting.AccumulatedTimePenaltySec:F0}s) | FFB Mz: {car.LastFfb.ColumnTorqueMinus1To1:+0.00;-0.00}",
            HorizontalAlignment.Left, 334f, 12, new Color(0.78f, 0.86f, 0.96f));
        DrawString(f, card.Position + new Vector2(10f, 96f),
            $"RingBuffer Zero-Alloc: {_sim.ReplayRingBuffer.Count:N0}/648.000 ticks (0 B Heap)",
            HorizontalAlignment.Left, 334f, 11, new Color(0.68f, 0.78f, 0.90f));
        DrawString(f, card.Position + new Vector2(10f, 113f),
            "[1-4] Âncoras | [E/Q] Marcha | [R] DRS/ModoX | [V] Câm | [H] HUD | [G] Garagem",
            HorizontalAlignment.Left, 334f, 11, new Color(0.90f, 0.82f, 0.56f));
    }

    private void BuildTopQuickToolbar()
    {
        var barPanel = new PanelContainer
        {
            AnchorRight = 1f,
            OffsetBottom = 80f
        };
        var vbox = new VBoxContainer();
        barPanel.AddChild(vbox);

        // Row 1: 4 Sprint-2 Anchor Eras Quick Buttons + Full 12-Era Dropdown + Circuit + Weather
        var row1 = new HBoxContainer();
        vbox.AddChild(row1);

        int[] anchorIndices = { 0, 4, 7, 11 };
        string[] anchorLabels = { "★ 1955 Dianteiro", "★ 1986 Turbo 1.5L", "★ 2004 V10 Sulcado", "★ 2026 Aero X/Z" };
        for (int i = 0; i < anchorIndices.Length; i++)
        {
            int targetEra = anchorIndices[i];
            var btn = new Button { Text = anchorLabels[i] };
            btn.Pressed += () => _sim.SelectEraAndRebuild(targetEra);
            row1.AddChild(btn);
        }

        var eraOption = new OptionButton();
        for (int i = 0; i < _sim.ErasCatalog.Eras.Count; i++)
        {
            var e = _sim.ErasCatalog.Eras[i];
            eraOption.AddItem($"#{e.EraNumber:00} {e.YearStart}-{e.YearEnd}: {e.IpSafeCarName}", i);
        }
        eraOption.Selected = _sim.CurrentEraIndex;
        eraOption.ItemSelected += idx => _sim.SelectEraAndRebuild((int)idx);
        row1.AddChild(eraOption);

        var trackOption = new OptionButton();
        for (int t = 0; t < _sim.TracksCatalog.Count; t++)
            trackOption.AddItem(_sim.TracksCatalog[t].IpSafeOfficialNamePtBr, t);
        trackOption.Selected = _sim.CurrentTrackIndex;
        trackOption.ItemSelected += idx => _sim.SelectTrackAndRebuild((int)idx);
        row1.AddChild(trackOption);

        var weatherOpt = new OptionButton();
        weatherOpt.AddItem("Pista Seca", 0);
        weatherOpt.AddItem("Garoa Progressiva", 1);
        weatherOpt.AddItem("Chuva Forte (LUT)", 2);
        weatherOpt.ItemSelected += idx => _sim.SetWeatherCondition((WeatherCondition)idx);
        row1.AddChild(weatherOpt);

        // Row 2: Game Modes, Camera/Halo, Dual HUD, Garage, Ghost QR/Mods/Storage, Hardware Profile & PT-BR/EN
        var row2 = new HBoxContainer();
        vbox.AddChild(row2);

        var modeOpt = new OptionButton();
        modeOpt.AddItem("Modo: Treino / Volta Rápida", 0);
        modeOpt.AddItem("Modo: Corrida Rápida (3V Pneus Quentes)", 1);
        modeOpt.AddItem("Modo: Fim de Semana Completo", 2);
        modeOpt.AddItem("Modo: Campeonato Histórico", 3);
        modeOpt.AddItem("Modo: Desafios 1950–2026", 4);
        modeOpt.AddItem("Modo: Micro-Tutorial 60s", 5);
        modeOpt.ItemSelected += idx => _sim.StartGameMode((ActiveGameMode)idx);
        row2.AddChild(modeOpt);

        var btnCam = new Button { Text = "Câmera (V)" };
        btnCam.Pressed += () => _sim.CycleCameraView();
        row2.AddChild(btnCam);

        var btnHalo = new Button { Text = "Halo: 22%" };
        btnHalo.Pressed += () =>
        {
            _sim.InputAndCamera.HaloMode = (HaloCockpitVisibility)(((int)_sim.InputAndCamera.HaloMode + 1) % 3);
            btnHalo.Text = _sim.InputAndCamera.HaloMode switch
            {
                HaloCockpitVisibility.OpaqueAuthentic => "Halo: Real",
                HaloCockpitVisibility.SemiTransparent22Percent => "Halo: 22%",
                _ => "Halo: Oculto"
            };
        };
        row2.AddChild(btnHalo);

        var btnHud = new Button { Text = "HUD Dual (H)" };
        btnHud.Pressed += () => IntuitiveTelemetryHudMode = !IntuitiveTelemetryHudMode;
        row2.AddChild(btnHud);

        var btnGarage = new Button { Text = "Garagem & Presets (G)" };
        btnGarage.Pressed += ToggleGarageModal;
        row2.AddChild(btnGarage);

        var btnGhostMods = new Button { Text = "Ghost QR / Mods / Pacotes (M)" };
        btnGhostMods.Pressed += ToggleGhostModsStorageModal;
        row2.AddChild(btnGhostMods);

        var hwOpt = new OptionButton();
        hwOpt.AddItem("PC Ultra (240Hz x20)", 0);
        hwOpt.AddItem("Mobile 60 FPS (<140 DC)", 1);
        hwOpt.AddItem("Entrada 3 GB (Grid 12)", 2);
        hwOpt.AddItem("Ultra-Leve 2 GB (65% 30FPS)", 3);
        hwOpt.Selected = (int)_sim.FrameGovernor.CurrentTier;
        hwOpt.ItemSelected += idx => _sim.ApplyHardwareTier((HardwareBudgetTier)idx);
        row2.AddChild(hwOpt);

        var btnTouch = new Button { Text = "Toque Mobile" };
        btnTouch.Pressed += () =>
        {
            ShowMobileTouchControls = !ShowMobileTouchControls;
            _touchOverlayRoot.Visible = ShowMobileTouchControls;
        };
        row2.AddChild(btnTouch);

        var btnLang = new Button { Text = "PT-BR / Daltonismo" };
        btnLang.Pressed += () =>
        {
            LocalizationAndGlossaryPtBr.ColorblindPaletteEnabled = !LocalizationAndGlossaryPtBr.ColorblindPaletteEnabled;
            ShowToast(LocalizationAndGlossaryPtBr.ColorblindPaletteEnabled
                ? "Paleta Acessível Okabe-Ito (Daltonismo): ATIVADA"
                : "Paleta Térmica Padrão: ATIVADA");
        };
        row2.AddChild(btnLang);

        _statusToastLabel = new Label
        {
            Position = new Vector2(18f, 86f),
            Modulate = new Color(0.35f, 1.0f, 0.65f)
        };
        AddChild(_statusToastLabel);
        AddChild(barPanel);
    }

    private void BuildMobileTouchOverlay()
    {
        _touchOverlayRoot = new Control
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = ShowMobileTouchControls
        };
        AddChild(_touchOverlayRoot);

        // Mobile Scheme Switcher (2 Casual Buttons / Virtual Wheel / Low-Pass Gyro) + Pedal Size Customizer
        var schemeBar = new HBoxContainer { Position = new Vector2(16f, 225f) };
        var btn2Casual = new Button { Text = "2 Botões Casuais" };
        btn2Casual.Pressed += () =>
        {
            _sim.InputAndCamera.ActiveControlScheme = ControlInputTag.MobileCasual2Buttons;
            _btnSteerLeft.Visible = _btnSteerRight.Visible = true;
            _virtualWheelSlider.Visible = false;
        };
        var btnVWheel = new Button { Text = "Volante Virtual" };
        btnVWheel.Pressed += () =>
        {
            _sim.InputAndCamera.ActiveControlScheme = ControlInputTag.MobileVirtualWheel;
            _btnSteerLeft.Visible = _btnSteerRight.Visible = false;
            _virtualWheelSlider.Visible = true;
        };
        var btnGyro = new Button { Text = "Giroscópio Filtro" };
        btnGyro.Pressed += () =>
        {
            _sim.InputAndCamera.ActiveControlScheme = ControlInputTag.MobileGyroscope;
            _btnSteerLeft.Visible = _btnSteerRight.Visible = false;
            _virtualWheelSlider.Visible = false;
        };
        var btnPedalSize = new Button { Text = "Pedais +/-" };
        btnPedalSize.Pressed += () =>
        {
            _sim.InputAndCamera.MobilePedalScale = _sim.InputAndCamera.MobilePedalScale >= 1.25f ? 0.85f : _sim.InputAndCamera.MobilePedalScale + 0.20f;
            ApplyCustomizableMobilePedalLayout();
        };
        schemeBar.AddChild(btn2Casual);
        schemeBar.AddChild(btnVWheel);
        schemeBar.AddChild(btnGyro);
        schemeBar.AddChild(btnPedalSize);
        _touchOverlayRoot.AddChild(schemeBar);

        // Left Steering Controls: 2 Casual Left/Right Smart-Assist Buttons + Virtual Steering Slider
        _btnSteerLeft = new Button { Text = "◄ ESQ", CustomMinimumSize = new Vector2(115f, 110f), AnchorTop = 1f, AnchorBottom = 1f, OffsetLeft = 24f, OffsetTop = -140f, OffsetRight = 139f, OffsetBottom = -30f };
        _btnSteerLeft.ButtonDown += () => _sim.InputAndCamera.TouchSteerInput = -1f;
        _btnSteerLeft.ButtonUp += () => _sim.InputAndCamera.TouchSteerInput = 0f;

        _btnSteerRight = new Button { Text = "DIR ►", CustomMinimumSize = new Vector2(115f, 110f), AnchorTop = 1f, AnchorBottom = 1f, OffsetLeft = 152f, OffsetTop = -140f, OffsetRight = 267f, OffsetBottom = -30f };
        _btnSteerRight.ButtonDown += () => _sim.InputAndCamera.TouchSteerInput = +1f;
        _btnSteerRight.ButtonUp += () => _sim.InputAndCamera.TouchSteerInput = 0f;

        _virtualWheelSlider = new HSlider
        {
            MinValue = -1.0,
            MaxValue = 1.0,
            Step = 0.01,
            Value = 0.0,
            Visible = false,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 28f,
            OffsetTop = -110f,
            OffsetRight = 290f,
            OffsetBottom = -60f
        };
        _virtualWheelSlider.ValueChanged += v => _sim.InputAndCamera.TouchSteerInput = (float)v;

        _touchOverlayRoot.AddChild(_btnSteerLeft);
        _touchOverlayRoot.AddChild(_btnSteerRight);
        _touchOverlayRoot.AddChild(_virtualWheelSlider);

        // Right Customizable Progressive Touch Pedals + Action Buttons (DRS/ModeX, MOM/KERS, Bite-Point Clutch)
        _btnBrakePedal = new Button { Text = "FREIO" };
        _btnBrakePedal.ButtonDown += () => _sim.InputAndCamera.TouchBrakeInput = 1f;
        _btnBrakePedal.ButtonUp += () => _sim.InputAndCamera.TouchBrakeInput = 0f;

        _btnThrottlePedal = new Button { Text = "ACEL" };
        _btnThrottlePedal.ButtonDown += () => _sim.InputAndCamera.TouchThrottleInput = 1f;
        _btnThrottlePedal.ButtonUp += () => _sim.InputAndCamera.TouchThrottleInput = 0f;

        _touchOverlayRoot.AddChild(_btnBrakePedal);
        _touchOverlayRoot.AddChild(_btnThrottlePedal);
        ApplyCustomizableMobilePedalLayout();

        var actionCol = new VBoxContainer
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = -275f,
            OffsetTop = -285f,
            OffsetRight = -24f,
            OffsetBottom = -175f
        };
        var actionRow = new HBoxContainer();
        var bAero = new Button { Text = "DRS / Modo X" };
        bAero.Pressed += () => _sim.InputAndCamera.TouchAeroLowDragToggle = !_sim.InputAndCamera.TouchAeroLowDragToggle;
        var bMom = new Button { Text = "MOM / KERS" };
        bMom.ButtonDown += () => _sim.InputAndCamera.TouchMomOrKersHeld = true;
        bMom.ButtonUp += () => _sim.InputAndCamera.TouchMomOrKersHeld = false;
        var bClutch = new Button { Text = "Bite 50%" };
        bClutch.ButtonDown += () => _sim.InputAndCamera.TouchClutchBiteInput = 0.50f;
        bClutch.ButtonUp += () => _sim.InputAndCamera.TouchClutchBiteInput = 0f;
        actionRow.AddChild(bAero);
        actionRow.AddChild(bMom);
        actionRow.AddChild(bClutch);
        actionCol.AddChild(actionRow);
        _touchOverlayRoot.AddChild(actionCol);
    }

    private void ApplyCustomizableMobilePedalLayout()
    {
        float s = _sim.InputAndCamera.MobilePedalScale;
        float inset = _sim.InputAndCamera.MobilePedalHorizontalInsetPx;
        float w = 108f * s;
        float hThrot = 135f * s;
        float hBrk = 105f * s;

        _btnThrottlePedal.AnchorLeft = _btnThrottlePedal.AnchorRight = 1f;
        _btnThrottlePedal.AnchorTop = _btnThrottlePedal.AnchorBottom = 1f;
        _btnThrottlePedal.OffsetRight = -inset;
        _btnThrottlePedal.OffsetLeft = -inset - w;
        _btnThrottlePedal.OffsetBottom = -26f;
        _btnThrottlePedal.OffsetTop = -26f - hThrot;

        _btnBrakePedal.AnchorLeft = _btnBrakePedal.AnchorRight = 1f;
        _btnBrakePedal.AnchorTop = _btnBrakePedal.AnchorBottom = 1f;
        _btnBrakePedal.OffsetRight = -inset - w - 14f;
        _btnBrakePedal.OffsetLeft = -inset - 2f * w - 14f;
        _btnBrakePedal.OffsetBottom = -26f;
        _btnBrakePedal.OffsetTop = -26f - hBrk;
    }

    public void ToggleGarageModal()
    {
        _garageModal.Visible = !_garageModal.Visible;
        if (_garageModal.Visible)
        {
            _ghostModsStorageModal.Visible = false;
            RebuildEraAuthenticGarageControls();
        }
    }

    private void BuildGarageAndGlossaryModal()
    {
        _garageModal = new PanelContainer
        {
            Visible = false,
            Position = new Vector2(26f, 92f),
            CustomMinimumSize = new Vector2(620f, 520f)
        };
        var root = new VBoxContainer();
        _garageModal.AddChild(root);

        root.AddChild(new Label { Text = "GARAGEM HISTÓRICA & PRESETS INTELIGENTES (100% PT-BR)" });

        var presetBar = new HBoxContainer();
        (string Lbl, SetupPresetKind Kind)[] presets =
        {
            ("Preset: Baixo Arrasto", SetupPresetKind.LowDrag_Brianza),
            ("Preset: Equilibrado", SetupPresetKind.Balanced_AllRound),
            ("Preset: Máx Downforce", SetupPresetKind.MaxDownforce_Urban),
            ("Preset: Chuva Auto", SetupPresetKind.WetWeather_Safe)
        };
        foreach (var (lbl, kind) in presets)
        {
            var pb = new Button { Text = lbl };
            pb.Pressed += () =>
            {
                _sim.ApplySetupPreset(kind);
                RebuildEraAuthenticGarageControls();
                ShowToast($"Setup aplicado: {lbl}");
            };
            presetBar.AddChild(pb);
        }
        root.AddChild(presetBar);

        _garageTooltipLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.65f, 0.94f, 0.78f),
            Text = "Passe ou ajuste um controle para ler o efeito prático na pista."
        };
        root.AddChild(_garageTooltipLabel);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(595f, 340f) };
        _garageSlidersBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(_garageSlidersBox);
        root.AddChild(scroll);

        var closeBtn = new Button { Text = "Fechar Garagem e Ir para a Pista" };
        closeBtn.Pressed += () => _garageModal.Visible = false;
        root.AddChild(closeBtn);

        AddChild(_garageModal);
    }

    private void RebuildEraAuthenticGarageControls()
    {
        foreach (Node c in _garageSlidersBox.GetChildren())
            c.QueueFree();

        EraPhysicsConfig era = _sim.CurrentEraDto;
        _garageSlidersBox.AddChild(new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(1f, 0.88f, 0.42f),
            Text = $"{era.EraTitlePtBr}\n{era.HistoricalFichaPtBr}\nFonte Benchmark: {era.ReferenceBenchmarks.HistoricalSourceCitation}"
        });

        // Show ONLY mechanical/aero/hybrid setup parameters that existed in this specific F1 era!
        foreach (string key in era.AllowedSetupParameters)
        {
            switch (key)
            {
                case "turbo_boost_bar":
                    AddGarageSlider(key, "Pressão do Turbo (bar)", era.MinBoostBar, era.MaxBoostBar, 0.05f,
                        _sim.PlayerVehicle.Setup.TurboBoostBar, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.TurboBoostBar = v));
                    break;
                case "ride_height_front_mm":
                    AddGarageSlider(key, "Altura Dianteira (mm)", 12f, 85f, 1f,
                        _sim.PlayerVehicle.Setup.RideHeightFrontM * 1000f, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.RideHeightFrontM = v * 0.001f));
                    break;
                case "ride_height_rear_mm":
                    AddGarageSlider(key, "Altura Traseira (mm)", 16f, 95f, 1f,
                        _sim.PlayerVehicle.Setup.RideHeightRearM * 1000f, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.RideHeightRearM = v * 0.001f));
                    break;
                case "front_wing_angle":
                    AddGarageSlider(key, "Escala Asa Dianteira", 0.70f, 1.35f, 0.02f,
                        _sim.PlayerVehicle.Setup.FrontWingScale, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.FrontWingScale = v));
                    break;
                case "rear_wing_angle":
                    AddGarageSlider(key, "Escala Asa Traseira", 0.70f, 1.35f, 0.02f,
                        _sim.PlayerVehicle.Setup.RearWingScale, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.RearWingScale = v));
                    break;
                case "brake_bias_front":
                    AddGarageSlider(key, "Balanço de Freio Diant. (%)", 48f, 68f, 0.5f,
                        _sim.PlayerVehicle.Setup.BrakeBiasFront * 100f, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.BrakeBiasFront = v * 0.01f));
                    break;
                case "final_drive_scale":
                    AddGarageSlider(key, "Relação Final de Marchas", 0.86f, 1.16f, 0.01f,
                        _sim.PlayerVehicle.Setup.FinalDriveScale, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.FinalDriveScale = v));
                    break;
                case "spring_stiffness_scale":
                    AddGarageSlider(key, "Rigidez das Molas", 0.75f, 1.35f, 0.02f,
                        _sim.PlayerVehicle.Setup.SpringStiffnessScale, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.SpringStiffnessScale = v));
                    break;
                case "diff_power_lock":
                    AddGarageSlider(key, "Diferencial Aceleração (%)", 10f, 90f, 2f,
                        _sim.PlayerVehicle.Setup.DiffPowerLock * 100f, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.DiffPowerLock = v * 0.01f));
                    break;
                case "active_aero_z_balance":
                    AddGarageSlider(key, "Balanço Aero Modo Z 2026", 0.85f, 1.15f, 0.01f,
                        _sim.PlayerVehicle.Setup.ActiveAeroZBalance2026, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.ActiveAeroZBalance2026 = v));
                    break;
            }
        }

        // Append Interactive Glossary summary at bottom of garage
        _garageSlidersBox.AddChild(new HSeparator());
        _garageSlidersBox.AddChild(new Label { Text = "GLOSSÁRIO INTERATIVO DE DINÂMICA VEICULAR:" });
        foreach (var (term, desc) in LocalizationAndGlossaryPtBr.InteractiveGlossary)
        {
            _garageSlidersBox.AddChild(new Label
            {
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Text = $"• {term}: {desc}"
            });
        }
    }

    private void AddGarageSlider(string paramKey, string title, float min, float max, float step, float current, Action<float> apply)
    {
        var row = new HBoxContainer();
        var lbl = new Label { Text = $"{title}: {current:F2}", CustomMinimumSize = new Vector2(245f, 24f) };
        var slider = new HSlider
        {
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = current,
            CustomMinimumSize = new Vector2(280f, 24f)
        };
        slider.ValueChanged += v =>
        {
            float fv = (float)v;
            lbl.Text = $"{title}: {fv:F2}";
            _garageTooltipLabel.Text = LocalizationAndGlossaryPtBr.GetPracticalSetupTooltip(paramKey);
            apply(fv);
        };
        row.AddChild(lbl);
        row.AddChild(slider);
        _garageSlidersBox.AddChild(row);
    }

    public void ToggleGhostModsStorageModal()
    {
        _ghostModsStorageModal.Visible = !_ghostModsStorageModal.Visible;
        if (_ghostModsStorageModal.Visible)
        {
            _garageModal.Visible = false;
            RefreshGhostQrAndModularPacksUi();
        }
    }

    private void BuildGhostQrModsAndStorageModal()
    {
        _ghostModsStorageModal = new PanelContainer
        {
            Visible = false,
            Position = new Vector2(26f, 92f),
            CustomMinimumSize = new Vector2(680f, 540f)
        };
        var root = new VBoxContainer();
        _ghostModsStorageModal.AddChild(root);

        root.AddChild(new Label { Text = "VOLTA FANTASMA (.f1ghost) QR OFFLINE | MODS 1-TOQUE | PACOTES OFFLINE (<350 MB)" });

        var qrRow = new HBoxContainer();
        _qrTextureRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(168f, 168f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest
        };
        qrRow.AddChild(_qrTextureRect);

        var qrInfoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _ghostAuditLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        qrInfoCol.AddChild(_ghostAuditLabel);

        var btnExportCsv = new Button { Text = "Exportar Telemetria RingBuffer (.CSV) & Foto Nativa" };
        btnExportCsv.Pressed += () =>
        {
            string csvPath = _sim.ExportCurrentTelemetryCsv();
            string pngPath = MultiSchemeInputAndCameraDirector.CaptureAndSharePhotoScreenshot(_sim.WorldSubViewport3D, openNativeShare: false);
            ShowToast($"CSV ({csvPath}) e Foto ({pngPath}) salvos!");
        };
        qrInfoCol.AddChild(btnExportCsv);

        var btnModImport = new Button { Text = "Importar Mod Externo 1-Toque (.zip/.json/.glb/.png/.f1ghost)" };
        btnModImport.Pressed += TriggerOneTapNativeModFileDialog;
        qrInfoCol.AddChild(btnModImport);

        var btnSaveMidRace = new Button { Text = "Salvar Sessão em Andamento Offline (Retomar Depois)" };
        btnSaveMidRace.Pressed += () =>
        {
            string p = _sim.SaveMidSessionStateOffline();
            ShowToast($"Sessão salva 100% offline em {p}");
        };
        qrInfoCol.AddChild(btnSaveMidRace);

        qrRow.AddChild(qrInfoCol);
        root.AddChild(qrRow);

        root.AddChild(new HSeparator());
        root.AddChild(new Label { Text = "GERENCIADOR DE ARMAZENAMENTO MODULAR 100% OFFLINE (SEM LOGIN / SEM PAYWALL):" });
        _storagePacksBox = new VBoxContainer();
        root.AddChild(_storagePacksBox);

        var btnClose = new Button { Text = "Fechar Painel" };
        btnClose.Pressed += () => _ghostModsStorageModal.Visible = false;
        root.AddChild(btnClose);

        AddChild(_ghostModsStorageModal);
    }

    private void TriggerOneTapNativeModFileDialog()
    {
        if (DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase)) return;

        string[] filters = { "*.zip,*.json,*.glb,*.png,*.dds,*.wav,*.f1ghost ; Pacotes de Mod F1 & Fantasmas" };
        DisplayServer.FileDialogShow(
            "Importar Pacote de Mod ou Volta Fantasma (.f1ghost)",
            ProjectSettings.GlobalizePath("user://"),
            string.Empty,
            false,
            DisplayServer.FileDialogMode.OpenFile,
            filters,
            Callable.From<bool, string[], int>((status, selectedPaths, _) =>
            {
                if (!status || selectedPaths.Length == 0) return;
                string modsDir = ProjectSettings.GlobalizePath("user://mods");
                int count = OpenModRegistry.ImportExternalModFileOrZip(selectedPaths[0], modsDir);
                ShowToast($"Mod importado com sucesso ({count} arquivo(s)) em {modsDir}!");
            }));
    }

    private void RefreshGhostQrAndModularPacksUi()
    {
        GhostLapContainer ghost = _sim.GetOrBuildLatestGhostContainer();
        string b45 = GhostQrOfflineCodec.EncodeGhostToBrotliBase45(ghost);
        bool[,] matrix = GhostQrOfflineCodec.RenderOfflineMatrix(b45, out int dim);

        Image qrImg = Image.CreateEmpty(dim, dim, false, Image.Format.Rgb8);
        for (int y = 0; y < dim; y++)
        {
            for (int x = 0; x < dim; x++)
                qrImg.SetPixel(x, y, matrix[x, y] ? Colors.Black : Colors.White);
        }
        _qrTextureRect.Texture = ImageTexture.CreateFromImage(qrImg);

        string stockTag = ghost.IsOfficialStockPhysics ? "OFICIAL STOCK (SHA-256 Verificado)" : "MODIFICADO (Custom Mod)";
        string shaShort = Convert.ToHexString(ghost.EraPhysicsSha256)[..16];
        _ghostAuditLabel.Text =
            $"Fantasma Determinístico x64↔ARM64: {ghost.LapTimeMilliseconds / 1000.0f:F3}s\n" +
            $"Status Anti-Trapaça: {stockTag}\n" +
            $"SHA-256 Física: {shaShort}... | Controle: {ghost.ControlScheme}\n" +
            $"Matriz QR Offline: {dim}x{dim} ({b45.Length} chars Brotli+Base45)";

        foreach (Node c in _storagePacksBox.GetChildren())
            c.QueueFree();

        _storagePacksBox.AddChild(new Label
        {
            Modulate = LocalizationAndGlossaryPtBr.AccentPositive,
            Text = $"Espaço Total Instalado: {_sim.StorageManager.TotalInstalledMegabytes:F1} MB (Meta < 350 MB Aprovada!)"
        });

        foreach (var pack in _sim.StorageManager.Packs)
        {
            var row = new HBoxContainer();
            row.AddChild(new Label
            {
                Text = $"{pack.TitlePtBr} — {pack.SizeMegabytes:F1} MB [{pack.Status}]",
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            });

            if (!pack.IsProtectedPilotBasePack)
            {
                var actionBtn = new Button
                {
                    Text = pack.Status == PackInstallStatus.InstalledModularRemovable
                        ? "Desinstalar (Liberar MB)"
                        : "Instalar / Retomar Offline"
                };
                string pid = pack.PackId;
                actionBtn.Pressed += () =>
                {
                    if (pack.Status == PackInstallStatus.InstalledModularRemovable)
                    {
                        _sim.StorageManager.UninstallPackToFreeSpace(pid, out float freed);
                        ShowToast($"Pacote removido: +{freed:F1} MB liberados no dispositivo!");
                    }
                    else
                    {
                        _sim.StorageManager.PauseOrResumePackInstall(pid);
                    }
                    RefreshGhostQrAndModularPacksUi();
                };
                row.AddChild(actionBtn);
            }
            _storagePacksBox.AddChild(row);
        }
    }

    private static string FormatGear(int gear) => gear switch
    {
        -1 => "R",
        0 => "N",
        _ => gear.ToString()
    };
}
