using System;
using System.Linq;
using F1Sim.Core;
using F1Sim.EconomySocial;
using F1Sim.ModularDownload;
using F1Sim.StorePremium;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class SessionStepWizard : StudioPage
{
    private static readonly string[] Stages = ["Sessão", "Clima", "Regulamento", "Resumo"];
    private static readonly string[] Modes = ["Corrida rápida", "Grand Prix", "Campeonato", "Time Trial"];
    private static readonly string[] Conditions = ["Seco", "Garoa", "Chuva"];
    private static readonly string[] Levels = ["Fácil", "Médio", "Difícil"];
    private static readonly string[] Damage = ["Desligados", "Reduzidos", "Simulação"];
    private ModularSessionStepWizard _wizard = null!;
    private Button _next = null!;
    private ProgressBar _progress = null!;
    private int _step;
    private double _poll;
    private CalendarRoundDto Round => App.Repository.GetCalendar(App.Year).Rounds[App.RoundIndex];
    private HistoricalConstructorDto Team => App.Repository.GetSeason(App.Year).Constructors[App.TeamIndex];
    private bool DryOnly => Round.RainDisabled || Round.CircuitId is "losail" or "yas_marina"
        || App.Repository.GetCircuitClimate(Round.CircuitId).RainDisabled;
    protected override string Title => "Preparar sessão";

    protected override void Back()
    {
        if (_step == 0) base.Back();
        else { _step--; Rebuild(); }
    }

    protected override void Build()
    {
        _wizard ??= new ModularSessionStepWizard(App.Downloads, App.Repository);
        var steps = Broadcast.HBox(12);
        Body.AddChild(steps);
        for (int i = 0; i < Stages.Length; i++)
        {
            var section = Broadcast.VBox(7);
            section.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            section.AddChild(Broadcast.Text($"0{i + 1}   /   {Stages[i].ToUpperInvariant()}", 19,
                _step == i ? Broadcast.White : Broadcast.Muted, true));
            section.AddChild(new ColorRect { CustomMinimumSize = new(0, 5),
                Color = i == _step ? Broadcast.Red : i < _step ? Broadcast.White : Broadcast.Line });
            steps.AddChild(section);
        }

        if (!App.CanDrive(App.VehicleId) || (App.VehicleId != "formula" && App.Mode != SessionGameMode.TimeTrial))
            UseConstructorCar();
        if (DryOnly) App.Weather = WeatherCondition.Dry;
        var layout = Broadcast.HBox(24);
        Body.AddChild(layout);
        var content = Card(layout, 1.18f);
        var circuit = Card(layout);
        switch (_step)
        {
            case 0: Content(content); break;
            case 1: Weather(content); break;
            case 2: Regulations(content); break;
            case 3: Summary(content); break;
        }

        var track = TrackDefinitionDto.LoadFromFile(App.Repository.ResolveTrackDefinitionPath(Round.CircuitId));
        circuit.AddChild(Txt($"{App.Year}    /    ETAPA {Round.Round:00}    /    {track.CountryPtBr.ToUpperInvariant()}", 18, Broadcast.Red, true));
        circuit.AddChild(Txt(Round.CircuitName, 30, Broadcast.White, true));
        var map = new CircuitPreview { CustomMinimumSize = new(0, 220), SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore };
        map.SetTrack(track);
        circuit.AddChild(map);
        circuit.AddChild(Txt($"{track.OfficialLengthMeters:0} m     /     {Round.Locality}     /     {Round.AltitudeMeters:0} m de altitude", 21, Broadcast.Muted));
        _progress = new ProgressBar { Name = "PackageProgress", MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new(0, 8) };
        _progress.AddThemeStyleboxOverride("background", Broadcast.Box(Broadcast.Line, 0, 4));
        _progress.AddThemeStyleboxOverride("fill", Broadcast.Box(Broadcast.Green, 0, 4));
        circuit.AddChild(_progress);
        string[] actions = ["Escolher clima", "Configurar regras", "Revisar sessão", "Ir para a pista"];
        _next = Btn(_step == 3 ? "WizardLaunch" : "WizardNext", actions[_step], Next, true);
        circuit.AddChild(_next);

        // Prepare once at selection time so package work overlaps the other three screens.
        if (_step == 0)
        {
            try
            {
                _wizard.Step1SelectHistoricalContent(App.Mode, App.Year, Round.CircuitId,
                    App.VehicleId == "formula" ? Team.ConstructorId : App.VehicleId);
            }
            catch (InvalidOperationException e)
            {
                _next.Disabled = true;
                Status.Text = e.Message;
                return;
            }
        }
        UpdateProgress();
    }

    private static void UseConstructorCar()
    {
        App.VehicleId = "formula";
        App.SelectedCompound = null;
    }

    private void Content(VBoxContainer box)
    {
        var top = Broadcast.HBox(20);
        box.AddChild(top);
        SessionFields.Choice(top, "Modo", "SessionMode", Modes, (int)App.Mode, i =>
        {
            App.Mode = (SessionGameMode)i;
            Rebuild();
        });
        SessionFields.Choice(top, "Temporada", "SessionYear", SessionFields.Years(),
            HistoricalSeasonRepository.LastSeasonYear - App.Year, i =>
        {
            App.Year = HistoricalSeasonRepository.LastSeasonYear - i;
            App.RoundIndex = App.TeamIndex = 0;
            App.SelectedCompound = null;
            ChangeTeam(0);
        });
        SessionFields.Choice(box, "Grande Prêmio", "SessionRound", SessionFields.Stops(App.Year), App.RoundIndex, i =>
        {
            App.RoundIndex = i;
            App.SelectedCompound = null;
            Rebuild();
        });
        var teams = App.Repository.GetSeason(App.Year).Constructors;
        var grid = Broadcast.HBox(20);
        box.AddChild(grid);
        SessionFields.Choice(grid, "Equipe", "SessionTeam",
            teams.Select(t => App.Mods.ResolveSeasonTeamOverlay(App.Year, t).DisplayConstructorName), App.TeamIndex, ChangeTeam);
        var drivers = Team.Drivers.DistinctBy(d => d.CarNumber).ToList();
        int chosen = drivers.FindIndex(d => d.FullName == App.DriverName && d.CarNumber == App.DriverNumber);
        if (chosen < 0 && !string.IsNullOrWhiteSpace(App.DriverName)
            && !teams.SelectMany(t => t.Drivers).Any(d => d.CarNumber == App.DriverNumber))
        {
            chosen = drivers.Count;
            drivers.Add(new HistoricalDriverEntryDto { FullName = App.DriverName, CarNumber = App.DriverNumber });
        }
        if (chosen < 0 && drivers.Count > 0) SelectDriver(drivers[0]);
        SessionFields.Choice(grid, "Piloto", "SessionDriver", drivers.Select(d => $"#{d.CarNumber}  {d.FullName}"),
            chosen, i => SelectDriver(drivers[i]));

        box.AddChild(Txt(CarName(), 25, Broadcast.White, true));
        box.AddChild(Txt(App.Mode == SessionGameMode.TimeTrial
            ? "Carros de coleção e Premium usam classificações separadas."
            : "Para dirigir veículos da coleção, selecione Time Trial.", 20, Broadcast.Muted));
        box.AddChild(Btn("SessionGarage", "Escolher carro, pneus e dutos", () =>
        {
            App.GarageReturn = "SessionStepWizard";
            Go("CarSelection");
        }));
    }

    private static void SelectDriver(HistoricalDriverEntryDto driver)
    {
        App.DriverName = driver.FullName;
        App.DriverNumber = driver.CarNumber;
    }

    private void ChangeTeam(int index)
    {
        App.TeamIndex = index;
        if (Team.Drivers.Count > 0) SelectDriver(Team.Drivers[0]);
        Rebuild();
    }

    private string CarName()
    {
        if (App.VehicleId == "formula")
        {
            var display = App.Mods.ResolveSeasonTeamOverlay(App.Year, Team);
            return $"{display.DisplayConstructorName}   /   {display.DisplayChassisCode}";
        }
        return CareerLifeAndEconomyHub.SalaryVehicleDealership.FirstOrDefault(c => c.VehicleId == App.VehicleId)?.DisplayName
            ?? TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog.FirstOrDefault(c => c.GiftCarId == App.VehicleId)?.DisplayName
            ?? EthicalPremiumStoreService.Catalog.FirstOrDefault(c => c.ItemId == App.VehicleId)?.DisplayNamePtBr
            ?? App.VehicleId;
    }

    private void Weather(VBoxContainer box)
    {
        var climate = App.Repository.GetCircuitClimate(Round.CircuitId);
        box.AddChild(Txt("Condições de pista", 35, Broadcast.White, true));
        box.AddChild(Txt($"{climate.AmbientC:F0} °C no ar     /     {climate.TrackDryC:F0} °C no asfalto seco", 25));
        box.AddChild(Txt(DryOnly ? "Este circuito só permite pista seca." :
            $"Probabilidade histórica de chuva no mês    {climate.GetRainProbabilityForMonth(Round.Month):0%}", 22, Broadcast.Muted));
        foreach (var weather in Enum.GetValues<WeatherCondition>())
        {
            if (DryOnly && weather != WeatherCondition.Dry) continue;
            box.AddChild(Btn(weather.ToString(), Conditions[(int)weather], () =>
            {
                App.Weather = weather;
                Rebuild();
            }, App.Weather == weather));
        }
    }

    private void Regulations(VBoxContainer box)
    {
        box.AddChild(Txt("Dificuldade", 25, Broadcast.White, true));
        var levels = Broadcast.HBox(10);
        box.AddChild(levels);
        string[] ids = ["Easy", "Medium", "Hard"];
        for (int i = 0; i < Levels.Length; i++)
        {
            string level = Levels[i];
            var button = Btn(ids[i], level, () => { App.Difficulty = level; Rebuild(); }, level == App.Difficulty);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            levels.AddChild(button);
        }
        box.AddChild(Txt("Danos", 25, Broadcast.White, true));
        var damage = Broadcast.HBox(10);
        box.AddChild(damage);
        foreach (var mode in new[] { DamageSimulationMode.Simulation, DamageSimulationMode.Reduced, DamageSimulationMode.Off })
        {
            var button = Btn($"Damage{mode}", Damage[(int)mode], () => { App.DamageMode = mode; Rebuild(); }, mode == App.DamageMode);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            damage.AddChild(button);
        }
        var label = Txt($"Voltas    /    {App.Laps}", 25, Broadcast.White, true);
        box.AddChild(label);
        var laps = new HSlider { Name = "SessionLaps", MinValue = 1, MaxValue = 78, Step = 1, Value = App.Laps,
            FocusMode = FocusModeEnum.None, CustomMinimumSize = new(0, 56) };
        laps.ValueChanged += v => { App.Laps = (int)v; label.Text = $"Voltas    /    {App.Laps}"; };
        box.AddChild(laps);
        box.AddChild(Txt("As assistências podem ser alteradas no menu de pausa.", 21, Broadcast.Muted));
    }

    private void Summary(VBoxContainer box)
    {
        box.AddChild(Txt(Modes[(int)_wizard.Mode], 35, Broadcast.White, true));
        void Detail(string name, string value)
        {
            var line = Broadcast.HBox(16);
            var label = Broadcast.Text(name, 21, Broadcast.Muted);
            label.CustomMinimumSize = new Vector2(164, 0);
            line.AddChild(label);
            var text = Txt(value, 24, Broadcast.White, true);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            line.AddChild(text);
            box.AddChild(line);
        }
        Detail("Piloto", $"#{App.DriverNumber}   {App.DriverName}");
        Detail("Veículo", CarName());
        Detail("Pneus", App.SelectedCompound.HasValue ? RaceHud.CompoundName(App.SelectedCompound.Value) : "Automático");
        Detail("Dutos", $"{App.DuctOpening:0%} de abertura");
        Detail("Clima", Conditions[(int)_wizard.SelectedWeather]);
        Detail("Dificuldade", _wizard.SelectedDifficulty);
        Detail("Voltas", _wizard.SelectedRaceLaps.ToString());
        Detail("Danos", Damage[(int)App.DamageMode]);
    }

    private bool _packagesReady;

    public override void _Process(double delta)
    {
        if (!App.Downloads.IsModularDownloadActive || _progress == null || _packagesReady || _step == 0 && _next.Disabled) return;
        _poll += delta;
        if (_poll < 0.15) return;
        _poll = 0;
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        _packagesReady = App.Downloads.ArePackagesReady(_wizard.RequiredPackageIds, out float progress);
        _progress.Value = progress;
        _progress.Visible = !_packagesReady;
        Status.Text = _packagesReady ? "Pronto   /   Temporada e circuito disponíveis" : $"Aguardando pacote   /   {progress:P0}";
        if (_step == 3) _next.Disabled = !_packagesReady;
    }

    private void Next()
    {
        if (_next.Disabled) return;
        switch (_step)
        {
            case 1:
                _wizard.Step2SelectWeather(DryOnly ? WeatherCondition.Dry : App.Weather);
                App.Weather = _wizard.SelectedWeather;
                break;
            case 2:
                _wizard.Step3SelectDifficultyAndRules(App.Difficulty, App.Laps);
                App.Laps = _wizard.SelectedRaceLaps;
                break;
            case 3:
                if (_wizard.EvaluateLaunchReadiness(out _) == WizardLaunchResolution.ImmediateSessionLaunch)
                    ScreenRouter.Race(this);
                else UpdateProgress();
                return;
        }
        _step++;
        Rebuild();
    }
}
