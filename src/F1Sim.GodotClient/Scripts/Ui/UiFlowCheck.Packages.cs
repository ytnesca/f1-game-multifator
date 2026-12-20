using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using F1Sim.Mods;
using F1Sim.ModularDownload;
using F1SimCore.Physics.Physics;
using Godot;

namespace F1Sim.GodotClient.Scripts;

internal partial class UiFlowCheck
{
    private static void CheckModArchive()
    {
        var app = GameAppState.Current;
        var service = app.Mods;
        const string id = "ui_example";
        if (LocalModLibrary.Entries.Any(e => e.Manifest.ModId == id)) LocalModLibrary.Remove(service, id);
        var team = app.Repository.GetSeason(2026).Constructors[0];
        string zip = ProjectSettings.GlobalizePath("user://qa-example.zip");
        try
        {
            using (var archive = new ZipArchive(File.Create(zip), ZipArchiveMode.Create))
            {
                using var manifest = archive.CreateEntry(ModManagerService.ManifestFileName).Open();
                JsonSerializer.Serialize(manifest, new OneClickModManifestDto
                {
                    ModId = id, ModName = "Pintura de teste", Author = "F1Sim", SeasonScope = [2026],
                    TeamOverrides = [new ModTeamIdentityOverrideDto
                    {
                        SeasonYear = 2026, TargetConstructorId = team.ConstructorId,
                        DisplayConstructorName = "Equipe de teste", PrimaryHex = 0xFF354A
                    }]
                });
            }
            LocalModLibrary.Import(service, zip);
            LocalModLibrary.Restore(service);
            Check(service.ResolveSeasonTeamOverlay(2026, team).DisplayConstructorName == "Equipe de teste",
                "Importar e reaplicar ZIP");
        }
        finally { File.Delete(zip); }
    }

    private async Task CheckCollectionTrial()
    {
        var app = GameAppState.Current;
        await Press("Trophies");
        await Press("TrophyGarage");
        await Press("View_vw_golf_gti");
        await Press("GarageApply");
        await Trial("vw_golf_gti", true);

        await Press("Store");
        await Press("Pack_pm_pack_4000");
        await Press("ConfirmRecharge");
        await Press("StoreCars");
        const string exclusive = "milano_tipo_159_oro_edition";
        await Press("Buy_" + exclusive);
        await Press("ConfirmPurchase");
        Check(app.CanDrive(exclusive), "Compra de veículo exclusivo em sandbox");
        await Press("Inspect_" + exclusive);
        await Press("GarageApply");
        await Trial(exclusive, false);
        GD.Print("[UI] Mod ZIP, Golf FWD e Time Trial exclusivo OK");
    }

    private async Task Trial(string expectedId, bool fwd)
    {
        var app = GameAppState.Current;
        Check(Scene is SessionStepWizard && app.VehicleId == expectedId && app.Mode == SessionGameMode.TimeTrial, expectedId);
        await Press("WizardNext");
        await Press("WizardNext");
        await Press("DamageOff");
        await Press("WizardNext");
        await AwaitPackages();
        await Press("WizardLaunch");
        var sim = (SimulationBootstrap)Scene;
        Check(sim.PlayerEra.FrontWheelDrive == fwd && sim.CurrentMode == ActiveGameMode.FreePracticeHotlap
            && sim.PlayerVehicle.DamageMode == DamageSimulationMode.Off, "Time Trial " + expectedId);
        await Press("Pausa");
        await Press("Sair para o menu");
    }

    private async Task CheckMobileStorage()
    {
        var downloads = GameAppState.Current.Downloads;
        if (!downloads.IsModularDownloadActive) return;
        var history = downloads.PreservedSeasonHistory;
        Check(history.Count > 0 && !string.IsNullOrEmpty(history[0].WorldDriversChampionName), "Histórico de carreira");
        await Press("Options");
        await Press("SettingsPackages");
        if (!Field<Button>("FullDownload").Disabled) await Press("FullDownload");
        downloads.AdvanceBackgroundDownloads(1);
        Check(downloads.InstalledVerifiedBytes <= 30_000_000_000L &&
            downloads.Packages.All(p => p.State == ModularPackState.InstalledVerified), "Limite mobile");
        await Press("ModularDownload");
        var old = downloads.Packages.First(p => p.SeasonYear == 1950);
        Check(downloads.TryRemovePackageSafely(old.PackageId, out long freed) && freed > 0
            && downloads.PreservedSeasonHistory.Count == history.Count &&
            history.Any(record => !string.IsNullOrWhiteSpace(record.WorldDriversChampionName)) &&
            !downloads.TryRemovePackageSafely(downloads.Packages.First(p => p.IsProtectedBase).PackageId, out _),
            "Remoção segura");
        await Press("Back");
        GD.Print("[UI] Fila modular mobile, teto de 30 GB e preservação do histórico OK");
    }
}
