using System;
using System.Collections.Generic;
using System.Linq;
using F1Sim.Core;
using F1Sim.NetworkReady;
using F1Sim.StorePremium;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Streaming;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Local roster editor. The host service makes the final admission decision.</summary>
public partial class MultiplayerLobby : StudioPage
{
    private sealed record Entry(string Id, string Display, VehicleOrigin Origin, TireSupplierType Supplier)
    {
        public bool Official => Origin == VehicleOrigin.Unknown;
        public OnlineLobbyVehicleClass Grid => Official
            ? OnlineLobbyVehicleClass.HistoricalOrModernF1Grid : OnlineLobbyVehicleClass.CareerCollectionVehicles;
    }

    private const int Capacity = SessionLobbyService.MaxSimultaneousPlayers;
    private readonly List<Entry> _cars = new();
    private int _selected;
    private LineEdit _name = null!;
    private Button _join = null!;
    private Label _notice = null!;
    private string _draftName = "";
    public SessionLobbyService ActiveLobby => App.Lobby;
    protected override string Title => "Sala multiplayer";
    private int Count => ActiveLobby.ConnectedPlayers.Count;

    protected override void Build()
    {
        _cars.Clear();
        foreach (var team in App.Repository.GetSeason(App.Year).Constructors)
        {
            var overlay = App.Mods.ResolveSeasonTeamOverlay(App.Year, team);
            _cars.Add(new Entry(team.ConstructorId, overlay.DisplayConstructorName,
                VehicleOrigin.Unknown, HistoricalSeasonRepository.ParseTireSupplier(team.TireSupplier)));
        }
        if (App.Career != null)
        {
            foreach (var car in App.Career.LifeAndEconomy.OwnedSalaryVehicles.Values)
                _cars.Add(new Entry(car.VehicleId, car.DisplayName, car.Origin, car.BuildPhysicsSpec().TireSupplier));
        }
        foreach (var car in EthicalPremiumStoreService.Catalog)
            if (car.Category == PremiumStoreCategory.ExclusiveTimeTrialVehicle)
                _cars.Add(new Entry(car.ItemId, car.DisplayNamePtBr + "  •  Premium", VehicleOrigin.PremiumCurrency, TireSupplierType.Generic));

        if (Count > 0 && ActiveLobby.VehicleClass == OnlineLobbyVehicleClass.CareerCollectionVehicles && _cars[_selected].Official)
        {
            int owned = _cars.FindIndex(car => car.Origin == VehicleOrigin.CareerMoney);
            if (owned >= 0) _selected = owned;
        }

        var layout = Broadcast.HBox(22);
        Body.AddChild(layout);
        var setup = Card(layout, 0.89f);
        setup.AddChild(Txt("INSCRIÇÃO LOCAL", 20, Broadcast.Red, true));
        var track = Broadcast.HBox(15);
        setup.AddChild(track);
        var year = SessionFields.Choice(track, "Temporada", "LobbyYear", SessionFields.Years(),
            HistoricalSeasonRepository.LastSeasonYear - App.Year, i =>
            {
                App.Year = HistoricalSeasonRepository.LastSeasonYear - i;
                App.RoundIndex = App.TeamIndex = _selected = 0;
                App.SelectedCompound = null;
                Rebuild();
            });
        var round = SessionFields.Choice(track, "Etapa", "LobbyRound", SessionFields.Stops(App.Year), App.RoundIndex, i =>
        {
            App.RoundIndex = i;
            App.SelectedCompound = null;
            Rebuild();
        });
        year.Disabled = round.Disabled = Count > 0;
        setup.AddChild(Txt("NOME DO PILOTO", 17, Broadcast.Muted, true));
        _name = new LineEdit
        {
            Name = "LobbyName", MaxLength = 24, SelectAllOnFocus = true, CustomMinimumSize = new(0, 60),
            PlaceholderText = "Nome de exibição", Text = _draftName.Length > 0 ? _draftName :
                Count == 0 ? App.DriverName : SuggestedName()
        };
        _name.AddThemeStyleboxOverride("normal", Broadcast.Box(Broadcast.Ink, 12, 7, Broadcast.Line));
        _name.AddThemeStyleboxOverride("focus", Broadcast.Box(Colors.Transparent, 12, 7, Broadcast.Red));
        setup.AddChild(_name);
        SessionFields.Choice(setup, "Veículo", "LobbyVehicle", _cars.Select(c => c.Display), _selected, i =>
        {
            _selected = i;
            ValidateEntry();
        });
        _notice = Txt("", 21, Broadcast.Muted);
        _notice.CustomMinimumSize = new(0, 68);
        setup.AddChild(_notice);
        _join = Btn("LobbyJoin", "Inscrever piloto", Admit, true);
        setup.AddChild(_join);
        var clear = Btn("LobbyClear", "Esvaziar sala", () =>
        {
            App.Lobby = NewLobby(OnlineLobbyVehicleClass.HistoricalOrModernF1Grid);
            _selected = 0;
            _draftName = "";
            Rebuild();
        });
        clear.Disabled = Count == 0;
        setup.AddChild(clear);
        _name.TextChanged += text => { _draftName = text; ValidateEntry(); };
        _name.TextSubmitted += _ => Admit();
        ValidateEntry();
        DrawRoster(Card(layout, 1.11f));
        Status.Text = "Preparação local de uma sala de até 20 pilotos. A conexão com um servidor de partidas está indisponível.";
    }

    private bool Used(string name) => ActiveLobby.ConnectedPlayers.Any(p =>
        string.Equals(p.DisplayName, name, StringComparison.OrdinalIgnoreCase));

    private string SuggestedName()
    {
        int number = Count + 1;
        while (Used($"Piloto {number:00}")) number++;
        return Count == Capacity ? "" : $"Piloto {number:00}";
    }

    private bool ValidateEntry()
    {
        var car = _cars[_selected];
        string name = _name.Text.Trim();
        string problem = "";
        if (!car.Official && !CompetitionPolicy.CanEnterOnline(car.Origin))
            problem = EthicalPremiumStoreService.ExclusiveVehicleBadgePtBr;
        else if (!car.Official && !App.CanDrive(car.Id))
            problem = "Este carro precisa pertencer à sua garagem.";
        else if (Count >= Capacity) problem = "Sala completa. Todas as vagas foram preenchidas.";
        else if (Count > 0 && ActiveLobby.VehicleClass != car.Grid)
            problem = "Os carros de coleção e os monopostos correm em salas separadas. Esvazie a sala para trocar de classe.";
        else if (name.Length == 0) problem = "Digite um nome para inscrever o piloto.";
        else if (Used(name)) problem = "Já existe um piloto com esse nome na sala.";
        _notice.Text = problem.Length > 0 ? problem :
            $"{(car.Official ? "Monopostos da temporada" : "Coleção da carreira")}    /    Pneus {car.Supplier}";
        _notice.AddThemeColorOverride("font_color", problem.Length > 0 ? Broadcast.Red : Broadcast.Green);
        _join.Disabled = problem.Length > 0;
        return !_join.Disabled;
    }

    private SessionLobbyService NewLobby(OnlineLobbyVehicleClass grid) =>
        new("local", App.Year, App.Repository.GetCalendar(App.Year).Rounds[App.RoundIndex].CircuitId, grid);

    private void Admit()
    {
        if (!ValidateEntry()) return;
        var car = _cars[_selected];
        if (Count == 0 && ActiveLobby.VehicleClass != car.Grid) App.Lobby = NewLobby(car.Grid);
        if (!ActiveLobby.TryAdmitPlayer($"local_{Count + 1:00}", _name.Text.Trim(), OS.HasFeature("mobile"),
                car.Id, car.Origin, car.Official, out var denial, car.Supplier))
        {
            _notice.Text = denial;
            _notice.AddThemeColorOverride("font_color", Broadcast.Red);
            return;
        }
        _draftName = "";
        Rebuild();
    }

    private void DrawRoster(VBoxContainer panel)
    {
        var round = App.Repository.GetCalendar(App.Year).Rounds[App.RoundIndex];
        var header = Broadcast.HBox();
        panel.AddChild(header);
        header.AddChild(Txt(round.CircuitName, 28, Broadcast.White, true));
        header.AddChild(Broadcast.Text($"{Count:00} / {Capacity}", 27, Broadcast.Green, true));
        var columns = Broadcast.HBox(20);
        panel.AddChild(columns);
        for (int group = 0; group < 2; group++)
        {
            var column = Broadcast.VBox(7);
            column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            columns.AddChild(column);
            for (int slot = group; slot < Capacity; slot += 2)
            {
                var row = Broadcast.HBox(13);
                column.AddChild(row);
                bool occupied = slot < Count;
                row.AddChild(Broadcast.Text($"{slot + 1:00}", 21, occupied ? Broadcast.Green : Broadcast.Muted, true));
                var detail = Broadcast.VBox(0);
                detail.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                detail.CustomMinimumSize = new(0, 46);
                row.AddChild(detail);
                var player = occupied ? ActiveLobby.ConnectedPlayers[slot] : null;
                var driver = Broadcast.Text(player?.DisplayName ?? "Vaga livre", 21, occupied ? Broadcast.White : Broadcast.Muted, true);
                driver.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                detail.AddChild(driver);
                if (player == null) continue;
                string car = _cars.FirstOrDefault(item => item.Id == player.SelectedVehicleId)?.Display ?? player.SelectedVehicleId;
                var vehicle = Broadcast.Text(car, 16, Broadcast.Muted);
                vehicle.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                detail.AddChild(vehicle);
            }
        }
    }
}
