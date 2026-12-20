using System;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using F1SimCore.Physics.Track;
using Godot;
using static F1Sim.GodotClient.Scripts.Broadcast;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Reads snapshots on the render thread. No HUD work is scheduled by the simulation tick.</summary>
public partial class RaceHud : Control
{
    private SimulationBootstrap _sim = null!;
    private DualHudAndModalsPtBr _hud = null!;
    private Font _font = null!, _display = null!;
    private StyleBoxFlat _card = null!;
    private double _elapsed;
    private static readonly Color Amber = new("FFB348"), Cyan = new("5FE9FF");

    public void Bind(SimulationBootstrap sim, DualHudAndModalsPtBr hud, Action pause, Action pit)
    {
        _sim = sim;
        _hud = hud;
        _font = Bold;
        _display = Display;
        _card = Box(new Color("090E18F1"), 0, 12, Line);
        var actions = HBox(8);
        actions.AnchorLeft = actions.AnchorRight = 1;
        actions.OffsetLeft = -405;
        actions.OffsetRight = -22;
        actions.OffsetTop = 20;
        actions.Alignment = BoxContainer.AlignmentMode.End;
        actions.AddChild(Broadcast.Button("Dados", () => hud.IntuitiveTelemetryHudMode = !hud.IntuitiveTelemetryHudMode));
        actions.AddChild(Broadcast.Button("Boxes", pit));
        actions.AddChild(Broadcast.Button("Pausa", pause, true));
        AddChild(actions);
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        _elapsed += delta;
        if (_elapsed < 1.0 / 30) return;
        _elapsed %= 1.0 / 30;
        QueueRedraw();
    }

    public static int Speed(float kmh) => MathF.Abs(kmh) < 0.5f ? 0 : (int)MathF.Round(kmh, MidpointRounding.AwayFromZero);

    internal static string PhaseName(in PitStopRuntimeState p) => p.Phase switch
    {
        PitStopPhase.EnteringLane => "Entrada nos boxes",
        PitStopPhase.StoppingInBox => "Parando no box",
        PitStopPhase.Servicing => $"Serviço   {p.RemainingStationarySec:F1} s",
        PitStopPhase.ExitingLane => "Saída dos boxes",
        _ => p.Requested ? "Ordem confirmada" : "Na pista"
    };

    internal static string CompoundName(TireCompoundType id) => id switch
    {
        TireCompoundType.HistoricalBiasPly => "Diagonal clássico",
        TireCompoundType.WideSlickClassic => "Slick clássico",
        TireCompoundType.Grooved1998_2008 => "Sulcado",
        TireCompoundType.GroovedSoft => "Sulcado macio",
        TireCompoundType.GroovedHard => "Sulcado duro",
        TireCompoundType.Soft => "Macio",
        TireCompoundType.Medium => "Médio",
        TireCompoundType.Hard => "Duro",
        TireCompoundType.Supersoft => "Supermacio",
        TireCompoundType.Ultrasoft => "Ultramacio",
        TireCompoundType.Hypersoft => "Hipermacio",
        TireCompoundType.Superhard => "Superduro",
        TireCompoundType.Intermediate => "Intermediário",
        TireCompoundType.ExtremeWet => "Chuva extrema",
        TireCompoundType.StreetPerformance => "Esportivo",
        >= TireCompoundType.PirelliC1 and <= TireCompoundType.PirelliC5 => $"C{1 + (int)id - (int)TireCompoundType.PirelliC1}",
        _ => id.ToString()
    };

    private void PrintAt(float x, float y, string text, int size, Color color, float width, bool display = false)
    {
        Font font = display ? _display : _font;
        float length = font.GetStringSize(text, fontSize: size).X;
        if (length > width) size = Math.Max(14, (int)(size * width / length));
        DrawString(font, new Vector2(x, y), text, HorizontalAlignment.Left, width, size, color);
    }

    private static Color Rgb(uint hex) => new(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);

    public override void _Draw()
    {
        if (_sim == null) return;
        ref readonly var car = ref _sim.PlayerVehicle;
        ref readonly var pit = ref car.PitStop;
        int year = _sim.PlayerEra.YearStart;
        DrawStyleBox(_card, new Rect2(22, 20, 412, 100));
        DrawRect(new Rect2(22, 33, 5, 73), Red);
        PrintAt(42, 54, $"#{_sim.PlayerDriverNumber}   {_sim.PlayerDriverName}", 25, White, 260, true);
        PrintAt(314, 53, $"{year}", 23, Muted, 90);
        PrintAt(42, 95, _sim.TargetLaps > 0 ? $"VOLTA {_sim.LapNumber}/{_sim.TargetLaps}" : $"VOLTA  {car.CurrentLap:00}", 22, Muted, 112);
        int ms = (int)MathF.Round(car.CurrentLapTimeSec * 1000);
        PrintAt(166, 95, $"{ms / 60000}:{ms / 1000 % 60:00}.{ms % 1000:000}", 27, White, 130);
        PrintAt(314, 95, $"PIT  {pit.PitStopsCompleted:00}", 21, Muted, 100);

        DrawRaceControl(in car);
        DrawInstruments(in car, year);
        if (_hud.IntuitiveTelemetryHudMode) DrawTelemetry(in car);
    }

    internal static string PitEntry(SimulationBootstrap sim)
    {
        ref readonly var track = ref sim.BakedTrack;
        string side = track.PitSide == TrackEdgeSide.Right ? "direita" : "esquerda";
        float distance = track.WrapDistance(track.PitEntryM - sim.PlayerVehicle.SplineDistanceM);
        return $"Entrada à {side}   •   {distance:F0} m   •   {track.PitSpeedLimitMps * 3.6f:F0} km/h";
    }

    private void DrawRaceControl(in VehiclePhysicsState car)
    {
        float x = (Size.X - 500) / 2;
        ref readonly var rules = ref _sim.RaceRules;
        ref readonly var pit = ref car.PitStop;
        if (car.IsRetiredDnf)
        {
            DrawStyleBox(_card, new Rect2(x, 20, 500, 72));
            PrintAt(x + 20, 64, "ABANDONO    /    Abra Pausa para reiniciar", 24, Red, 460);
        }
        else if (rules.StartPhase != StartSequencePhase.LightsOutRacing)
        {
            DrawStyleBox(_card, new Rect2(x + 88, 20, 324, 105));
            for (int i = 0; i < 5; i++) DrawCircle(new Vector2(x + 138 + i * 56, 55), 18, i < rules.RedLightsCount ? Red : Line);
            float clutch = _sim.LastPlayerCommand.ManualClutchDisengage01;
            PrintAt(x + 115, 105, $"EMBREAGEM    {clutch * 100:F0}%", 18, White, 163);
            DrawRect(new Rect2(x + 284, 94, 105, 10), Line);
            DrawRect(new Rect2(x + 328, 94, 17, 10), Green);
            DrawRect(new Rect2(x + 282 + clutch * 105, 90, 4, 18), White);
        }
        else if (pit.Requested || pit.Phase != PitStopPhase.None)
        {
            DrawStyleBox(_card, new Rect2(x, 20, 500, 90));
            PrintAt(x + 20, 55, PhaseName(pit), 26, Green, 460);
            string delay = pit.LastResult.HadWheelGunDelay ? $"    •    Atraso +{pit.LastResult.HumanCrewErrorDelaySec:F2} s" : "";
            string detail = pit.Requested ? PitEntry(_sim) : $"{CompoundName(pit.Order.NextCompound)}{delay}";
            PrintAt(x + 20, 90, detail, 22, White, 460);
        }
        else if (car.Components.ActiveFailureFlags != MechanicalFailureFlags.None || car.Damage.WheelDetachedMask != 0
            || car.Damage.FrontWingDetached || car.Damage.RearWingDetached)
        {
            DrawStyleBox(_card, new Rect2(x, 20, 500, 72));
            PrintAt(x + 20, 64, $"ALERTA    /    {Failures(in car)}", 24, Amber, 460);
        }
    }

    private void DrawInstruments(in VehiclePhysicsState car, int year)
    {
        var era = _sim.CurrentEraDto;
        ref readonly var engine = ref car.Powertrain;
        float rpm = Math.Clamp(engine.EngineRpm / MathF.Max(1000, era.MaxRpm), 0, 1);
        float x = (Size.X - 480) / 2, y = Size.Y - 165;
        bool analog = year <= 1980, led = year is >= 1981 and <= 2008;
        Color accent = analog ? new Color("FFE5BD") : led ? Amber : Cyan;
        DrawStyleBox(_card, new Rect2(x, y, 480, 143));
        if (analog)
        {
            Vector2 center = new(x + 74, y + 71);
            DrawCircle(center, 58, accent);
            const float start = MathF.PI * 0.75f, sweep = MathF.PI * 1.5f;
            for (int i = 0; i <= 30; i++)
            {
                Vector2 dir = Vector2.FromAngle(start + sweep * i / 30);
                DrawLine(center + dir * 52, center + dir * (i % 5 == 0 ? 40 : 47), i >= 27 ? Red : Ink, 2, true);
            }
            DrawLine(center, center + Vector2.FromAngle(start + sweep * rpm) * 46, Red, 4, true);
            DrawCircle(center, 5, Ink);
            PrintAt(x + 37, y + 106, $"{engine.EngineRpm:F0} rpm", 16, Ink, 76);
        }
        else
        {
            for (int i = 0; i < 24; i++)
            {
                Color light = i >= 20 ? Red : accent;
                DrawRect(new Rect2(x + 18 + 18.6f * i, y + 16, led ? 14 : 16, led ? 14 : 9), rpm * 24 > i ? light : Line);
            }
            PrintAt(x + 19, y + 64, $"{engine.EngineRpm:F0}", 30, accent, 105, true);
            PrintAt(x + 20, y + 88, "RPM", 17, Muted, 100);
        }
        PrintAt(x + 155, y + 87, $"{Speed(car.SpeedKph)}", 61, White, 116, true);
        PrintAt(x + 277, y + 86, "km/h", 19, Muted, 57);
        string gear = engine.CurrentGear switch { -1 => "R", 0 => "N", _ => engine.CurrentGear.ToString() };
        PrintAt(x + 363, y + 87, gear, 58, accent, 60, true);
        if (_sim.SuggestedGear > 0) PrintAt(x + 422, y + 78, $"›{_sim.SuggestedGear}", 25, Green, 42);
        if (analog || led)
        {
            PrintAt(x + 154, y + 120, $"{engine.FuelRemainingKg:F1} kg     /     Óleo  {engine.OilTempC:F0}°C", 20, White, 303);
            return;
        }
        string aero = era.Has2026ActiveAeroXZ
            ? car.LastAero.Mode2026 == ActiveAero2026Mode.ModeX_StraightLowDrag ? "MODO X" : "MODO Z"
            : era.HasDrs ? car.LastAero.DrsActive ? "DRS ATIVO" : "DRS" : "";
        PrintAt(x + 352, y + 121, aero, 19, car.LastAero.DrsActive ? Green : accent, 111);
        PrintAt(x + 20, y + 121, $"{engine.FuelRemainingKg:F1} kg", 19, White, 98);
        if (era.HasKers || era.HasErsHybrid || era.Has2026Hybrid5050)
        {
            float maxKj = era.HasKers ? era.KersMaxEnergyPerLapKj : era.BatteryCapacityKj;
            float charge = Math.Clamp(engine.BatteryEnergyKj / MathF.Max(1, maxKj), 0, 1);
            string hybrid = engine.ManualOverride2026Active ? "MOM" : era.HasKers ? "KERS" : "ERS";
            PrintAt(x + 149, y + 119, $"{hybrid}  {charge * 100:F0}%    {engine.ElectricPowerKw:F0} kW", 17, Green, 179);
            DrawRect(new Rect2(x + 149, y + 125, 178, 5), Line);
            DrawRect(new Rect2(x + 149, y + 125, 178 * charge, 5), Green);
        }
    }

    private static string Failures(in VehiclePhysicsState car)
    {
        var damage = car.Damage;
        string list = "";
        void Add(string name) => list += list.Length == 0 ? name : $"  •  {name}";
        if (damage.FrontWingDetached) Add("Sem asa dianteira");
        if (damage.RearWingDetached) Add("Sem asa traseira");
        if (damage.WheelDetachedMask != 0)
        {
            for (int i = 0; i < 4; i++)
                if ((damage.WheelDetachedMask & (1 << i)) != 0) Add($"Sem roda {Corner(i)}");
        }
        var flags = car.Components.ActiveFailureFlags;
        for (int i = 0; i < 12; i++)
        {
            var flag = (MechanicalFailureFlags)(1u << i);
            if ((flags & flag) == 0) continue;
            Add(flag switch
            {
                MechanicalFailureFlags.IceOverheatingDerate => "Motor quente",
                MechanicalFailureFlags.IceCylinderMisfire => "Ignição",
                MechanicalFailureFlags.IceBlownTerminal => "Motor fundido",
                MechanicalFailureFlags.TurboLagOrWasteGateFault => "Turbo",
                MechanicalFailureFlags.ErsMguKOffline => "ERS",
                MechanicalFailureFlags.GearboxMissingGears => "Marchas",
                MechanicalFailureFlags.GearboxStuckTerminal => "Câmbio travado",
                MechanicalFailureFlags.HydraulicSteeringHeavy => "Direção",
                MechanicalFailureFlags.DrsOrActiveAeroStuck => "Aero",
                MechanicalFailureFlags.BrakeFailure => "Freios",
                MechanicalFailureFlags.RadiatorLeak => "Radiador",
                _ => "Furo"
            });
        }
        return list.Length == 0 ? "Sem falhas ou peças soltas" : list;
    }

    private static string Corner(int index) => index switch { 0 => "FL", 1 => "FR", 2 => "RL", _ => "RR" };

    private void DrawTelemetry(in VehiclePhysicsState car)
    {
        float x = Size.X - 490;
        DrawStyleBox(_card, new Rect2(x - 16, 96, 484, 430));
        var supplier = _sim.PlayerEra.TireSupplier;
        var compound = TireCompoundSpec.Get(car.Setup.Compound);
        DrawRect(new Rect2(x, 115, 7, 22), Rgb(TireSupplierSpec.Get(supplier).BrandAccentHex));
        PrintAt(x + 17, 134, supplier.ToString(), 23, White, 178);
        DrawArc(new Vector2(x + 217, 126), 10, 0, Mathf.Tau, 32, Rgb(compound.SidewallColorHex), 4, true);
        PrintAt(x + 240, 134, CompoundName(car.Setup.Compound), 23, White, 210);
        PrintAt(x, 170, "PNEU", 16, Muted, 45);
        PrintAt(x + 60, 170, "SUP.", 16, Muted, 60);
        PrintAt(x + 127, 170, "CARC.", 16, Muted, 65);
        PrintAt(x + 200, 170, "DESG.", 16, Muted, 70);
        PrintAt(x + 278, 170, "GRÃOS", 16, Muted, 72);
        PrintAt(x + 363, 170, "BOLHAS", 16, Muted, 88);
        ReadOnlySpan<WheelCornerStruct> wheels = car.Wheels;
        for (int i = 0; i < 4; i++)
        {
            ref readonly var wheel = ref wheels[i];
            float y = 202 + i * 31;
            var heat = LocalizationAndGlossaryPtBr.EvaluateThermalColor(wheel.SurfaceTempC, compound.OptTempMinC, compound.OptTempMaxC);
            PrintAt(x, y, Corner(i), 21, Muted, 44);
            PrintAt(x + 60, y, $"{wheel.SurfaceTempC:F0}°", 21, heat, 63);
            PrintAt(x + 127, y, $"{wheel.CarcassTempC:F0}°", 21, White, 65);
            PrintAt(x + 200, y, $"{wheel.Wear01 * 100:F0}%", 21, wheel.Wear01 > 0.78f ? Amber : White, 73);
            PrintAt(x + 278, y, $"{wheel.Graining01 * 100:F0}%", 21, White, 75);
            PrintAt(x + 363, y, $"{wheel.Blistering01 * 100:F0}%", 21, White, 88);
        }
        DrawRect(new Rect2(x, 312, 450, 1), Line);
        ref readonly var p = ref car.Powertrain;
        PrintAt(x, 344, $"Água  {p.CoolantTempC:F0}°C      Óleo  {p.OilTempC:F0}°C      ERS  {p.ErsTempC:F0}°C", 20, White, 450);
        PrintAt(x, 375, $"Ar sujo  {p.DirtyAirHeatFactor01 * 100:F0}%       Potência térmica  {p.ThermalPowerScale01 * 100:F0}%", 20, White, 450);
        PrintAt(x, 406, $"Carga  {car.LastAero.TotalDownforceN:F0} N       Arrasto  {car.LastAero.DragForceN:F0} N", 20, White, 450);
        DrawRect(new Rect2(x, 421, 450, 1), Line);
        PrintAt(x, 455, Failures(in car), 20, Amber, 450);
        PrintAt(x, 497, $"Δ fantasma  {_sim.LiveGhostDeltaSec:+0.000;-0.000;0.000} s", 20, Muted, 240);
        ref readonly var pit = ref car.PitStop;
        if (pit.LastResult.HadWheelGunDelay)
            PrintAt(x + 250, 497, $"Atraso  +{pit.LastResult.HumanCrewErrorDelaySec:F2} s", 20, Amber, 200);
    }
}
