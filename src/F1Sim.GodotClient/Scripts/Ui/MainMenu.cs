using System;
using F1Sim.Core;
using F1Sim.NetworkReady;
using F1Sim.StorePremium;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Streaming;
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
            ("Play", "Jogar", () => ScreenRouter.Go(this, "SeasonSelection")),
            ("Multiplayer", "Multiplayer", Lobby),
            ("Options", "Opções", Options),
            ("Trophies", "Troféus e premiações", Trophies),
            ("Store", "Loja", Store),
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

    private void Options()
    {
        var box = Dialog("Opções");
        box.AddChild(Broadcast.Button("Assistências de pilotagem",
            () => OpenModal(1150).AddChild(AssistPanel.Create(Options)), true));
        var full = Broadcast.Button("");
        void UpdateWindowLabel() => full.Text = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen
            ? "Usar modo janela" : "Usar tela cheia";
        if (!OS.HasFeature("mobile"))
        {
            UpdateWindowLabel();
            full.Pressed += () =>
            {
                DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen
                    ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                UpdateWindowLabel();
            };
            box.AddChild(full);
        }
        else full.Free();
        Back(box);
    }

    private void Lobby()
    {
        var lobby = GameAppState.Current.Lobby;
        var box = Dialog("Multiplayer");
        box.AddChild(Broadcast.Text($"Sala local   /   {lobby.SeasonYear}   /   {lobby.CircuitId.ToUpperInvariant()}", 26, Broadcast.Red, true));
        var status = Broadcast.Text($"{lobby.ConnectedPlayers.Count} de {SessionLobbyService.MaxSimultaneousPlayers} pilotos na sala");
        box.AddChild(status);
        box.AddChild(Broadcast.Text("Modo local de preparação. Servidor online desconectado.", 22, Broadcast.Muted));
        if (lobby.ConnectedPlayers.Count == 0)
        {
            var join = Broadcast.Button("Entrar na sala local", primary: true);
            join.Pressed += () =>
            {
                var state = GameAppState.Current;
                if (lobby.TryAdmitPlayer("local", state.DriverName, OS.HasFeature("mobile"), "formula",
                    VehicleOrigin.Unknown, true, out var reason))
                {
                    join.Disabled = true;
                    status.Text = $"1 de {SessionLobbyService.MaxSimultaneousPlayers} pilotos na sala";
                    join.Text = state.DriverName;
                }
                else status.Text = reason;
            };
            box.AddChild(join);
        }
        Back(box);
    }

    private static VBoxContainer List(VBoxContainer parent)
    {
        var scroll = new ScrollContainer { CustomMinimumSize = new(0, 390), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        parent.AddChild(scroll);
        var items = Broadcast.VBox(22);
        items.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(items);
        return items;
    }

    private void Trophies()
    {
        var service = GameAppState.Current.Trophies;
        var box = Dialog("Troféus e premiações", 1010);
        box.AddChild(Broadcast.Text($"{service.EarnedTrophies.Count} troféus   /   {service.GiftedF1Collection.Count} carros conquistados", 25, Broadcast.Muted));
        var items = List(box);
        foreach (var car in TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog)
        {
            var detail = Broadcast.VBox(3);
            detail.AddChild(Broadcast.Text(car.DisplayName, 24, Broadcast.White, true));
            detail.AddChild(Broadcast.Text($"{car.CanonicalTeamName}   •   Por mérito a partir de {car.MinAwardSeason}", 21, Broadcast.Muted));
            items.AddChild(detail);
        }
        Back(box);
    }

    private void Store()
    {
        var box = Dialog("Loja", 1100);
        var premium = new Color("F1C40F");
        box.AddChild(Broadcast.Text($"Créditos Premium   •   PM {GameAppState.Current.Store.Vault.Balance}", 26, premium, true));
        box.AddChild(Broadcast.Text("Catálogo para consulta. Compras indisponíveis nesta versão.", 22, Broadcast.Muted));
        var items = List(box);
        foreach (var item in EthicalPremiumStoreService.Catalog)
        {
            var detail = Broadcast.VBox(2);
            detail.AddChild(Broadcast.Text(item.DisplayNamePtBr, 24, Broadcast.White, true));
            detail.AddChild(Broadcast.Text($"PM {item.PricePremiumCurrency}    •    {item.UiComplianceBadgePtBr}", 21, premium));
            items.AddChild(detail);
        }
        Back(box);
    }
}
