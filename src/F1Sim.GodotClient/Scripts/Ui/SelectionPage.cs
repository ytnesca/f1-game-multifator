using System;
using System.Collections.Generic;
using System.Globalization;
using F1Sim.Core;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Shared layout and navigation for the four steps of a quick race.</summary>
public abstract partial class SelectionPage : Control
{
    protected static GameAppState App => GameAppState.Current;
    protected static HistoricalSeasonRepository Repository => App.Repository;
    protected static HistoricalSeasonDto Season => Repository.GetSeason(App.Year);
    protected static HistoricalConstructorDto Team => Season.Constructors[App.TeamIndex];
    protected static CalendarRoundDto Round => Repository.GetCalendar(App.Year).Rounds[App.RoundIndex];
    protected static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    protected abstract int Step { get; }
    protected abstract string Heading { get; }
    protected abstract int Populate();
    protected abstract void ShowChoice(int index);
    protected virtual void Continue() => ScreenRouter.Go(this, Scenes[Step + 1]);
    protected VBoxContainer Info { get; private set; } = null!;
    protected Button Next { get; private set; } = null!;

    private static readonly string[] Steps = ["Temporada", "Circuito", "Equipe", "Piloto"];
    private static readonly string[] Scenes = ["SeasonSelection", "TrackSelection", "TeamSelection", "DriverSelection"];
    private readonly List<Button> _options = new();
    private readonly List<Color> _accents = new();
    private readonly VBoxContainer _rows = Broadcast.VBox(6);
    private readonly ScrollContainer _scroll = Scroller();
    private readonly ScrollContainer _details = Scroller();
    private readonly Label _counter = Broadcast.Text("", 21, Broadcast.Muted, true);
    private int _selected = -1;

    public override void _Ready()
    {
        var root = Broadcast.VBox(20);
        Broadcast.Mount(this).AddChild(root);

        var steps = Broadcast.HBox(10);
        root.AddChild(steps);
        for (int i = 0; i < Steps.Length; i++)
        {
            var column = Broadcast.VBox(8);
            column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            steps.AddChild(column);
            column.AddChild(Broadcast.Text($"0{i + 1}   /   {Steps[i].ToUpper(PtBr)}", 18,
                i == Step ? Broadcast.White : Broadcast.Muted, true));
            column.AddChild(new ColorRect
            {
                Color = i == Step ? Broadcast.Red : i < Step ? Broadcast.White : Broadcast.Line,
                CustomMinimumSize = new Vector2(0, 4)
            });
        }

        var title = Broadcast.HBox();
        root.AddChild(title);
        var heading = Broadcast.Text(Heading, 48, Broadcast.White, true);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        title.AddChild(heading);
        title.AddChild(_counter);

        var body = Broadcast.HBox(28);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        root.AddChild(body);
        _scroll.SizeFlagsStretchRatio = 0.42f;
        body.AddChild(_scroll);
        _rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll.AddChild(_rows);

        var panel = Broadcast.Panel(30);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        panel.SizeFlagsStretchRatio = 0.58f;
        body.AddChild(panel);
        panel.AddChild(_details);
        Info = Broadcast.VBox(14);
        Info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _details.AddChild(Info);

        var footer = Broadcast.HBox(20);
        root.AddChild(footer);
        var back = Broadcast.Button("Voltar", Back);
        back.Name = "Back";
        back.CustomMinimumSize = new Vector2(218, 68);
        footer.AddChild(back);
        footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        string[] labels = ["Escolher circuito", "Escolher equipe", "Escolher piloto", "Configurar sessão"];
        Next = Broadcast.Button(labels[Step], Continue, true);
        Next.Name = "Continue";
        Next.CustomMinimumSize = new Vector2(360, 68);
        footer.AddChild(Next);

        int initial = Populate();
        Select(initial);
        // Wait for the list's first layout pass before scrolling to a restored selection.
        Callable.From(ScrollToChoice).CallDeferred();
    }

    private static ScrollContainer Scroller() => new()
    {
        HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        SizeFlagsHorizontal = SizeFlags.ExpandFill,
        SizeFlagsVertical = SizeFlags.ExpandFill
    };

    protected void AddOption(string badge, string text, string value = "", Color? accent = null)
    {
        int index = _options.Count;
        var button = Broadcast.Button("", () => Select(index));
        button.Name = $"Choice{index}";
        button.CustomMinimumSize = new Vector2(0, 73);
        _rows.AddChild(button);
        _options.Add(button);
        _accents.Add(accent ?? Broadcast.Red);

        var line = Broadcast.HBox(15);
        line.MouseFilter = MouseFilterEnum.Ignore;
        button.AddChild(line);
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        line.OffsetLeft = 22;
        line.OffsetRight = -20;
        var number = Broadcast.Text(badge, 20, Broadcast.Muted, true);
        number.CustomMinimumSize = new Vector2(65, 0);
        line.AddChild(number);
        var name = Broadcast.Text(text, 25, Broadcast.White, true);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        line.AddChild(name);
        if (value.Length > 0) line.AddChild(Broadcast.Text(value, 20, Broadcast.Muted));
        foreach (Control child in line.GetChildren()) child.MouseFilter = MouseFilterEnum.Ignore;
        StyleRow(index, false);
    }

    private void StyleRow(int index, bool active)
    {
        var button = _options[index];
        var normal = new StyleBoxFlat
        {
            BgColor = active ? new Color("2b374e") : new Color("121a29"),
            BorderColor = active ? Broadcast.Red : _accents[index],
            BorderWidthLeft = active ? 8 : Step == 2 ? 4 : 0
        };
        normal.SetCornerRadiusAll(5);
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = active ? new Color("35445e") : new Color("202b40");
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("pressed", hover);
    }

    private void Select(int index)
    {
        if (index == _selected || index < 0 || index >= _options.Count) return;
        if (_selected >= 0) StyleRow(_selected, false);
        _selected = index;
        StyleRow(index, true);
        _counter.Text = $"{index + 1:00}  /  {_options.Count:00}";
        foreach (Node node in Info.GetChildren())
        {
            Info.RemoveChild(node);
            node.QueueFree();
        }
        _details.ScrollVertical = 0;
        Next.Disabled = false;
        ShowChoice(index);
        ScrollToChoice();
    }

    private void ScrollToChoice()
    {
        if (_selected >= 0) _scroll.EnsureControlVisible(_options[_selected]);
    }

    private void Back() => ScreenRouter.Go(this, Step == 0 ? "MainMenu" : Scenes[Step - 1]);

    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest && IsInsideTree()) Back();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true } key) return;
        var viewport = GetViewport();
        switch (key.Keycode)
        {
            case Key.Up: Select(_selected - 1); break;
            case Key.Down: Select(_selected + 1); break;
            case Key.Pageup: Select(Math.Max(0, _selected - 7)); break;
            case Key.Pagedown: Select(Math.Min(_options.Count - 1, _selected + 7)); break;
            case Key.Escape when !key.Echo: Back(); break;
            case Key.Enter or Key.KpEnter when !key.Echo && !Next.Disabled: Continue(); break;
            default: return;
        }
        viewport.SetInputAsHandled();
    }

    protected static Label Wrap(string text, int size = 23, Color? color = null, bool bold = false)
    {
        var label = Broadcast.Text(text, size, color ?? Broadcast.White, bold);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    protected void Kicker(string text) => Info.AddChild(Wrap(text.ToUpper(PtBr), 18, Broadcast.Muted, true));

    protected void Rule() => Info.AddChild(new ColorRect { Color = Broadcast.Line, CustomMinimumSize = new Vector2(0, 2) });

    protected void Metrics(params (string label, string value)[] metrics)
    {
        var row = Broadcast.HBox(20);
        foreach (var (label, value) in metrics)
        {
            var cell = Broadcast.VBox(5);
            cell.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cell.AddChild(Wrap(label.ToUpper(PtBr), 17, Broadcast.Muted, true));
            cell.AddChild(Wrap(value, 26, Broadcast.White, true));
            row.AddChild(cell);
        }
        Info.AddChild(row);
    }
}
