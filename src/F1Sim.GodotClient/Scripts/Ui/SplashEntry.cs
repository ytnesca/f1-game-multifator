using System;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class SplashEntry : Control
{
    private bool _ready;
    private Label _status = null!;
    private Label _prompt = null!;

    public override void _Ready()
    {
        GetWindow().Theme = GD.Load<Theme>("res://ui/themes/Broadcast.tres");
        TranslationServer.SetLocale("pt_BR");
        if (ScreenRouter.HasArg("--smoke-test") || ScreenRouter.HasArg("--visual-test"))
        {
            Callable.From(() => ScreenRouter.Change(this, ScreenRouter.SimulationPath)).CallDeferred();
            return;
        }
        var area = Broadcast.Mount(this);
        BroadcastHero.Install(this, true);
        var column = Broadcast.VBox(12);
        area.AddChild(column);
        column.AddChild(new Wordmark { Pixels = 126 });
        column.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        _prompt = Broadcast.Text("Verificando dados locais…", 34, Broadcast.White, true);
        _prompt.HorizontalAlignment = HorizontalAlignment.Center;
        _prompt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_prompt);
        _status = Broadcast.Text("", 20, Broadcast.Muted, true);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_status);
        CheckData();
        Callable.From(() => GetTree().Root.AddChild(new PackageProgress())).CallDeferred();
        if (ScreenRouter.HasArg("--ui-test"))
            Callable.From(() => GetTree().Root.AddChild(new UiFlowCheck())).CallDeferred();
    }

    private void CheckData()
    {
        try
        {
            var db = GameAppState.Current.Repository;
            var season = db.GetSeason(2026);
            var rounds = db.GetCalendar(2026).Rounds;
            if (season.Constructors.Count == 0 || rounds.Count == 0) throw new InvalidOperationException("Calendário incompleto");
            db.ResolveTrackDefinitionPath(rounds[0].CircuitId);
            db.GetCircuitClimate(rounds[0].CircuitId);
            _status.Text = "DADOS LOCAIS VERIFICADOS";
            _status.AddThemeColorOverride("font_color", Broadcast.Green);
            _prompt.Text = "Toque ou pressione qualquer tecla para iniciar";
            _ready = true;
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            _status.Text = "Toque ou pressione uma tecla para tentar novamente";
            _prompt.Text = "Não foi possível abrir os dados locais";
        }
    }

    public override void _Input(InputEvent ev)
    {
        if (ev is not (InputEventKey { Pressed: true, Echo: false } or InputEventJoypadButton { Pressed: true }
            or InputEventScreenTouch { Pressed: true } or InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })) return;
        GetViewport().SetInputAsHandled();
        if (_ready) ScreenRouter.Go(this, "MainMenu");
        else CheckData();
    }
}
