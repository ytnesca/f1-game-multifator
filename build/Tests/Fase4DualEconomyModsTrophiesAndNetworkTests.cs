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

        // Lote 3: Strict 10/10 parity of team-merit reward vehicles across:
        // (1) OfficialConstructorGiftCatalog, (2) schemas/art_manifest.json -> team_merit_reward_vehicles, (3) data/seasons/*.json
        var expected10 = new (string VehicleId, string ConstructorId, int OriginYear, int MinAwardSeason)[]
        {
            ("alfa_158_1950", "alfa", 1950, 1951),
            ("lotus_79_1978", "team_lotus", 1978, 1979),
            ("mclaren_mp4_4_1988", "mclaren", 1988, 1989),
            ("williams_fw14b_1992", "williams", 1992, 1993),
            ("benetton_b195_1995", "benetton", 1995, 1996),
            ("ferrari_f2004_2004", "ferrari", 2004, 2005),
            ("renault_r25_2005", "renault", 2005, 2006),
            ("brawn_bgp001_2009", "brawn", 2009, 2010),
            ("mercedes_w11_2020", "mercedes", 2020, 2021),
            ("red_bull_rb19_2023", "red_bull", 2023, 2024)
        };

        // 1. OfficialConstructorGiftCatalog == exact 10
        Assert.Equal(10, TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog.Count);
        foreach (var exp in expected10)
        {
            var cat = Assert.Single(TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog,
                x => x.GiftCarId.Equals(exp.VehicleId, StringComparison.Ordinal));
            Assert.False(cat.GiftCarId.StartsWith("gift_", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(exp.ConstructorId, cat.RequiredConstructorId);
            Assert.Equal(exp.OriginYear, cat.ModelOriginYear);
            Assert.Equal(exp.MinAwardSeason, cat.MinAwardSeason);

            // Runtime boundary rule: denied at OriginYear, granted at MinAwardSeason with valid team & merit
            Assert.False(collection.TryEvaluateAndGrantTeamGiftCar(
                exp.VehicleId, exp.ConstructorId, exp.OriginYear, false, 2, 5, true, out _, out _));
            Assert.True(collection.TryEvaluateAndGrantTeamGiftCar(
                exp.VehicleId, exp.ConstructorId, exp.MinAwardSeason, false, 2, 5, true, out var awarded, out _));
            Assert.NotNull(awarded);
            Assert.Equal(exp.VehicleId, awarded!.GiftCarId);
        }

        // 2. schemas/art_manifest.json -> team_merit_reward_vehicles == exact 10
        using var artDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepoRoot, "schemas", "art_manifest.json")));
        var artRewards = artDoc.RootElement
            .GetProperty("collection_and_exclusive_vehicles")
            .GetProperty("team_merit_reward_vehicles")
            .EnumerateArray()
            .ToList();
        Assert.Equal(10, artRewards.Count);
        foreach (var exp in expected10)
        {
            var node = Assert.Single(artRewards, n => n.GetProperty("vehicle_id").GetString() == exp.VehicleId);
            Assert.Equal(exp.ConstructorId, node.GetProperty("required_constructor_id").GetString());
            Assert.Equal(exp.OriginYear, node.GetProperty("model_origin_year").GetInt32());
            Assert.Equal(exp.MinAwardSeason, node.GetProperty("min_award_season").GetInt32());
            Assert.True(node.GetProperty("requires_merit").GetBoolean());
        }

        // 3. data/seasons/*.json boundary parity (originYear => null, minAwardSeason => canonical ID when team raced)
        foreach (var exp in expected10)
        {
            var originCtor = repo.GetSeason(exp.OriginYear).Constructors
                .Single(c => c.ConstructorId.Equals(exp.ConstructorId, StringComparison.Ordinal));
            Assert.Null(originCtor.MeritGiftCar);

            var nextCtor = repo.GetSeason(exp.MinAwardSeason).Constructors
                .FirstOrDefault(c => c.ConstructorId.Equals(exp.ConstructorId, StringComparison.Ordinal));
            if (nextCtor is not null)
            {
                Assert.NotNull(nextCtor.MeritGiftCar);
                Assert.Equal(exp.VehicleId, nextCtor.MeritGiftCar!.GiftCarId);
                Assert.Equal(exp.OriginYear, nextCtor.MeritGiftCar.ModelOriginYear);
                Assert.Equal(exp.MinAwardSeason, nextCtor.MeritGiftCar.MinAwardSeason);
                Assert.Equal(exp.ConstructorId, nextCtor.MeritGiftCar.EligibleConstructorId);
            }
        }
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

        // Lote 3: Explicit absence of fixed typos across schemas/ui_screens.json and schemas/art_manifest.json
        string uiSchemaText = File.ReadAllText(Path.Combine(RepoRoot, "schemas", "ui_screens.json"));
        foreach (string typo in new[] { " Creditos Premium", "salarios", "patrocinios", "conversao", "Opcoes", "Trofeus", "premiacoes", "Assistencias" })
            Assert.DoesNotContain(typo, uiSchemaText, StringComparison.Ordinal);
        foreach (string accented in new[] { "Créditos Premium", "salários", "patrocínios", "conversão", "Opções", "Troféus", "premiações", "Assistências" })
            Assert.Contains(accented, uiSchemaText, StringComparison.Ordinal);

        string artSchemaText = File.ReadAllText(Path.Combine(RepoRoot, "schemas", "art_manifest.json"));
        Assert.DoesNotContain("present_ as empty locator", artSchemaText, StringComparison.Ordinal);
        Assert.Contains("present as empty locator", artSchemaText, StringComparison.Ordinal);
        Assert.DoesNotContain("gift_", artSchemaText, StringComparison.Ordinal);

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

    [Fact]
    public void TeamGiftDelegation_MatchesCanClaimTeamGiftCar_AndSnapshotReplicatesDamagePartsAndFailures()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var collection = new TrophiesAndTeamGiftCollectionService(repo);

        // 1. All 10 canonical reward vehicles delegate identically to CompetitionPolicy.CanClaimTeamGiftCar
        Assert.Equal(10, TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog.Count);
        foreach (var entry in TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog)
        {
            string wrongTeam = entry.RequiredConstructorId == "ferrari" ? "mercedes" : "ferrari";

            var cases = new (string DriverTeam, int SeasonYear, bool Dismissed, int Wins, bool Title)[]
            {
                (entry.RequiredConstructorId, entry.ModelOriginYear, false, 5, true),       // Origin year -> denied
                (entry.RequiredConstructorId, entry.MinAwardSeason, false, 5, true),        // Valid -> granted
                (wrongTeam, entry.MinAwardSeason, false, 5, true),                          // Wrong constructor -> denied
                (entry.RequiredConstructorId, entry.MinAwardSeason, true, 5, true),         // Dismissed -> denied
                (entry.RequiredConstructorId, entry.MinAwardSeason, false, 0, false),       // No merit -> denied
                (entry.RequiredConstructorId, 2027, false, 5, true)                         // Beyond 2026 -> denied
            };

            foreach (var c in cases)
            {
                bool hasMerit = !c.Dismissed && (c.Title || c.Wins >= 3);
                bool policyExpected = CompetitionPolicy.CanClaimTeamGiftCar(
                    entry.RequiredConstructorId,
                    c.DriverTeam,
                    entry.ModelOriginYear,
                    c.SeasonYear,
                    hasMerit);

                bool granted = collection.TryEvaluateAndGrantTeamGiftCar(
                    entry.GiftCarId,
                    c.DriverTeam,
                    c.SeasonYear,
                    c.Dismissed,
                    seasonsCompletedWithTeam: 2,
                    winsWithTeam: c.Wins,
                    wonWorldTitleWithTeam: c.Title,
                    out var record,
                    out string denialReason);

                Assert.Equal(policyExpected, granted);
                if (granted)
                {
                    Assert.NotNull(record);
                    Assert.Equal(entry.GiftCarId, record!.GiftCarId);
                    Assert.True(string.IsNullOrEmpty(denialReason));
                }
                else
                {
                    Assert.Null(record);
                    Assert.False(string.IsNullOrWhiteSpace(denialReason));
                }
            }
        }

        // 2. ReplicatedVehiclePose keeps Pack = 1 sequential layout and RaceStateSnapshot replicates damage, detached parts, failures, DNF, and debris burst
        var layoutAttr = typeof(ReplicatedVehiclePose).StructLayoutAttribute;
        Assert.NotNull(layoutAttr);
        Assert.Equal(System.Runtime.InteropServices.LayoutKind.Sequential, layoutAttr!.Value);
        Assert.Equal(1, layoutAttr.Pack);

        var spec = SeasonProfiles.GolfGti().BakeToZeroAllocStruct();
        var setup = GarageSetupStruct.CreateDefault(spec);
        var grid = new VehiclePhysicsState[2];
        grid[0] = VehiclePhysicsState.Create(0, 0, spec, true, setup, AssistSettingsStruct.ProAuthentic);
        grid[1] = VehiclePhysicsState.Create(1, 0, spec, false, setup, AssistSettingsStruct.ProAuthentic);

        grid[0].CollisionDamage01 = 0.72f;
        grid[0].Damage.FrontWingDetached = true;
        grid[0].Damage.RearWingDetached = true;
        grid[0].Damage.WheelDetachedMask = 0b0101; // FL (bit 0) + RL (bit 2) -> bits 2 & 4 in BrokenPartsFlags
        grid[0].Damage.DebrisBurstCounter = 4;
        grid[0].Components.ActiveFailureFlags = MechanicalFailureFlags.IceBlownTerminal | MechanicalFailureFlags.RadiatorLeak;
        grid[0].IsRetiredDnf = true;

        var snapshot = RaceStateSnapshot.CaptureDeterministic(tick120Hz: 7_200u, seasonYear: 2026, circuitId: "monza", grid);
        Assert.Equal(2, snapshot.Vehicles.Length);

        var damaged = snapshot.Vehicles[0];
        Assert.Equal(0.72f, damaged.CollisionDamage01, 4);
        byte expectedBrokenMask = (byte)((1 << 0) | (1 << 1) | (0b0101 << 2)); // 0x17
        Assert.Equal(expectedBrokenMask, damaged.BrokenPartsFlags);
        Assert.Equal((uint)(MechanicalFailureFlags.IceBlownTerminal | MechanicalFailureFlags.RadiatorLeak), damaged.ActiveFailureFlags);
        Assert.Equal((byte)1, damaged.IsRetiredDnf);
        Assert.Equal(4, damaged.DebrisBurstCounter);

        var healthy = snapshot.Vehicles[1];
        Assert.Equal(0f, healthy.CollisionDamage01);
        Assert.Equal((byte)0, healthy.BrokenPartsFlags);
        Assert.Equal(0u, healthy.ActiveFailureFlags);
        Assert.Equal((byte)0, healthy.IsRetiredDnf);
        Assert.Equal(0, healthy.DebrisBurstCounter);
    }

    [Fact]
    public void SnapshotReplicatesPitStopAndCompound_AndSchemasDocumentTireSuppliers()
    {
        // 1. RaceStateSnapshot replicates PitStopPhase, ActiveTireCompound, and saturated PitStopsCompleted (0..255)
        var layoutAttr = typeof(ReplicatedVehiclePose).StructLayoutAttribute;
        Assert.NotNull(layoutAttr);
        Assert.Equal(System.Runtime.InteropServices.LayoutKind.Sequential, layoutAttr!.Value);
        Assert.Equal(1, layoutAttr.Pack);

        var spec = SeasonProfiles.GolfGti().BakeToZeroAllocStruct();
        var setup = GarageSetupStruct.CreateDefault(spec);
        var grid = new VehiclePhysicsState[3];
        for (int i = 0; i < 3; i++)
            grid[i] = VehiclePhysicsState.Create(i, 0, spec, i == 0, setup, AssistSettingsStruct.ProAuthentic);

        grid[0].PitStop.Phase = PitStopPhase.Servicing;
        grid[0].Setup.Compound = TireCompoundType.Intermediate;
        grid[0].PitStop.PitStopsCompleted = 2;

        grid[1].PitStop.Phase = PitStopPhase.ExitingLane;
        grid[1].Setup.Compound = TireCompoundType.Hard;
        grid[1].PitStop.PitStopsCompleted = 310; // saturates cleanly to 255

        grid[2].PitStop.Phase = PitStopPhase.None;
        grid[2].Setup.Compound = TireCompoundType.Soft;
        grid[2].PitStop.PitStopsCompleted = -3; // clamps cleanly to 0

        var snap = RaceStateSnapshot.CaptureDeterministic(tick120Hz: 9_600u, seasonYear: 2026, circuitId: "interlagos", grid);
        Assert.Equal(3, snap.Vehicles.Length);

        Assert.Equal((byte)PitStopPhase.Servicing, snap.Vehicles[0].PitStopPhase);
        Assert.Equal((byte)TireCompoundType.Intermediate, snap.Vehicles[0].ActiveTireCompound);
        Assert.Equal((byte)2, snap.Vehicles[0].PitStopsCompleted);

        Assert.Equal((byte)PitStopPhase.ExitingLane, snap.Vehicles[1].PitStopPhase);
        Assert.Equal((byte)TireCompoundType.Hard, snap.Vehicles[1].ActiveTireCompound);
        Assert.Equal((byte)255, snap.Vehicles[1].PitStopsCompleted);

        Assert.Equal((byte)PitStopPhase.None, snap.Vehicles[2].PitStopPhase);
        Assert.Equal((byte)TireCompoundType.Soft, snap.Vehicles[2].ActiveTireCompound);
        Assert.Equal((byte)0, snap.Vehicles[2].PitStopsCompleted);

        // 2. Verify schemas/physics_contract.json and schemas/art_manifest.json document the 9 tire brands + thermal contract for Claude
        string[] canonical9 =
        {
            "Pirelli", "Goodyear", "Bridgestone", "Michelin",
            "Dunlop", "Firestone", "Englebert", "Continental", "Avon"
        };

        using var physicsDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepoRoot, "schemas", "physics_contract.json")));
        var thermalContract = physicsDoc.RootElement.GetProperty("tire_supplier_and_thermal_profile_contract");
        var physBrands = thermalContract.GetProperty("canonical_tire_suppliers").EnumerateArray().Select(e => e.GetString()).ToHashSet(StringComparer.Ordinal);
        foreach (string brand in canonical9)
            Assert.Contains(brand, physBrands);

        using var artDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepoRoot, "schemas", "art_manifest.json")));
        var sidewallBrands = artDoc.RootElement
            .GetProperty("tire_sidewall_brand_catalog")
            .GetProperty("brands")
            .EnumerateArray()
            .Select(b => b.GetProperty("display_name").GetString())
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(9, sidewallBrands.Count);
        foreach (string brand in canonical9)
            Assert.Contains(brand, sidewallBrands);

        // 3. Verify ReplicatedVehiclePose.TireSupplier replication via EraBakedConfig[] and SessionLobbyService
        var repo = new HistoricalSeasonRepository(DataDir);
        var eras2004Mixed = new[]
        {
            repo.BuildAnnualProportionalCarConfig(2004, "ferrari").BakeToZeroAllocStruct(),  // Bridgestone
            repo.BuildAnnualProportionalCarConfig(2004, "mclaren").BakeToZeroAllocStruct(),  // Michelin
            repo.BuildAnnualProportionalCarConfig(1988, "mclaren").BakeToZeroAllocStruct()   // Goodyear
        };
        var eraSnap = RaceStateSnapshot.CaptureDeterministic(
            tick120Hz: 9_720u,
            seasonYear: 2004,
            circuitId: "monza",
            grid,
            eras2004Mixed);
        Assert.Equal((byte)TireSupplierType.Bridgestone, eraSnap.Vehicles[0].TireSupplier);
        Assert.Equal((byte)TireSupplierType.Michelin, eraSnap.Vehicles[1].TireSupplier);
        Assert.Equal((byte)TireSupplierType.Goodyear, eraSnap.Vehicles[2].TireSupplier);

        // Lobby session supplier propagation (e.g., 2025 Pirelli + 2004 Bridgestone/Michelin)
        var f1Lobby = new SessionLobbyService("lobby_tire_war_2004", 2004, "spa", OnlineLobbyVehicleClass.HistoricalOrModernF1Grid);
        Assert.True(f1Lobby.TryAdmitPlayer("p0", "Schumi", false, "f1_2004_ferrari", VehicleOrigin.CareerMoney, true, out _, TireSupplierType.Bridgestone));
        Assert.True(f1Lobby.TryAdmitPlayer("p1", "Kimi", true, "f1_2004_mclaren", VehicleOrigin.CareerMoney, true, out _, TireSupplierType.Michelin));
        Assert.True(f1Lobby.TryAdmitPlayer("p2", "Lando", false, "f1_2025_mclaren", VehicleOrigin.CareerMoney, true, out _, TireSupplierType.Pirelli));

        var lobbySnap = RaceStateSnapshot.CaptureDeterministic(
            tick120Hz: 9_840u,
            seasonYear: 2004,
            circuitId: "spa",
            grid,
            f1Lobby.GetLobbyTireSuppliers());
        Assert.Equal((byte)TireSupplierType.Bridgestone, lobbySnap.Vehicles[0].TireSupplier);
        Assert.Equal((byte)TireSupplierType.Michelin, lobbySnap.Vehicles[1].TireSupplier);
        Assert.Equal((byte)TireSupplierType.Pirelli, lobbySnap.Vehicles[2].TireSupplier);
        Assert.Equal((byte)TireSupplierType.Generic, snap.Vehicles[0].TireSupplier); // default 4-arg overload
    }
}
