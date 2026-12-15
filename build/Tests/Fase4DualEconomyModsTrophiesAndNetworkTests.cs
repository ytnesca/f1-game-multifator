using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using F1Sim.Core;
using F1Sim.EconomySocial;
using F1Sim.Mods;
using F1Sim.NetworkReady;
using F1Sim.StorePremium;
using F1Sim.TelemetryCli;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Streaming;
using Xunit;

namespace F1Sim.Tests.CoreGemini;

public sealed class Fase4DualEconomyModsTrophiesAndNetworkTests
{
    private static readonly string DataDir = HistoricalSeasonRepository.ResolveDataDirectory(Program.LocateDataDirectory());
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(DataDir, ".."));

    [Fact]
    public void DualEconomyIsolation_ForbidsWalletConversion_DirectFiatItems_OrGameplayPremiumGain_AndSegregatesLeaderboards()
    {
        // Reflection audit: CareerMoneyWallet must not reference PremiumCurrencyVault and vice versa
        var careerMethods = typeof(CareerMoneyWallet).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
        var premiumMethods = typeof(PremiumCurrencyVault).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);

        Assert.DoesNotContain(careerMethods, m => m.GetParameters().Any(p => p.ParameterType == typeof(PremiumCurrencyVault)));
        Assert.DoesNotContain(premiumMethods, m => m.GetParameters().Any(p => p.ParameterType == typeof(CareerMoneyWallet)));

        var careerWallet = new CareerMoneyWallet(50_000);
        Assert.Throws<InvalidOperationException>(() => careerWallet.CreditSalaryOrSponsorship(1_000, "REAL_MONEY_TOPUP"));
        Assert.Throws<InvalidOperationException>(() => careerWallet.DebitCareerPurchase(1_000, "CONVERT_TO_PREMIUM_COINS"));

        var vault = new PremiumCurrencyVault();
        var store = new EthicalPremiumStoreService(vault);

        // Cannot buy without recharging PremiumCurrency via verified real-money receipt
        Assert.Throws<InvalidOperationException>(() => store.PurchaseItemWithPremiumCurrencyOnly("helmet_legend_senna"));
        Assert.Throws<InvalidOperationException>(() => vault.RechargeViaVerifiedRealMoneyPack("pm_pack_4000", "FORGED_GAMEPLAY_TOKEN"));

        string validReceipt = $"{SandboxSignedReceiptBillingGateway.RequiredReceiptPrefix}pm_pack_4000_TX001";
        Assert.Equal(4_000, vault.RechargeViaVerifiedRealMoneyPack("pm_pack_4000", validReceipt));
        Assert.Throws<InvalidOperationException>(() => vault.RechargeViaVerifiedRealMoneyPack("pm_pack_4000", validReceipt)); // replay blocked

        // Verify all required legend helmet replicas exist in catalog
        string[] requiredLegends =
        {
            "Ayrton Senna", "Michael Schumacher", "Fernando Alonso", "Lewis Hamilton",
            "Kimi Räikkönen", "Charles Leclerc", "Alain Prost", "Juan Manuel Fangio"
        };
        foreach (string legend in requiredLegends)
        {
            Assert.Contains(EthicalPremiumStoreService.Catalog,
                i => i.Category == PremiumStoreCategory.HistoricalLegendHelmetReplica &&
                     i.InspiredLegendOrTag.Equals(legend, StringComparison.Ordinal));
        }

        var sennaHelmet = store.PurchaseItemWithPremiumCurrencyOnly("helmet_legend_senna");
        var premiumCar = store.PurchaseItemWithPremiumCurrencyOnly("hyperion_valkyrie_track_pro");
        Assert.Equal(EthicalPremiumStoreService.ExclusiveVehicleBadgePtBr, premiumCar.UiComplianceBadgePtBr);
        Assert.Equal(4_000 - sennaHelmet.PricePremiumCurrency - premiumCar.PricePremiumCurrency, vault.Balance);

        // Segregated Time Trial Leaderboards: Golf GTI (CareerMoney) vs Premium Exclusive vs Official F1 NEVER mix!
        var leaderboards = new SegregatedTimeTrialLeaderboardService();
        var golfRec = leaderboards.SubmitTimeTrialLap("PilotoA", "vw_golf_gti", "interlagos", 108_400, VehicleOrigin.CareerMoney);
        var premRec = leaderboards.SubmitTimeTrialLap("PilotoB", "hyperion_valkyrie_track_pro", "interlagos", 71_200,
            store.GetOwnedVehicleOrigin("hyperion_valkyrie_track_pro"));
        var f1Rec = leaderboards.SubmitTimeTrialLap("PilotoC", "f1_2004_ferrari", "interlagos", 69_800,
            VehicleOrigin.CareerMoney, officialF1SeasonYear: 2004);

        Assert.NotEqual(golfRec.LeaderboardPool, premRec.LeaderboardPool);
        Assert.NotEqual(premRec.LeaderboardPool, f1Rec.LeaderboardPool);
        Assert.Single(leaderboards.GetPoolLeaderboard("standard_career_vehicles", "interlagos"));
        Assert.Single(leaderboards.GetPoolLeaderboard("exclusive_premium_only", "interlagos"));
        Assert.Throws<InvalidOperationException>(() =>
            leaderboards.SubmitTimeTrialLap("Hacker", "hyperion_valkyrie_track_pro", "monza", 70_000,
                VehicleOrigin.PremiumCurrency, officialF1SeasonYear: 2026));
    }

    [Fact]
    public void TrophyGalleryAndTeamGiftCollection_BlockAnachronisms_AndEnforceMercedesW11TeamYearAndMeritRules()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var collection = new TrophiesAndTeamGiftCollectionService(repo);

        // Trophies: Interlagos 1950 & Madrid 2025 forbidden; Interlagos 1974 & Madring 2026 valid!
        Assert.Throws<InvalidOperationException>(() =>
            collection.AwardGrandPrixTrophy(1950, "interlagos", 1, TrophySourceMode.GrandPrixMode));
        Assert.Throws<InvalidOperationException>(() =>
            collection.AwardGrandPrixTrophy(2025, "madring", 1, TrophySourceMode.CareerMode));

        var trophy74 = collection.AwardGrandPrixTrophy(1974, "interlagos", 1, TrophySourceMode.CareerMode);
        Assert.Equal("Brazilian Grand Prix", trophy74.OfficialRaceName);

        // Mercedes W11 gift rules:
        // (1) Denied to Ferrari even with World Title in 2021
        Assert.False(collection.TryEvaluateAndGrantTeamGiftCar(
            "mercedes_w11_2020", "ferrari", 2021, wasDismissedForPoorPerformance: false,
            seasonsCompletedWithTeam: 3, winsWithTeam: 8, wonWorldTitleWithTeam: true, out _, out _));

        // (2) Denied to Mercedes before completing 2020 (e.g., 2019 or 2020)
        Assert.False(collection.TryEvaluateAndGrantTeamGiftCar(
            "mercedes_w11_2020", "mercedes", 2020, wasDismissedForPoorPerformance: false,
            seasonsCompletedWithTeam: 2, winsWithTeam: 10, wonWorldTitleWithTeam: true, out _, out _));

        // (3) Denied to Mercedes driver dismissed for poor performance
        Assert.False(collection.TryEvaluateAndGrantTeamGiftCar(
            "mercedes_w11_2020", "mercedes", 2021, wasDismissedForPoorPerformance: true,
            seasonsCompletedWithTeam: 2, winsWithTeam: 5, wonWorldTitleWithTeam: true, out _, out _));

        // (4) Granted to meritorious Mercedes driver after 2020 (>= 2021)!
        Assert.True(collection.TryEvaluateAndGrantTeamGiftCar(
            "mercedes_w11_2020", "mercedes", 2021, wasDismissedForPoorPerformance: false,
            seasonsCompletedWithTeam: 2, winsWithTeam: 6, wonWorldTitleWithTeam: true, out var w11, out _));
        Assert.NotNull(w11);
        Assert.Equal("Mercedes", w11!.AwardingConstructorName);
    }

    [Fact]
    public void OneClickModManager_ImportsHistoricalSennaSponsorZip_BlocksZipSlip_AndLeavesBaseFilesUntouched()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        string tempRoot = Path.Combine(Path.GetTempPath(), $"f1sim_mods_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var modMgr = new ModManagerService(Path.Combine(tempRoot, "mods"));
            byte[] textureBytes = Encoding.UTF8.GetBytes("PNG_UV_SENNA_1988_MARLBORO_LIVERY_MOCK");
            string texShaHex = Convert.ToHexString(SHA256.HashData(textureBytes)).ToLowerInvariant();

            var manifest = new OneClickModManifestDto
            {
                ModId = "senna_1988_historical_sponsors",
                ModName = "McLaren MP4/4 1988 Historical Marlboro Livery Pack",
                Author = "Comunidade F1Sim",
                ModVersion = "1.0.0",
                SeasonScope = { 1988 },
                Sha256Files = { ["liveries/mp4_4_albedo.png"] = texShaHex },
                TeamOverrides =
                {
                    new ModTeamIdentityOverrideDto
                    {
                        SeasonYear = 1988,
                        TargetConstructorId = "mclaren",
                        DisplayConstructorName = "Honda Marlboro McLaren",
                        DisplayChassisName = "MP4/4",
                        HistoricalSponsorTitle = "Marlboro Shell Honda",
                        PrimaryHex = 0xEE1C25,
                        SecondaryHex = 0xFFFFFF,
                        AlbedoLiveryRelPath = "liveries/mp4_4_albedo.png"
                    }
                }
            };

            string zipPath = Path.Combine(tempRoot, "senna_1988.zip");
            using (var zf = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var me = zf.CreateEntry("mod_manifest.json");
                using (var ms = me.Open())
                    JsonSerializer.Serialize(ms, manifest);

                var te = zf.CreateEntry("liveries/mp4_4_albedo.png");
                using (var ts = te.Open())
                    ts.Write(textureBytes);
            }

            string season1988Path = Path.Combine(DataDir, "seasons", "1988.json");
            byte[] beforeDiskHash = SHA256.HashData(File.ReadAllBytes(season1988Path));

            var imported = modMgr.ImportModZipOneClick(zipPath);
            Assert.Equal("senna_1988_historical_sponsors", imported.ModId);

            var baseMclaren1988 = repo.GetSeason(1988).Constructors.Single(c => c.ConstructorId == "mclaren");
            var overlay = modMgr.ResolveSeasonTeamOverlay(1988, baseMclaren1988);
            Assert.Equal("Honda Marlboro McLaren", overlay.DisplayConstructorName);
            Assert.Equal("Marlboro Shell Honda", overlay.HistoricalSponsorTitle);
            Assert.True(File.Exists(overlay.CustomLiveryTexturePath));

            // Base data/seasons/1988.json on disk and DTO in memory remain 100% unmodified!
            Assert.Equal("McLaren", baseMclaren1988.ConstructorName);
            Assert.Equal(beforeDiskHash, SHA256.HashData(File.ReadAllBytes(season1988Path)));

            // Zip-Slip path traversal attack must be rejected
            string maliciousZip = Path.Combine(tempRoot, "zipslip.zip");
            using (var zf = ZipFile.Open(maliciousZip, ZipArchiveMode.Create))
            {
                var me = zf.CreateEntry("mod_manifest.json");
                using (var ms = me.Open())
                    JsonSerializer.Serialize(ms, new OneClickModManifestDto { ModId = "evil_mod", ModName = "Evil" });
                var evil = zf.CreateEntry("../../escape.txt");
                using (var es = evil.Open())
                    es.Write(Encoding.UTF8.GetBytes("exploit"));
            }
            Assert.Throws<InvalidDataException>(() => modMgr.ImportModZipOneClick(maliciousZip));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void MultiplayerReady20Players_BlocksPremiumCars_AdmitsGolfGti_SerializesSnapshots_AndVerifiesExclusiveCredits()
    {
        // Verify all 6 schemas + exclusive producer credit (Ruan Matheus Gleydson Correia de Moraes / Ruan Moraes)
        CreditsAndSchemaContractVerifier.VerifyAllSixSchemasAndExclusiveCredits(RepoRoot);
        var credits = OfficialCreditsMetadata.GetAuthorizedCreditsLines();
        Assert.Single(credits);
        Assert.Contains("Ruan Matheus Gleydson Correia de Moraes (Ruan Moraes)", credits[0]);

        // 20-player Cross-Platform Lobby (Mobile + PC): blocks PremiumCurrency vehicles, admits Golf GTI (CareerMoney) up to 20 players
        var lobby = new SessionLobbyService("lobby_golf_cup", 2026, "interlagos", OnlineLobbyVehicleClass.CareerCollectionVehicles);

        Assert.False(lobby.TryAdmitPlayer(
            "p_whale", "WhaleDriver", isMobileClient: true, "hyperion_valkyrie_track_pro",
            VehicleOrigin.PremiumCurrency, isOfficialSeasonF1Car: false, out string rejectMsg));
        Assert.Contains("BLOQUEADO", rejectMsg);

        for (int i = 0; i < SessionLobbyService.MaxSimultaneousPlayers; i++)
        {
            Assert.True(lobby.TryAdmitPlayer(
                $"p_{i}", $"Piloto_{i}", isMobileClient: i % 2 == 0, "vw_golf_gti",
                VehicleOrigin.CareerMoney, isOfficialSeasonF1Car: false, out _));
        }
        Assert.Equal(20, lobby.ConnectedPlayers.Count);
        Assert.False(lobby.TryAdmitPlayer(
            "p_21", "Overflow", false, "vw_golf_gti", VehicleOrigin.CareerMoney, false, out _));

        // Deterministic 12-byte NetworkInputPacket wire round-trip + 20-car RaceStateSnapshot capture
        var cmd = new DriverCommandStruct
        {
            SteerMinus1To1 = -0.5f,
            Throttle01 = 0.8f,
            Brake01 = 0.0f,
            ManualClutchDisengage01 = 0.0f,
            AeroLowDragRequested = true,
            OvertakeOrKersHeld = true
        };
        var packet = NetworkInputPacket.FromDriverCommand(tick120Hz: 14_400u, slot: 7, in cmd, requestedGear: 6);
        Span<byte> wire = stackalloc byte[NetworkInputPacket.WireSizeBytes];
        packet.WriteToWire(wire);
        var decoded = NetworkInputPacket.ReadFromWire(wire);
        Assert.Equal(14_400u, decoded.Tick120Hz);
        Assert.Equal((byte)7, decoded.PlayerSlot);
        Assert.Equal((sbyte)6, decoded.RequestedGear);
        Assert.Equal(packet.SteerNormalizedQ15, decoded.SteerNormalizedQ15);

        var golfSpec = SeasonProfiles.GolfGti().BakeToZeroAllocStruct();
        var setup = GarageSetupStruct.CreateDefault(golfSpec);
        var grid20 = new VehiclePhysicsState[20];
        for (int i = 0; i < 20; i++)
            grid20[i] = VehiclePhysicsState.Create(i, 0, golfSpec, i == 0, setup, AssistSettingsStruct.AccessibleMobile);

        var snapshot = RaceStateSnapshot.CaptureDeterministic(14_400u, 2026, "interlagos", grid20);
        Assert.Equal(20, snapshot.Vehicles.Length);
        Assert.Equal(14_400u, snapshot.AuthoritativeTick120Hz);
    }
}
