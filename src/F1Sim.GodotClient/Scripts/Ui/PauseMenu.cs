using System;
using System.Globalization;
using F1Sim.Core;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>The simulation checks IsMenuOpen before stepping. UI remains responsive while stopped.</summary>
public partial class PauseMenu : Control
{
    private enum Page { Pause, Options, Assists, Pit, Results }
    private Page _page;
    private SimulationBootstrap _sim = null!;
    private DualHudAndModalsPtBr _hud = null!;
    private PanelContainer _panel = null!;

    public void Bind(SimulationBootstrap sim, DualHudAndModalsPtBr hud)
    {
        _sim = sim;
        _hud = hud;
        var shade = new ColorRect { Color = new Color("030713C9"), AnchorRight = 1, AnchorBottom = 1 };
        AddChild(shade);
        var area = new MarginContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(area);
        Broadcast.ApplySafeArea(area, 32, 20);
        var center = new CenterContainer();
        area.AddChild(center);
        _panel = Broadcast.Panel(32);
        center.AddChild(_panel);
    }

    private void Replace(Page page, Control content, float width)
    {
        _page = page;
        foreach (var old in _panel.GetChildren())
        {
            _panel.RemoveChild(old);
            old.QueueFree();
        }
        _panel.CustomMinimumSize = new Vector2(width, 0);
        _panel.AddChild(content);
        Show();
    }

    private VBoxContainer Header(string title)
    {
        var body = Broadcast.VBox(16);
        body.AddChild(Broadcast.Text($"F1SIM     /     {_sim.PlayerEra.YearStart}     /     VOLTA {_sim.LapNumber:00}",
            18, Broadcast.Red, true));
        body.AddChild(Broadcast.Text(title, 42, Broadcast.White, true));
        return body;
    }

    private static void Pair(VBoxContainer body, Control left, Control right)
    {
        var row = Broadcast.HBox(14);
        left.SizeFlagsHorizontal = right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(left);
        row.AddChild(right);
        body.AddChild(row);
    }

    public void Open(bool pit = false)
    {
        if (pit) { PitOrder(); return; }
        var body = Header("Pausa");
        var circuit = Broadcast.Text(_sim.CurrentTrackDto.IpSafeOfficialNamePtBr, 22, Broadcast.Muted);
        circuit.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(circuit);
        body.AddChild(Broadcast.Button("Continuar", Hide, true));
        Pair(body, Broadcast.Button("Ordem de pit stop", PitOrder),
            Broadcast.Button("Telemetria", () => { _hud.IntuitiveTelemetryHudMode = true; Hide(); }));
        Pair(body, Broadcast.Button("Opções", Options), Broadcast.Button("Garagem", () => { Hide(); _hud.ToggleGarageModal(); }));
        Pair(body, Broadcast.Button("Reiniciar", () => { _sim.RestartRace(); Hide(); }),
            Broadcast.Button("Sair para o menu", () => ScreenRouter.Go(this, "MainMenu")));
        if (_sim.InCareer)
        {
            var save = Broadcast.Button("Salvar e voltar à carreira", _sim.SaveToCareerHub, true);
            save.Name = "CareerSave";
            body.AddChild(save);
        }
        Replace(Page.Pause, body, 840);
    }

    public void Back()
    {
        if (_page == Page.Results) return;
        if (_page == Page.Pause) Hide();
        else if (_page == Page.Assists) Options();
        else Open();
    }

    internal void Results(int position)
    {
        var app = GameAppState.Current;
        var car = _sim.PlayerVehicle;
        var body = Header(car.IsRetiredDnf ? "Abandono" : app.Mode == F1Sim.ModularDownload.SessionGameMode.TimeTrial
            ? "Time Trial" : $"Chegada    /    P{position}");
        body.AddChild(Broadcast.Text($"{app.DriverName}     /     {app.Year}", 25, Broadcast.White, true));
        if (car.BestLapTimeSec > 0f)
            body.AddChild(Broadcast.Text($"Melhor volta   {car.BestLapTimeSec:F3} s", 24, Broadcast.Green));
        if (app.Mode == F1Sim.ModularDownload.SessionGameMode.Championship &&
            app.RoundIndex + 1 < app.Repository.GetCalendar(app.Year).Rounds.Count)
            body.AddChild(Broadcast.Button("Próxima etapa", () =>
            {
                app.RoundIndex++;
                app.SelectedCompound = null;
                app.Weather = F1SimCore.Physics.Weather.WeatherCondition.Dry;
                ScreenRouter.Go(this, "SessionStepWizard");
            }, true));
        if (app.CareerRace) body.AddChild(Broadcast.Button("Voltar à carreira", () => ScreenRouter.Go(this, "CareerHub"), true));
        body.AddChild(Broadcast.Button("Sair para o menu", () => ScreenRouter.Go(this, "MainMenu")));
        Replace(Page.Results, body, 850);
    }

    internal void Assists() => Replace(Page.Assists, AssistPanel.Create(Back, _sim), 1100);

    internal bool HasAssistButtons() =>
        _page == Page.Assists && _panel.FindChild("Assist_abs", owned: false) is Button { FocusMode: FocusModeEnum.None }
        && _panel.FindChild("EnableAll", owned: false) is Button && _panel.FindChild("DisableAll", owned: false) is Button;

    internal void Options()
    {
        var body = Header("Opções");
        body.AddChild(Broadcast.Button("Assistências de pilotagem", Assists, true));
        var camera = _sim.InputAndCamera;
        Button Switch(string title, Func<bool> read, Action<bool> write)
        {
            var button = Broadcast.Button("", () => write(!read()));
            void Refresh() => button.Text = $"{title}   •   {(read() ? "Sim" : "Não")}";
            button.Pressed += Refresh;
            Refresh();
            return button;
        }
        Pair(body, Switch("Telemetria", () => _hud.IntuitiveTelemetryHudMode, v => _hud.IntuitiveTelemetryHudMode = v),
            Switch("Paleta acessível", () => LocalizationAndGlossaryPtBr.ColorblindPaletteEnabled,
                v => LocalizationAndGlossaryPtBr.ColorblindPaletteEnabled = v));
        var touch = Switch("Controles de toque", () => _hud.ShowMobileTouchControls, v => _hud.ShowMobileTouchControls = v);
        if (OS.HasFeature("mobile") || OS.GetName() is "Android" or "iOS")
            Pair(body, touch, Switch("Acelerador analógico lateral", () => camera.AnalogSideThrottle, v => camera.AnalogSideThrottle = v));
        else body.AddChild(touch);
        var halo = Broadcast.Button("", () => camera.HaloMode = (HaloCockpitVisibility)(((int)camera.HaloMode + 1) % 3));
        void HaloLabel() => halo.Text = camera.HaloMode switch
        {
            HaloCockpitVisibility.OpaqueAuthentic => "Halo opaco",
            HaloCockpitVisibility.SemiTransparent22Percent => "Halo translúcido",
            _ => "Pilar central oculto"
        };
        HaloLabel();
        halo.Pressed += HaloLabel;
        Pair(body, Broadcast.Button("Mudar câmera", () => { _sim.CycleCameraView(); Hide(); }), halo);
        var performance = new OptionButton { Name = "Performance", FocusMode = FocusModeEnum.None };
        foreach (string tier in new[] { "PC Ultra", "Mobile • 60 FPS", "Entrada • 30 FPS", "Ultraleve • 30 FPS" })
            performance.AddItem(tier);
        performance.Selected = (int)_sim.FrameGovernor.CurrentTier;
        performance.ItemSelected += i => _sim.ApplyHardwareTier((HardwareBudgetTier)i);
        performance.AddThemeFontSizeOverride("font_size", 23);
        Pair(body, performance, Broadcast.Button("Fantasma, mods e pacotes", () => { Hide(); _hud.ToggleGhostModsStorageModal(); }));
        body.AddChild(Broadcast.Button("Voltar", Back));
        Replace(Page.Options, body, 990);
    }

    private static HSlider Slider(VBoxContainer body, string label, float min, float max, float initial, float step)
    {
        var slider = new HSlider
        {
            FocusMode = FocusModeEnum.None, MinValue = min, MaxValue = max, Step = step,
            Value = initial, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 48)
        };
        var value = Broadcast.Text("", 24, Broadcast.White, true);
        value.CustomMinimumSize = new Vector2(380, 0);
        void Update(double v) => value.Text = $"{label}    {v.ToString("F2", CultureInfo.GetCultureInfo("pt-BR"))}";
        Update(slider.Value);
        slider.ValueChanged += Update;
        var row = Broadcast.HBox();
        row.AddChild(value);
        row.AddChild(slider);
        body.AddChild(row);
        return slider;
    }

    private void PitOrder()
    {
        var body = Header("Ordem de pit stop");
        ref readonly var era = ref _sim.PlayerEra;
        ref readonly var car = ref _sim.PlayerVehicle;
        var order = car.PitStop;
        bool pending = order.Requested || order.Phase != PitStopPhase.None;
        float currentWing = car.Setup.FrontWingScale;
        bool canRefuel = HistoricalSeasonRepository.IsRefuelingAllowedForSeason(era);
        body.AddChild(Broadcast.Text($"Pneu atual    {RaceHud.CompoundName(car.Setup.Compound)}      /      {era.TireSupplier}      /      {car.Powertrain.FuelRemainingKg:F1} kg",
            21, Broadcast.Muted));
        if (pending)
        {
            body.AddChild(Broadcast.Text($"{RaceHud.PhaseName(order)}    •    {RaceHud.CompoundName(order.Order.NextCompound)}",
                24, Broadcast.Green, true));
            body.AddChild(Broadcast.Button("Continuar", Hide, true));
            body.AddChild(Broadcast.Button("Voltar", Back));
            Replace(Page.Pit, body, 900);
            return;
        }

        var compound = new OptionButton
        {
            Name = "NextCompound", FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 62)
        };
        compound.AddThemeFontSizeOverride("font_size", 23);
        foreach (var candidate in _sim.PitChoices)
        {
            if (!era.AllowsCompound(candidate)) continue;
            compound.AddItem(RaceHud.CompoundName(candidate), (int)candidate);
            if (candidate == car.Setup.Compound) compound.Selected = compound.ItemCount - 1;
        }
        Pair(body, Broadcast.Text("Próximo composto", 24, Broadcast.White, true), compound);
        CheckButton? repair = null;
        HSlider? angle = null;
        if (era.YearStart >= 1968 && !era.FrontWheelDrive)
        {
            repair = new CheckButton { Text = "Reparar asa dianteira", FocusMode = FocusModeEnum.None,
                ButtonPressed = car.Damage.FrontWingDetached, CustomMinimumSize = new Vector2(0, 54) };
            repair.AddThemeFontSizeOverride("font_size", 23);
            body.AddChild(repair);
            // TryBuildValidatedPitStopOrder allows a maximum adjustment of ±0.35 per service.
            angle = Slider(body, "Escala da asa dianteira", MathF.Max(0.70f, currentWing - 0.35f),
                MathF.Min(1.35f, currentWing + 0.35f), currentWing, 0.01f);
        }
        HSlider? target = canRefuel
            ? Slider(body, "Combustível final (kg)", 0, era.MaxFuelTankKg, car.Powertrain.FuelRemainingKg, 0.5f)
            : null;
        var feedback = Broadcast.Text(RaceHud.PitEntry(_sim), 20, Broadcast.Muted);
        feedback.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(feedback);
        var send = Broadcast.Button("Confirmar ordem", () =>
        {
            var next = (TireCompoundType)compound.GetSelectedId();
            if (!_sim.TryOrderPit(next, repair?.ButtonPressed ?? false, (float)(angle?.Value ?? currentWing),
                    (float)(target?.Value ?? 0), out string reason))
            {
                feedback.Modulate = Broadcast.Red;
                feedback.Text = reason;
                return;
            }
            Hide();
            _hud.ShowToast($"Ordem confirmada   •   {RaceHud.CompoundName(next)}");
        }, true);
        send.Disabled = compound.ItemCount == 0 || car.IsRetiredDnf;
        Pair(body, Broadcast.Button("Voltar", Back), send);
        Replace(Page.Pit, body, 970);
    }
}
