using System;
using System.Globalization;
using F1Sim.Career;
using F1Sim.EconomySocial;
using F1SimCore.Physics.Track;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class CareerHub : StudioPage
{
    private enum Section { Overview, Contracts, Managers, Components, Research, Social, Store, Cars }
    private static readonly string[] Tabs =
    [
        "Minha temporada", "Contratos", "Empresários", "Componentes", "Treinos e P&D",
        "Rede social", "Celulares e seguidores", "Concessionária"
    ];

    private static readonly CultureInfo Locale = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Color Cash = new("2ECC71");
    private static DeepCareerSimulation Driver => App.Career!;
    private static CareerLifeAndEconomyHub Economy => Driver.LifeAndEconomy;
    private static int Year => Driver.CurrentSeasonYear;
    private static int Completed => Driver.CurrentSeasonFinishPositions.Count + Driver.CurrentSeasonDnfs;
    private static bool Negotiating => App.Offers.Count > 0;
    private static bool InSeason => !Driver.IsCareerEnded && !Negotiating;
    private Section _current;
    private VBoxContainer _body = null!;

    protected override string Title => "Carreira";

    private static string Number(long n) => n.ToString("N0", Locale);
    private static string Coins(long value) => $"CR$ {Number(value)}";
    private static string Role(DriverContractRole role) => role switch
    {
        DriverContractRole.Titular => "Titular",
        DriverContractRole.TestDriver => "Testes",
        _ => "Reserva"
    };

    protected override void Build()
    {
        if (App.Career == null)
        {
            var empty = Card(Body);
            empty.AddChild(Txt("Comece sua trajetória nas pistas", 36, Broadcast.White, true));
            empty.AddChild(Txt("Crie um piloto para receber sua primeira proposta de contrato."));
            empty.AddChild(Act("Create", "Criar piloto", () => Go("CharacterCreationDobFirst"), true));
            return;
        }

        var title = Broadcast.HBox(22);
        Body.AddChild(title);
        title.AddChild(Broadcast.Text($"#{Driver.ActiveCarNumber:00}", 38, Broadcast.Red, true));
        title.AddChild(Flow(App.Profile.FullName, 32, Broadcast.White, true));
        title.AddChild(Broadcast.Text($"{Year}    /    ANO {Driver.CurrentCareerYearNumber:00}", 20, Broadcast.Muted, true));
        var cash = Broadcast.Text(Coins(Economy.Wallet.Balance), 29, Cash, true);
        cash.Name = "CareerMoney";
        title.AddChild(cash);
        title.AddChild(Act("Editor", "Piloto e capacete", () => Go("CharacterAndHelmetEditor")));

        var layout = Broadcast.HBox(22);
        Body.AddChild(layout);
        var rail = Broadcast.VBox(8);
        rail.CustomMinimumSize = new(310, 0);
        layout.AddChild(rail);
        foreach (var page in Enum.GetValues<Section>())
        {
            var tab = Act(page.ToString(), Tabs[(int)page], () => SelectPage(page), page == _current);
            tab.CustomMinimumSize = new(0, 54);
            tab.Alignment = HorizontalAlignment.Left;
            rail.AddChild(tab);
        }

        _body = Broadcast.VBox(12);
        _body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        layout.AddChild(_body);
        switch (_current)
        {
            case Section.Overview: DrawOverview(); break;
            case Section.Contracts: DrawContracts(); break;
            case Section.Managers: DrawManagers(); break;
            case Section.Components: DrawComponents(); break;
            case Section.Research: DrawResearch(); break;
            case Section.Social: DrawSocial(); break;
            case Section.Store: DrawPhoneStore(); break;
            case Section.Cars: DrawDealership(); break;
        }
    }

    private void SelectPage(Section page)
    {
        _current = page;
        Status.Text = "";
        Rebuild();
    }

    private void Commit(Func<string> change)
    {
        try
        {
            string notice = change();
            Rebuild();
            Status.Text = notice;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.IO.IOException)
        {
            Status.Text = ex.Message;
        }
    }

    private static Button Act(string id, string label, Action click, bool primary = false) =>
        Btn("Career" + id, label, click, primary);

    private static Label Flow(string text, int size, Color color, bool bold = false)
    {
        var label = Txt(text, size, color, bold);
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private void Heading(string title, string helper)
    {
        _body.AddChild(Txt(title, 32, Broadcast.White, true));
        _body.AddChild(Txt(helper, 21, Broadcast.Muted));
    }

    private void DrawOverview()
    {
        var header = Broadcast.HBox(24);
        _body.AddChild(header);
        string difficulty = Driver.LockedDifficulty switch
        {
            CareerDifficultyLevel.Easy => "Fácil",
            CareerDifficultyLevel.Medium => "Médio",
            _ => "Difícil"
        };
        header.AddChild(Flow(Negotiating ? "Em negociação" : $"{Driver.CurrentConstructorName}   /   {Role(Driver.CurrentRole)}",
            30, Broadcast.White, true));
        header.AddChild(Broadcast.Text("Dificuldade fixa    " + difficulty, 20, Broadcast.Muted));
        var stats = Broadcast.HBox(12);
        _body.AddChild(stats);
        void Metric(string title, string value)
        {
            var card = Card(stats);
            card.AddChild(Broadcast.Text(title, 18, Broadcast.Muted, true));
            card.AddChild(Broadcast.Text(value, 30, Broadcast.White, true));
        }
        Metric("PONTOS", Driver.CurrentSeasonPoints.ToString("0.##", Locale));
        Metric("VITÓRIAS", Number(Driver.CurrentSeasonWins));
        Metric("PÓDIOS", Number(Driver.CurrentSeasonPodiums));
        Metric("ABANDONOS", Number(Driver.CurrentSeasonDnfs));
        if (Driver.IsCareerEnded)
        {
            Heading("Fim da carreira", Driver.CareerEndReasonPtBr);
            return;
        }
        if (Negotiating)
        {
            Heading("Mercado de pilotos", "Escolha uma proposta para começar a próxima temporada.");
            _body.AddChild(Act("OpenOffers", "Ver propostas", () => SelectPage(Section.Contracts), true));
            return;
        }

        var rounds = App.Repository.GetCalendar(Year).Rounds;
        if (Driver.CurrentRole == DriverContractRole.Titular && Completed < rounds.Count)
        {
            var round = rounds[Completed];
            var box = Card(_body);
            var row = Broadcast.HBox(20);
            box.AddChild(row);
            var map = new CircuitPreview { CustomMinimumSize = new(275, 174), MouseFilter = MouseFilterEnum.Ignore };
            map.SetTrack(TrackDefinitionDto.LoadFromFile(App.Repository.ResolveTrackDefinitionPath(round.CircuitId)));
            row.AddChild(map);
            var right = Broadcast.VBox(7);
            right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(right);
            right.AddChild(Txt($"ETAPA   {round.Round:00} / {rounds.Count:00}     •     {round.Locality}", 19, Broadcast.Red, true));
            right.AddChild(Txt(round.OfficialRaceName, 28, Broadcast.White, true));
            right.AddChild(Txt(round.CircuitName, 21, Broadcast.Muted));
            var pool = Driver.PowertrainPool;
            if (App.HasCareerSession)
            {
                right.AddChild(Txt($"Sessão salva    /    {RaceHud.PhaseName(pool.LastSessionPitStop)}    /    " +
                    $"{RaceHud.CompoundName(pool.LastSessionTireCompound)}    /    Dutos {pool.LastSessionBrakeTireDuctOpening01 * 100:0}%",
                    19, Broadcast.Green));
                box.AddChild(Act("Resume", "Retomar sessão", () => App.StartCareerRace(this, true), true));
            }
            else
            {
                right.AddChild(Txt($"Penalidade no grid   +{pool.PendingNextRaceGridPenaltyPositions}    /    " +
                    $"P&D   +{Driver.CurrentSeasonRdPerformanceBonus.ToString("0.00%", Locale)}", 20, Broadcast.Muted));
                var actions = Broadcast.HBox();
                box.AddChild(actions);
                actions.AddChild(Act("Garage", "Ajustar carro", () => { App.PrepareCareerGarage(); Go("CarSelection"); }));
                var race = Act("Race", "Ir para o GP", () => App.StartCareerRace(this, false), true);
                race.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                actions.AddChild(race);
            }
            if (Driver.ImminentDismissalRiskNextRace)
                _body.AddChild(Txt("A equipe está avaliando seu contrato. O próximo GP será decisivo.", 21, Broadcast.Red));
            return;
        }
        if (Driver.CurrentRole == DriverContractRole.TestDriver)
        {
            Heading("Programa de testes", $"Sessões concluídas nesta temporada    {Driver.TestDriverProgramsCompletedThisSeason}");
            _body.AddChild(Act("TestProgram", "Iniciar programa técnico", () => SelectPage(Section.Research)));
        }
        else if (Driver.CurrentRole == DriverContractRole.ReserveDriver)
            Heading("Piloto reserva", "Você pode avançar diretamente para a próxima temporada e receber o acerto do contrato.");
        else Heading("Temporada concluída", "O acerto do contrato será creditado ao encerrar o ano.");
        _body.AddChild(Act("Advance", Year == 2026 ? "Concluir carreira em 2026" : "Avançar temporada", () => Commit(() =>
        {
            App.AdvanceSeason();
            _answers = _correct = 0;
            if (Negotiating) _current = Section.Contracts;
            return Driver.IsCareerEnded ? Driver.CareerEndReasonPtBr : $"Temporada {Year}    /    Contrato anterior liquidado.";
        }), true));
    }

    private void DrawContracts()
    {
        Heading(Negotiating ? "Propostas de contrato" : Driver.IsCareerEnded ? "Último contrato" : "Contrato atual",
            "O salário anual é creditado ao encerrar a temporada. Os bônus de pódio entram após cada GP.");
        if (!Negotiating)
        {
            var current = Card(_body);
            current.AddChild(Txt($"{Driver.CurrentConstructorName}    /    {Role(Driver.CurrentRole)}", 30, Broadcast.White, true));
            current.AddChild(Txt($"Salário anual   {Coins(Driver.AnnualSalaryCareerMoney)}    /    Pódio   {Coins(Driver.PodiumBonusCareerMoney)}", 24, Cash));
            current.AddChild(Txt($"Temporadas restantes    {Driver.ContractSeasonsRemaining}", 20, Broadcast.Muted));
            return;
        }
        int index = 0;
        foreach (var offer in App.Offers)
        {
            var card = Card(_body);
            var row = Broadcast.HBox();
            card.AddChild(row);
            row.AddChild(Flow($"{offer.ConstructorName}    /    {Role(offer.Role)}", 26, Broadcast.White, true));
            int selected = index++;
            row.AddChild(Act("Sign" + selected, "Assinar", () => Commit(() =>
            {
                Driver.SignContractProposal(offer);
                App.Offers = Array.Empty<CareerContractProposal>();
                App.Record("sign", number: selected);
                _current = Section.Overview;
                return $"Contrato assinado com {offer.ConstructorName}.";
            }), true));
            card.AddChild(Txt($"Duração em anos   {offer.DurationSeasons}    /    Salário   {Coins(offer.AnnualSalaryCareerMoney)}" +
                $"    /    Pódio   {Coins(offer.PodiumBonusCareerMoney)}", 21, Cash));
        }
    }
}
