using System;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Shared controls and persisted values for the start and in-race menus.</summary>
public static class AssistPanel
{
    private const string FileName = "user://driving.cfg";
    private const string Section = "assists";

    private delegate void SetOption(ref DrivingAssists aids, int value);
    private sealed record Option(string Key, string Title, string[] Levels, Func<DrivingAssists, int> Get, SetOption Set);
    private static readonly string[] Toggle = ["Não", "Sim"];

    // Keys and level indices match existing driving.cfg files.
    private static readonly Option[] Options =
    [
        new("brake", "Assistência de frenagem", ["Desligada", "Baixa", "Média", "Alta"],
            a => (int)a.Braking, (ref DrivingAssists a, int v) => a.Braking = (BrakeHelp)v),
        new("auto_brake", "Frenagem automática", Toggle,
            a => a.AutomaticBraking ? 1 : 0, (ref DrivingAssists a, int v) => a.AutomaticBraking = v != 0),
        new("tc", "Controle de tração", ["Desligado", "Parcial", "Completo"],
            a => (int)a.Traction, (ref DrivingAssists a, int v) => a.Traction = (TractionAssistLevel)v),
        new("abs", "ABS", Toggle,
            a => a.Abs ? 1 : 0, (ref DrivingAssists a, int v) => a.Abs = v != 0),
        new("steer", "Assistência de direção", Toggle,
            a => a.Steering ? 1 : 0, (ref DrivingAssists a, int v) => a.Steering = v != 0),
        new("spin", "Recuperação de rodada", Toggle,
            a => a.SpinRecovery ? 1 : 0, (ref DrivingAssists a, int v) => a.SpinRecovery = v != 0),
        new("stability", "Controle de estabilidade", Toggle,
            a => a.Stability ? 1 : 0, (ref DrivingAssists a, int v) => a.Stability = v != 0),
        new("gear", "Câmbio", ["Manual", "Manual com sugestão", "Automático"],
            a => (int)a.Gearbox, (ref DrivingAssists a, int v) => a.Gearbox = (GearHelp)v),
        new("line", "Traçado ideal 3D", ["Desligado", "Curvas", "Completo"],
            a => (int)a.RacingLine, (ref DrivingAssists a, int v) => a.RacingLine = (LineHelp)v),
        new("pit", "Limitador de boxes", Toggle,
            a => a.PitLimiter ? 1 : 0, (ref DrivingAssists a, int v) => a.PitLimiter = v != 0),
        new("launch", "Largada assistida", Toggle,
            a => a.Launch ? 1 : 0, (ref DrivingAssists a, int v) => a.Launch = v != 0),
        new("ers", "ERS automático", Toggle,
            a => a.Ers ? 1 : 0, (ref DrivingAssists a, int v) => a.Ers = v != 0),
        new("drs", "DRS automático", Toggle,
            a => a.Drs ? 1 : 0, (ref DrivingAssists a, int v) => a.Drs = v != 0),
        new("xz", "Modo X/Z automático", Toggle,
            a => a.ModeXZ ? 1 : 0, (ref DrivingAssists a, int v) => a.ModeXZ = v != 0)
    ];

    public static DrivingAssists Load(DrivingAssists defaults)
    {
        using var file = new ConfigFile();
        if (file.Load(FileName) != Error.Ok) return defaults;
        foreach (var option in Options)
        {
            int level = file.GetValue(Section, option.Key, option.Get(defaults)).AsInt32();
            if ((uint)level < option.Levels.Length) option.Set(ref defaults, level);
        }
        return defaults;
    }

    private static bool Save(DrivingAssists aids)
    {
        using var file = new ConfigFile();
        file.Load(FileName);
        foreach (var option in Options)
            file.SetValue(Section, option.Key, option.Get(aids));
        return file.Save(FileName) == Error.Ok;
    }

    public static Control Create(Action? back) => Create(back, null);

    public static Control Create(Action? back, SimulationBootstrap? sim)
    {
        bool mobile = OS.GetName() is "Android" or "iOS" || OS.HasFeature("mobile");
        var aids = sim?.PlayerAids ?? Load(DrivingAssists.Defaults(mobile));
        var content = Broadcast.VBox(12);
        content.Name = "AssistPanel";
        content.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        if (back != null) content.AddChild(Broadcast.Text("Assistências de pilotagem", 32, Broadcast.White, true));

        var actions = Broadcast.HBox();
        content.AddChild(actions);
        var status = Broadcast.Text("", 18, Broadcast.Muted);
        var values = new Label[Options.Length];

        void Refresh(bool persist)
        {
            int active = 0;
            for (int i = 0; i < Options.Length; i++)
            {
                int level = Options[i].Get(aids);
                values[i].Text = Options[i].Levels[level];
                values[i].AddThemeColorOverride("font_color", level > 0 ? Broadcast.Green : Broadcast.Muted);
                if (level > 0) active++;
            }
            if (persist) sim?.SetDrivingAssists(aids);
            status.Text = persist && !Save(aids)
                ? "Não foi possível salvar as preferências."
                : $"{active} de {Options.Length} assistências ativas";
        }

        Button ActionButton(string id, string text, Action action)
        {
            var button = Broadcast.Button(text, action);
            button.Name = id;
            button.FocusMode = Control.FocusModeEnum.None;
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            button.CustomMinimumSize = new Vector2(0, 56);
            button.AddThemeFontSizeOverride("font_size", 21);
            return button;
        }

        actions.AddChild(ActionButton("EnableAll", "Ativar tudo", () => { aids = DrivingAssists.All; Refresh(true); }));
        actions.AddChild(ActionButton("DisableAll", "Desativar tudo", () => { aids = default; Refresh(true); }));

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            // Show all seven rows in the landscape layout. Narrow menus scroll one column.
            CustomMinimumSize = new Vector2(0, 444)
        };
        content.AddChild(scroll);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 8);
        scroll.AddChild(grid);
        grid.Resized += () => grid.Columns = grid.Size.X >= 860f ? 2 : 1;

        for (int i = 0; i < Options.Length; i++)
        {
            var option = Options[i];
            var button = ActionButton("Assist_" + option.Key, option.Title, () =>
            {
                option.Set(ref aids, (option.Get(aids) + 1) % option.Levels.Length);
                Refresh(true);
            });
            button.Alignment = HorizontalAlignment.Left;
            button.AddThemeFontSizeOverride("font_size", 19);
            var value = values[i] = Broadcast.Text("", 18, Broadcast.Muted, true);
            value.MouseFilter = Control.MouseFilterEnum.Ignore;
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.VerticalAlignment = VerticalAlignment.Center;
            button.AddChild(value);
            value.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            value.OffsetRight = -18;
            grid.AddChild(button);
        }

        var footer = Broadcast.HBox();
        content.AddChild(footer);
        status.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        footer.AddChild(status);
        if (back != null)
        {
            var close = ActionButton("Back", "Voltar", back);
            close.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            close.CustomMinimumSize = new Vector2(190, 56);
            footer.AddChild(close);
        }
        Refresh(false);
        return content;
    }
}
