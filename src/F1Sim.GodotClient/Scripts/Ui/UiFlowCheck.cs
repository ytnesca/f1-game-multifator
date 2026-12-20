using System;
using System.Linq;
using System.Threading.Tasks;
using F1Sim.Core;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Track;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Run the real scenes with -- --ui-test. Optional --capture saves PNGs on a rendering display.</summary>
internal partial class UiFlowCheck : Node
{
    private Node Scene => GetTree().CurrentScene;
    private Button[] Buttons => Scene.FindChildren("*", "Button", true, false).OfType<Button>()
        .Where(b => b.IsVisibleInTree()).ToArray();
    private int Choices => Buttons.Count(b => b.Name.ToString().StartsWith("Choice", StringComparison.Ordinal));

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private async Task Settle(string? shot = null)
    {
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(Buttons.All(b => b.FocusMode == Control.FocusModeEnum.None), $"Foco em {Scene.Name}");
        if (shot == null || !ScreenRouter.HasArg("--capture") || DisplayServer.GetName() == "headless") return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        Check(image.SavePng($"user://{shot}.png") == Error.Ok, $"Captura de {shot}");
    }

    private async Task Press(string label, string? shot = null)
    {
        var buttons = Buttons;
        var button = buttons.SingleOrDefault(b => b.Name == label)
            ?? buttons.SingleOrDefault(b => b.Text == label);
        if (button == null || button.Disabled)
            throw new InvalidOperationException($"Botão indisponível em {Scene.Name}: {label}");
        button.EmitSignal(BaseButton.SignalName.Pressed);
        await Settle(shot);
    }

    public override async void _Ready()
    {
        try
        {
            await Settle("01-abertura");
            GetWindow().PushInput(new InputEventKey { Keycode = Key.Enter, Pressed = true });
            await Settle("02-menu");
            Check(Scene is MainMenu && Buttons.Length == 6, "Menu principal");
            await Press("Credits", "02-creditos");
            var texts = Scene.FindChild("Modal", true, false).FindChildren("*", "Label", true, false)
                .OfType<Label>().Select(l => l.Text);
            Check(texts.SequenceEqual(new[] { "Créditos", OfficialCreditsMetadata.RolePtBr,
                OfficialCreditsMetadata.ProducerFullName }), "Créditos");
            await Press("Close");
            CheckModArchive();
            await CheckSettings();
            await CheckLobby();
            await CheckGallery();
            await CheckGarage();
            Check(RaceHud.Speed(-0.49f) == 0 && RaceHud.Speed(0.5f) == 1, "Arredondamento de velocidade");
            CheckCircuits(GameAppState.Current.Repository);
            await CheckRace(2026);
            await CheckRace(2004);
            await CheckRace(1950);
            await CheckCareer();
            await CheckStore();
            await CheckReserveSeason();
            await CheckCollectionTrial();
            await CheckMobileStorage();
            // Allow native resources from the many test scenes to drain before Mono shuts down.
            GetTree().UnloadCurrentScene();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print("[UI-TEST-OK] 16 telas, lobby 20/20, 77 temporadas, 78 circuitos, 3 HUDs, carreira, retomada e carteiras.");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"[UI-TEST-FAIL] {error}");
            GetTree().Quit(1);
        }
    }

    private static void CheckCircuits(HistoricalSeasonRepository db)
    {
        var circuits = Enumerable.Range(1950, 77).SelectMany(y => db.GetCalendar(y).Rounds)
            .Select(r => r.CircuitId).Distinct().ToArray();
        Check(circuits.Length == 78, "Catálogo de pistas");
        foreach (string id in circuits)
        {
            var track = TrackDefinitionDto.LoadFromFile(db.ResolveTrackDefinitionPath(id));
            Check(track.OfficialLengthMeters > 0 && db.GetCircuitClimate(id) != null, id);
        }
        GD.Print($"[UI] {circuits.Length} circuitos e climas OK");
    }

    private async Task CheckRace(int year)
    {
        bool modern = year == 2026;
        var app = GameAppState.Current;
        await Press("Play");
        await Press("Detailed");
        Check(Scene is SeasonSelection && Choices == 77, "Temporadas");
        await Press($"Choice{2026 - year}", modern ? "06-temporada" : null);
        await Press("Continue");
        var rounds = app.Repository.GetCalendar(year).Rounds;
        Check(Scene is TrackSelection && Choices == rounds.Count && app.Year == year, "Calendário");
        if (modern)
        {
            await Press("HeavyRain");
            Check(app.Weather == WeatherCondition.HeavyRain, "Chuva");
            foreach (string id in new[] { "losail", "yas_marina" })
            {
                int index = rounds.ToList().FindIndex(r => r.CircuitId == id);
                await Press($"Choice{index}", id == "yas_marina" ? "05-circuito" : null);
                Check(app.Weather == WeatherCondition.Dry && !Buttons.Any(b => b.Name == "HeavyRain"), id);
            }
        }
        await Press("Continue");
        var teams = app.Repository.GetSeason(year).Constructors;
        Check(Scene is TeamSelection && Choices == teams.Count, "Construtores");
        if (modern)
        {
            Check(teams.Count == 11 && teams.Any(t => t.ConstructorName.Contains("Audi")), "Audi e grid 2026");
            await Press($"Choice{teams.ToList().FindIndex(t => t.ConstructorName.Contains("Cadillac"))}", "07-equipe");
        }
        await Press("Continue", modern ? "08-piloto" : null);
        var drivers = teams[app.TeamIndex].Drivers;
        Check(Scene is DriverSelection && Choices == drivers.Select(d => d.CarNumber).Distinct().Count() + 1,
            "Pilotos e perfil");
        await Press($"Choice{Choices - 1}");
        var name = (LineEdit)Scene.FindChild("PlayerName", true, false);
        name.EmitSignal(LineEdit.SignalName.TextChanged, "   ");
        Check(Buttons.Single(b => b.Name == "Continue").Disabled, "Bloqueio de perfil em branco");
        await Press("Choice0");
        await Press("Continue", modern ? "15-sessao" : null);
        Check(Scene is SessionStepWizard, "Seleção detalhada no assistente");
        await Press("WizardNext", modern ? "15-clima" : null);
        if (modern)
            Check(!Buttons.Any(b => b.Name == "LightDrizzle" || b.Name == "HeavyRain"),
                "Resumo climático em Yas Marina");
        await Press("WizardNext");
        await Press("DamageReduced");
        await Press("Hard", modern ? "15-regras" : null);
        Field<HSlider>("SessionLaps").Value = 5;
        await Press("WizardNext", modern ? "15-resumo" : null);
        Check(app.Laps == 5 && app.Difficulty == "Difícil" && app.DamageMode == DamageSimulationMode.Reduced,
            "Regras da sessão");
        await AwaitPackages();
        await Press("WizardLaunch", $"04-hud-{year}");
        var sim = (SimulationBootstrap)Scene;
        Check(sim.PlayerVehicle.DamageMode == DamageSimulationMode.Reduced, "Danos reduzidos na pista");
        Check(sim.PlayerEra.YearStart == year && sim.PlayerDriverName == drivers[0].FullName
            && sim.PlayerDriverNumber == drivers[0].CarNumber && sim.SelectedTeam == app.TeamIndex + 1
            && sim.WeatherLut.Condition == app.Weather, $"Grid de {year}");
        if (modern)
        {
            await Press("Pausa", "03-pausa");
            await Press("Opções");
            float lapTime = sim.PlayerVehicle.CurrentLapTimeSec;
            var tier = (OptionButton)Scene.FindChild("Performance", true, false);
            tier.EmitSignal(OptionButton.SignalName.ItemSelected, 1L);
            await Settle();
            Check(sim.PlayerVehicle.CurrentLapTimeSec == lapTime, "Pausa ao trocar perfil gráfico");
            await Press("Assistências de pilotagem", "03-assistencias");
            Check(Scene.FindChild("Assist_abs", true, false) is Button, "Assistências");
            await Press("Voltar");
            await Press("Voltar");
            await Press("Telemetria", "04-telemetria");
        }
        await Press("Boxes", year == 2004 ? "03-boxes" : null);
        Check(Scene.FindChild("NextCompound", true, false) is OptionButton { ItemCount: > 0 }, "Compostos");
        bool fuel = Scene.FindChildren("*", "Label", true, false).OfType<Label>()
            .Any(l => l.IsVisibleInTree() && l.Text.StartsWith("Combustível final", StringComparison.Ordinal));
        Check(fuel == (year == 2004), $"Reabastecimento de {year}");
        var choice = (OptionButton)Scene.FindChild("NextCompound", true, false);
        choice.Selected = choice.ItemCount - 1;
        int selected = choice.GetSelectedId();
        await Press("Confirmar ordem");
        Check((int)sim.PlayerVehicle.PitStop.Order.NextCompound == selected, "Composto solicitado");
        Check(sim.PlayerVehicle.PitStop.Requested, $"Ordem de pit stop de {year}");
        await Press("Pausa");
        await Press("Reiniciar");
        Check(!sim.PlayerVehicle.PitStop.Requested, "Reinício");
        await Press("Pausa");
        await Press("Sair para o menu");
        Check(Scene is MainMenu && !app.Racing, "Saída da corrida");
        GD.Print($"[UI] {year} OK");
    }
}
