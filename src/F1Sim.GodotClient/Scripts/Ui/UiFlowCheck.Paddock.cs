using System;
using System.Linq;
using System.Threading.Tasks;
using F1Sim.Career;
using F1Sim.StorePremium;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Config;
using Godot;

namespace F1Sim.GodotClient.Scripts;

internal partial class UiFlowCheck
{
    private T Field<T>(string id) where T : Control =>
        Scene.FindChild(id, true, false) as T
        ?? throw new InvalidOperationException($"Controle ausente em {Scene.Name}: {id}");

    private async Task Choose(string id, int index, string? shot = null)
    {
        var picker = Field<OptionButton>(id);
        Check(!picker.Disabled && index >= 0 && index < picker.ItemCount, $"Opção {id} / {index}");
        picker.Selected = index;
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, (long)index);
        await Settle(shot);
    }

    private async Task AwaitPackages()
    {
        // A rounded progress bar must not prevent the next readiness poll.
        if (Field<Button>("WizardLaunch").Disabled)
        {
            var bar = Field<ProgressBar>("PackageProgress");
            bar.Value = 0.9996;
            Check(bar.Value == 1 && Field<Button>("WizardLaunch").Disabled, "Progresso arredondado");
            GD.Print("[UI] Progresso arredondado aguarda a conclusão do pacote");
        }
        ulong deadline = Time.GetTicksMsec() + 15000;
        while (Field<Button>("WizardLaunch").Disabled && Time.GetTicksMsec() < deadline)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check(!Field<Button>("WizardLaunch").Disabled, "Pacotes aguardados pelo assistente");
    }

    private async Task CheckSettings()
    {
        await Press("Options", "14-assistencias");
        Check(Scene is SettingsAndPackages && Buttons.Count(b => b.Name.ToString().StartsWith("Assist_",
            StringComparison.Ordinal)) == 14, "Opções individuais de pilotagem");
        Check(!Field<Button>("EnableAll").Disabled && !Field<Button>("DisableAll").Disabled,
            "Atalhos das assistências");
        await Press("SettingsControls", "14-controles");
        Check(!Field<Button>("AnalogThrottle").Disabled, "Acelerador analógico configurável");
        await Press("SettingsPackages", "14-pacotes");
        Check(Field<ProgressBar>("StorageUsage").MaxValue > 0 && Field<Button>("FullDownload").Visible,
            "Pacotes e armazenamento");
        await Press("SettingsMods", "14-mods");
        await Press("ToggleMod_ui_example");
        await Press("ToggleMod_ui_example");
        await Press("RestoreDefault");
        var team = GameAppState.Current.Repository.GetSeason(2026).Constructors[0];
        Check(GameAppState.Current.Mods.ResolveSeasonTeamOverlay(2026, team).DisplayConstructorName == team.ConstructorName,
            "Restaurar visual original");
        await Press("RemoveMod_ui_example");
        Check(!Field<Button>("ImportZip").Disabled && Field<Button>("RestoreDefault").Visible, "Gestor de mods");
        await Press("Back");
    }

    private async Task CheckLobby()
    {
        await Press("Multiplayer");
        var lobby = (MultiplayerLobby)Scene;
        await Choose("LobbyVehicle", Field<OptionButton>("LobbyVehicle").ItemCount - 1);
        Check(Field<Button>("LobbyJoin").Disabled && lobby.ActiveLobby.ConnectedPlayers.Count == 0,
            "Bloqueio Premium no lobby");
        await Choose("LobbyVehicle", 0);
        for (int i = 0; i < 20; i++) await Press("LobbyJoin", i == 19 ? "17-lobby" : null);
        Check(lobby.ActiveLobby.ConnectedPlayers.Count == 20 && Field<Button>("LobbyJoin").Disabled,
            "Lotação do lobby");
        await Press("LobbyClear");
        Check(lobby.ActiveLobby.ConnectedPlayers.Count == 0, "Esvaziar sala");
        await Press("Back");
        GD.Print("[UI] Lobby 20/20 e bloqueio de veículos Premium OK");
    }

    private async Task CheckGallery()
    {
        await Press("Trophies", "13-trofeus");
        Check(Scene is TrophyAndVehicleCollection, "Galeria de troféus");
        await Press("TrophyGifts", "13-premios");
        var catalog = TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog;
        Check(catalog.Count == 10 && catalog.All(c => Buttons.Any(b => b.Name == "Gift_" + c.GiftCarId)),
            "Dez carros-prêmio canônicos");
        await Press("TrophyGarage");
        await Press("Back");
    }

    private async Task CheckGarage()
    {
        await Press("Play");
        await Press("Wizard");
        var app = GameAppState.Current;
        foreach (var (year, count) in new[] { (2016, 7), (2004, 4), (2026, 5) })
        {
            await Choose("SessionYear", 2026 - year);
            await Press("SessionGarage", $"09-garagem-{year}");
            Check(Scene is CarSelection && Field<OptionButton>("GarageCompound").ItemCount == count,
                $"Alocação de pneus de {year}");
            if (year == 2026)
            {
                Check(Field<OptionButton>("GarageVehicle").ItemCount >= 15, "Catálogo da garagem");
                await Choose("GarageVehicle", 1, "09-golf");
                Check(Field<Button>("GarageApply").Disabled, "Golf sem propriedade");
                await Choose("GarageVehicle", 3);
                Check(Field<Button>("GarageApply").Disabled, "Prêmio ainda não concedido");
                await Choose("GarageVehicle", Field<OptionButton>("GarageVehicle").ItemCount - 1);
                Check(Field<Button>("GarageApply").Disabled, "Veículo Premium ainda não comprado");
                await Choose("GarageVehicle", 0);
            }
            await Choose("GarageCompound", 1);
            Field<HSlider>("GarageDuct").Value = .81;
            await Press("GarageNeutral");
            await Press("GarageApply");
            var round = app.Repository.GetCalendar(year).Rounds[app.RoundIndex];
            var allocation = app.Repository.GetWeekendTireAllocation(year, round.CircuitId);
            Check(Scene is SessionStepWizard && app.SelectedCompound == allocation.WeekendSelectableCompounds[1]
                && Math.Abs(app.DuctOpening - .5f) < .001f, $"Composto e duto neutro de {year}");
            if (year == 2004) Check(app.SelectedCompound == TireCompoundType.GroovedHard, "Sulcado duro de 2004");
        }
        await Press("Back");
        GD.Print("[UI] Garagem e pneus de 2016, 2004 e 2026 OK");
    }

    private async Task CheckCareer()
    {
        var app = GameAppState.Current;
        await Press("Play");
        await Press("Career", "10-nascimento");
        Check(Scene is CharacterCreationDobFirst && app.Career == null, "Perfil de teste isolado");
        Field<LineEdit>("BirthDate").Text = "31/02/2008";
        await Press("ConfirmBirth");
        Check(Scene.FindChild("ContinueProfile", true, false) == null, "Data de nascimento inválida");
        Field<LineEdit>("BirthDate").Text = "29/01/2008";
        await Press("ConfirmBirth", "10-identidade");
        await Press("Features", "10-aparencia");
        await Press("ContinueProfile");
        await Choose("Difficulty", 0, "10-regras");
        await Press("CreateCareer", "12-carreira");
        var career = app.Career ?? throw new InvalidOperationException("Falha ao iniciar a carreira");
        Check(Scene is CareerHub && career.DebutSeasonYear == 2026 && career.DebutAge == 18
            && career.CurrentRole == DriverContractRole.Titular && career.LockedDifficulty == CareerDifficultyLevel.Easy,
            "Estreia em 2026 com 18 anos");
        await Press("CareerComponents", "12-componentes");
        Check(career.PowertrainPool.UnitsUsedThisSeason.Count == 8, "Pool de oito componentes");
        foreach (int expected in new[] { 0, 0, 0, 10, 15 })
        {
            await Press("CareerReplaceIce");
            Check(career.PowertrainPool.PendingNextRaceGridPenaltyPositions == expected,
                $"Punições acumuladas de troca de motor (+{expected})");
        }
        await Press("CareerManagers");
        var managers = Buttons.Where(b => b.Name.ToString().StartsWith("CareerHire_", StringComparison.Ordinal)).ToArray();
        Check(managers.Length > 0 && managers.All(b => b.Disabled), "Empresários bloqueados na estreia");
        await Press("CareerSocial", "12-social");
        await Press("CareerCars", "12-concessionaria");
        Check(Field<Button>("CareerBuy_vw_golf_gti").Disabled, "Golf sem saldo suficiente");
        await Press("CareerEditor", "11-capacete");
        Check(Scene is CharacterAndHelmetEditor && Field<Button>("HelmetUpgrade").Disabled,
            "Upgrade de capacete sem saldo suficiente");
        var custom = new Color("1462A5");
        Field<ColorPickerButton>("BaseColor").EmitSignal(ColorPickerButton.SignalName.ColorChanged, custom);
        await Press("EditClothing");
        long before = career.LifeAndEconomy.Wallet.Balance;
        await Press("Wear_cloth_paddock_street", "11-roupas");
        await Press("SavePilot");
        Check(career.LifeAndEconomy.Wallet.Balance == before - 4500 && app.Store.Vault.Balance == 0
            && app.Profile.Palette[0] == custom.ToHtml(false), "Pintura, roupa e débito exclusivo em CR$");
        await Press("CareerGarage");
        Field<HSlider>("GarageDuct").Value = .73;
        await Press("GarageApply");
        await Press("CareerRace");
        await Press("Pausa");
        await Press("Sair para o menu");
        await Press("Play");
        await Press("Career");
        Check(career.PowertrainPool.PendingNextRaceGridPenaltyPositions == 15, "Punição após sair sem salvar");
        await Press("CareerRace");
        var sim = (SimulationBootstrap)Scene;
        Check(Math.Abs(sim.PlayerVehicle.Setup.BrakeTireDuctOpening01 - .73f) < .001f, "Dutos na largada");
        await Press("Boxes");
        var tire = Field<OptionButton>("NextCompound");
        tire.Selected = tire.ItemCount - 1;
        int compound = tire.GetSelectedId();
        await Press("Confirmar ordem");
        await Press("Pausa");
        await Press("CareerSave", "12-retomada");
        Check(app.HasCareerSession && app.Checkpoint!.Penalty == 15, "Sessão de carreira salva com a punição de grid");
        await Press("Back");
        GameAppState.ReloadForCheck();
        app = GameAppState.Current;
        Check(app.Career is { LockedDifficulty: CareerDifficultyLevel.Easy } && app.HasCareerSession
            && app.Career.LifeAndEconomy.Wallet.Balance == before - 4500 && app.Profile.Palette[0] == custom.ToHtml(false),
            "Recarga de perfil e dificuldade travada");
        await Press("Play");
        await Press("Career");
        await Press("CareerResume");
        sim = (SimulationBootstrap)Scene;
        Check(sim.PlayerVehicle.PitStop.Requested && (int)sim.PlayerVehicle.PitStop.Order.NextCompound == compound
            && Math.Abs(sim.PlayerVehicle.Setup.BrakeTireDuctOpening01 - .73f) < .001f,
            "Retomada com ordem de boxes, pneus e abertura de dutos");
        await Press("Pausa");
        await Press("CareerSave");
        await Press("Back");
        GD.Print("[UI] Criação, capacete, CR$, carreira e retomada do disco OK");
    }

    private async Task CheckStore()
    {
        var app = GameAppState.Current;
        long careerBalance = app.Career!.LifeAndEconomy.Wallet.Balance;
        await Press("Store", "16-recarga");
        Check(Scene is PremiumStore, "Loja Premium");
        await Press("Pack_pm_pack_1500");
        await Press("CancelPurchase");
        Check(app.Store.Vault.Balance == 0, "Recarga cancelada");
        await Press("Pack_pm_pack_1500");
        await Press("ConfirmRecharge");
        Check(app.Store.Vault.Balance == 1500, "Recarga simulada em PM");
        await Press("StoreHelmets", "16-capacetes");
        var helmets = EthicalPremiumStoreService.Catalog
            .Where(i => i.Category == PremiumStoreCategory.HistoricalLegendHelmetReplica).ToArray();
        Check(helmets.Length == 10 && helmets.All(i => Buttons.Any(b => b.Name == "Buy_" + i.ItemId)),
            "Dez capacetes históricos");
        await Press("Buy_helmet_legend_senna");
        await Press("ConfirmPurchase");
        Check(app.Store.Vault.Balance == 550 && app.Store.OwnedItemIds.Contains("helmet_legend_senna")
            && app.Career.LifeAndEconomy.Wallet.Balance == careerBalance, "Compra em PM isolada do saldo CR$");
        await Press("StoreCelebrations");
        await Press("StoreCars", "16-exclusivos");
        await Press("Back");
        Check(Scene is MainMenu, "Retorno ao menu principal");
        GD.Print("[UI] Catálogo e recarga sandbox PM com saldo CR$ isolado OK");
    }

    private async Task CheckReserveSeason()
    {
        // All these saves are disposable. The regular player profile never participates in the check.
        var app = GameAppState.Current;
        await Press("Play");
        await Press("NewCareer");
        Field<LineEdit>("BirthDate").Text = "01/08/1999";
        await Press("ConfirmBirth");
        await Press("ContinueProfile");
        await Choose("ContractRole", (int)DriverContractRole.ReserveDriver);
        await Press("CreateCareer");
        var career = app.Career ?? throw new InvalidOperationException("Carreira de reserva indisponível");
        Check(career.CurrentRole == DriverContractRole.ReserveDriver, "Contrato de reserva");
        await Press("CareerAdvance", "12-contratos");
        Check(career.CurrentCareerYearNumber == 2 && app.Offers.Count >= 2, "Avanço imediato de reserva");
        int offer = app.Offers.ToList().FindIndex(c => c.Role == DriverContractRole.TestDriver);
        Check(offer >= 0, "Proposta para piloto de testes");
        await Press($"CareerSign{offer}");
        await Press("CareerTestProgram", "12-diagnostico");
        await Press("CareerAnswer0");
        await Press("CareerAnswer1");
        await Press("CareerAnswer2");
        await Press("CareerReport");
        Check(career.TestDriverProgramsCompletedThisSeason == 1, "Entrevista de treinos livres");
        await Press("CareerCars");
        await Press("CareerBuy_vw_golf_gti");
        Check(app.CanDrive("vw_golf_gti"), "Golf adquirido com CR$");
        await Press("CareerEditor");
        await Press("HelmetUpgrade");
        await Press("AddLayer");
        await Press("SavePilot");
        await Press("Back");
        GameAppState.ReloadForCheck();
        app = GameAppState.Current;
        Check(app.Career?.LifeAndEconomy.CurrentHelmetEditorTier == 2 && app.Profile.Layers.Count == 3
            && app.Career.TestDriverProgramsCompletedThisSeason == 1 && app.CanDrive("vw_golf_gti")
            && app.Store.Vault.Balance == 550 && app.Store.OwnedItemIds.Contains("helmet_legend_senna"),
            "Persistência do capacete, garagem, treinos, estoque e PM");
        GD.Print("[UI] Reserva, contrato de testes, entrevista, Golf e capacete de nível 2 OK");
    }
}
