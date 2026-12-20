using System;
using F1Sim.Core;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class MainMenu : Control
{
    private readonly Button[] _buttons = new Button[6];
    private Control? _modal;
    private int _selected;

    public override void _Ready()
    {
        var area = Broadcast.Mount(this);
        BroadcastHero.Install(this, false);
        var row = Broadcast.HBox();
        area.AddChild(row);
        var menu = Broadcast.VBox(10);
        menu.CustomMinimumSize = new Vector2(468, 0);
        menu.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(menu);
        menu.AddChild(new Wordmark { Pixels = 88 });
        menu.AddChild(new Control { CustomMinimumSize = new(0, 26) });
        (string Id, string Label, Action Open)[] entries =
        [
            ("Play", "Jogar", Play),
            ("Multiplayer", "Multiplayer", () => ScreenRouter.Go(this, "MultiplayerLobby")),
            ("Options", "Opções", () => ScreenRouter.Go(this, "SettingsAndPackages")),
            ("Trophies", "Troféus e premiações", () => ScreenRouter.Go(this, "TrophyAndVehicleCollection")),
            ("Store", "Loja", () => ScreenRouter.Go(this, "PremiumStore")),
            ("Credits", "Créditos", Credits)
        ];
        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            int index = i;
            var button = Broadcast.Button(entry.Label, entry.Open);
            _buttons[i] = button;
            button.Name = entry.Id;
            button.Alignment = HorizontalAlignment.Left;
            button.AddThemeFontSizeOverride("font_size", 29);
            button.CustomMinimumSize = new Vector2(0, 79);
            button.MouseEntered += () => Select(index);
            button.AddChild(new MenuIcon { Index = index });
            menu.AddChild(button);
        }
        Select(0);
        var stats = Broadcast.HBox(30);
        stats.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        stats.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        stats.Alignment = BoxContainer.AlignmentMode.End;
        row.AddChild(stats);
        foreach (var (value, label) in new[] { ("77", "TEMPORADAS"), ("78", "CIRCUITOS") })
        {
            var group = Broadcast.HBox(12);
            group.AddChild(Broadcast.Text(value, 34, Broadcast.White, true));
            group.AddChild(Broadcast.Text(label, 18, Broadcast.Muted, true));
            stats.AddChild(group);
        }
    }

    private void Select(int index)
    {
        if (_modal != null) return;
        _selected = index;
        for (int i = 0; i < _buttons.Length; i++)
        {
            var button = _buttons[i];
            bool active = i == index;
            var style = Broadcast.Box(active ? new Color("DF1432") : new Color("141F31F0"),
                0, 6, active ? null : Broadcast.Line);
            style.ContentMarginLeft = 78;
            style.ContentMarginRight = 40;
            button.AddThemeStyleboxOverride("normal", style);
            button.AddThemeStyleboxOverride("hover", style);
            button.AddThemeStyleboxOverride("pressed", style);
            button.AddThemeColorOverride("font_color", active ? Broadcast.White : new Color("DCE4F3"));
        }
    }

    public override void _UnhandledInput(InputEvent ev)
    {
        if (_modal != null)
        {
            if (!ev.IsActionPressed("ui_cancel")) return;
            CloseModal();
        }
        else if (ev.IsActionPressed("ui_up")) Select((_selected + 5) % 6);
        else if (ev.IsActionPressed("ui_down")) Select((_selected + 1) % 6);
        else if (ev.IsActionPressed("ui_accept"))
        {
            GetViewport().SetInputAsHandled();
            _buttons[_selected].EmitSignal(BaseButton.SignalName.Pressed);
            return;
        }
        else return;
        GetViewport().SetInputAsHandled();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest && _modal != null) CloseModal();
    }

    private void CloseModal()
    {
        _modal?.QueueFree();
        _modal = null;
    }

    private PanelContainer OpenModal(int width)
    {
        CloseModal();
        var shade = new ColorRect { Name = "Modal", Color = new Color("030710EA") };
        AddChild(shade);
        _modal = shade;
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var margins = new MarginContainer();
        shade.AddChild(margins);
        margins.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Broadcast.ApplySafeArea(margins, 26, 22);
        var center = new CenterContainer();
        margins.AddChild(center);
        var card = Broadcast.Panel(42);
        card.CustomMinimumSize = new(width, 0);
        center.AddChild(card);
        return card;
    }

    private VBoxContainer Dialog(string title, int width = 850)
    {
        var column = Broadcast.VBox(22);
        OpenModal(width).AddChild(column);
        column.AddChild(Broadcast.Text(title, 42, Broadcast.White, true));
        return column;
    }

    private void Back(VBoxContainer parent)
    {
        var button = Broadcast.Button("Voltar", CloseModal);
        button.Name = "Close";
        parent.AddChild(button);
    }

    private void Credits()
    {
        var box = Dialog("Créditos", 1010);
        box.AddChild(Broadcast.Text(OfficialCreditsMetadata.RolePtBr, 24, Broadcast.Red, true));
        box.AddChild(Broadcast.Text(OfficialCreditsMetadata.ProducerFullName, 31, Broadcast.White, true));
        Back(box);
    }

    private void Play()
    {
        var app = GameAppState.Current;
        var box = Dialog("Jogar", 920);
        void Route(string id, string label, string destination, bool primary = false)
        {
            var button = Broadcast.Button(label, () =>
            {
                app.ResetSelection();
                ScreenRouter.Go(this, destination);
            }, primary);
            button.Name = id;
            box.AddChild(button);
        }
        Route("Wizard", "Preparar sessão", "SessionStepWizard", true);
        Route("Detailed", "Explorar temporadas, circuitos, equipes e pilotos", "SeasonSelection");
        Route("Career", app.Career == null ? "Iniciar carreira" : $"Continuar carreira    /    {app.Profile.FullName}",
            app.Career == null ? "CharacterCreationDobFirst" : "CareerHub");
        if (app.Career != null) Route("NewCareer", "Criar outro piloto", "CharacterCreationDobFirst");
        Back(box);
    }
}
