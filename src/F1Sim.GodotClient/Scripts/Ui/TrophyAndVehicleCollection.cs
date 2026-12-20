using System;
using System.Linq;
using F1Sim.ModularDownload;
using F1Sim.StorePremium;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Streaming;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class TrophyAndVehicleCollection : StudioPage
{
    private enum Section { Gallery, Gifts, Garage }
    private Section _section;
    private int _selected;
    private static readonly Color Gold = new("F1C40F");
    protected override string Title => "Troféus e premiações";

    protected override void Build()
    {
        var tabs = Broadcast.HBox();
        Body.AddChild(tabs);
        void Tab(Section target, string title)
        {
            var button = Btn($"Trophy{target}", title, () =>
            {
                _section = target;
                Rebuild();
            }, target == _section);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            tabs.AddChild(button);
        }

        Tab(Section.Gallery, $"Galeria de GPs    /    {App.Trophies.EarnedTrophies.Count:00}");
        Tab(Section.Gifts, $"Carros-prêmio    /    {App.Trophies.GiftedF1Collection.Count:00}");
        Tab(Section.Garage, "Minha garagem");
        switch (_section)
        {
            case Section.Gallery: Gallery(); break;
            case Section.Gifts: Gifts(); break;
            case Section.Garage: Garage(); break;
        }
    }

    private void Gallery()
    {
        var awards = App.Trophies.EarnedTrophies;
        var row = Broadcast.HBox(20);
        row.CustomMinimumSize = new(0, 490);
        Body.AddChild(row);
        var showcase = Card(row, .85f);
        var list = Card(row, 1.15f);
        var selected = awards.Count == 0 ? null : awards[awards.Count - 1 - _selected];
        showcase.AddChild(Txt(selected == null ? "PRÉVIA DO TROFÉU" :
            $"{selected.SeasonYear}    /    ETAPA {selected.RoundNumber:00}    /    P{selected.FinishingPosition}", 21, Gold, true));
        showcase.AddChild(new TrophyPreview { Place = selected?.FinishingPosition ?? 0 });
        showcase.AddChild(Txt(selected?.OfficialRaceName ?? "Seu primeiro pódio", 32, Broadcast.White, true));
        if (selected != null)
            showcase.AddChild(Txt(selected.EarnedInMode == TrophySourceMode.CareerMode ? "Carreira" : "Grand Prix", 22, Broadcast.Muted));

        var counts = Broadcast.HBox(12);
        list.AddChild(counts);
        for (int place = 1; place <= 3; place++)
        {
            var medal = Broadcast.VBox(0);
            medal.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var tone = place switch { 1 => Gold, 2 => new Color("B6D1E7"), _ => new Color("DA804B") };
            counts.AddChild(medal);
            medal.AddChild(Txt($"{place}º LUGAR", 20, tone, true));
            medal.AddChild(Txt($"{awards.Count(a => a.FinishingPosition == place):00}", 46, Broadcast.White, true));
        }
        list.AddChild(new HSeparator());
        if (selected == null)
        {
            list.AddChild(Txt("Pódios da carreira e dos Grandes Prêmios", 30, Broadcast.White, true));
            list.AddChild(Txt("Termine entre os três primeiros em uma corrida oficial para guardar a taça com o ano, a etapa e sua posição.", 23, Broadcast.Muted));
            var round = App.Repository.GetCalendar(App.Year).Rounds[App.RoundIndex];
            list.AddChild(Txt($"ETAPA SELECIONADA    /    {App.Year}    •    {round.Locality}", 19, Broadcast.Green, true));
            list.AddChild(Txt(round.OfficialRaceName, 26, Broadcast.White, true));
            list.AddChild(Btn("TrophyGrandPrix", "Preparar Grand Prix", () =>
            {
                App.Mode = SessionGameMode.GrandPrix;
                App.VehicleId = "formula";
                App.SelectedCompound = null;
                Go("SessionStepWizard");
            }, true));
        }
        else
        {
            list.AddChild(Txt("Histórico de pódios", 28, Broadcast.White, true));
            var scroll = new ScrollContainer
            {
                CustomMinimumSize = new(0, 304), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
            };
            list.AddChild(scroll);
            var rows = Broadcast.VBox(8);
            rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(rows);
            for (int i = 0; i < awards.Count; i++)
            {
                int index = i;
                var trophy = awards[awards.Count - 1 - i];
                var location = App.Repository.GetCalendar(trophy.SeasonYear).Rounds
                    .First(r => r.Round == trophy.RoundNumber).Locality;
                var pick = Btn($"Trophy{index}", $"{trophy.SeasonYear}   •   {location}   /   P{trophy.FinishingPosition}",
                    () => { _selected = index; Rebuild(); }, _selected == index);
                rows.AddChild(pick);
                if (index == _selected)
                    Callable.From(() => { if (IsInstanceValid(pick) && pick.IsInsideTree()) scroll.EnsureControlVisible(pick); }).CallDeferred();
            }
        }
        Status.Text = "Cada troféu corresponde a uma etapa do calendário oficial do ano da prova.";
    }

    private void Gifts()
    {
        var career = App.Career;
        var entries = TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog;
        var header = Broadcast.HBox(14);
        Body.AddChild(header);
        header.AddChild(Txt("Mérito por equipe", 26, Broadcast.White, true));
        if (career != null)
            header.AddChild(Txt($"{career.CurrentSeasonYear}   /   {career.CurrentConstructorName}   /   {career.CurrentSeasonWins} vitórias", 24, Broadcast.Green, true));

        HBoxContainer? row = null;
        for (int i = 0; i < entries.Count; i++)
        {
            if (i % 2 == 0)
            {
                row = Broadcast.HBox(14);
                Body.AddChild(row);
            }
            var model = entries[i];
            var card = Card(row!);
            string team = career?.CurrentConstructorId ?? "";
            int year = career?.CurrentSeasonYear ?? 0;
            bool eligible = CompetitionPolicy.CanClaimTeamGiftCar(model.RequiredConstructorId, team,
                model.ModelOriginYear, year, App.HasProjectedMerit());
            bool owned = App.Trophies.GiftedF1Collection.TryGetValue(model.GiftCarId, out var prize);
            string status = owned ? $"Recebido em {prize!.AwardedAfterSeasonYear}" :
                eligible ? "Elegível ao concluir o ano" :
                career == null || career.IsCareerEnded ? "Sem carreira ativa" :
                !string.Equals(team, model.RequiredConstructorId, StringComparison.OrdinalIgnoreCase) ? "Outra equipe" :
                year < model.MinAwardSeason ? "Fora da época" : "Mérito em disputa";
            card.AddChild(Txt($"{model.CanonicalTeamName}    /    Desde {model.MinAwardSeason}    •    {status}",
                20, owned || eligible ? Broadcast.Green : Broadcast.Muted, true));
            card.AddChild(Txt(model.DisplayName, 26, Broadcast.White, true));
            if (owned) card.AddChild(Txt(prize!.MeritJustificationPtBr, 21, Broadcast.Muted));
            card.AddChild(Btn($"Gift_{model.GiftCarId}", owned ? "Abrir na garagem" : "Inspecionar modelo",
                () => Inspect(model.GiftCarId)));
        }
        Status.Text = "Projeção por vitória na temporada. A equipe confirma o mérito ao fim do ano por título, três vitórias ou uma vitória em dois anos.";
    }

    private void Garage()
    {
        var salary = App.Career?.LifeAndEconomy.OwnedSalaryVehicles;
        var gifts = App.Trophies.GiftedF1Collection.Values;
        var premium = EthicalPremiumStoreService.Catalog.Where(i =>
            i.Category == PremiumStoreCategory.ExclusiveTimeTrialVehicle && App.Store.OwnedItemIds.Contains(i.ItemId)).ToArray();
        int count = (salary?.Count ?? 0) + gifts.Count() + premium.Length;
        Body.AddChild(Txt($"Veículos disponíveis    /    {count:00}", 28, Broadcast.White, true));
        void Vehicle(string id, string name, string origin, Color color)
        {
            var card = Card(Body);
            var row = Broadcast.HBox();
            card.AddChild(row);
            var title = Txt(name, 27, Broadcast.White, true);
            title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(title);
            row.AddChild(Btn($"View_{id}", "Inspecionar em 3D", () => Inspect(id)));
            card.AddChild(Txt(origin, 21, color, true));
        }
        if (salary != null)
            foreach (var car in salary.Values)
                Vehicle(car.VehicleId, car.DisplayName, "Concessionária da carreira", new Color("2ECC71"));
        foreach (var car in gifts)
            Vehicle(car.GiftCarId, car.DisplayName, $"Presente de {car.AwardingConstructorName}", Broadcast.Green);
        foreach (var car in premium)
            Vehicle(car.ItemId, car.DisplayNamePtBr, car.UiComplianceBadgePtBr, Gold);
        if (count == 0)
        {
            var intro = Card(Body);
            intro.AddChild(Txt("A garagem está vazia", 34, Broadcast.White, true));
            intro.AddChild(Txt("Compre um veículo na concessionária da sua carreira ou conquiste um carro histórico por mérito.", 23, Broadcast.Muted));
            intro.AddChild(Btn("GarageCareer", "Abrir carreira", () => Go(App.Career == null ? "CharacterCreationDobFirst" : "CareerHub")));
            intro.AddChild(Btn("GarageStore", "Ver loja Premium", () => Go("PremiumStore")));
        }
        Status.Text = "Os veículos exclusivos têm classificação própria no Time Trial.";
    }

    private void Inspect(string id)
    {
        App.GarageReturn = "TrophyAndVehicleCollection";
        App.Mode = SessionGameMode.TimeTrial;
        App.VehicleId = id;
        Go("CarSelection");
    }
}
