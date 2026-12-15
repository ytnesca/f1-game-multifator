using System;
using System.Linq;
using F1Sim.Career;
using F1Sim.Core;
using F1Sim.EconomySocial;
using F1Sim.ModularDownload;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Physics;
using Xunit;

namespace F1Sim.Tests.CoreGemini;

public sealed class Fase3CareerAndSalaryEconomyTests
{
    private static readonly string DataDir = HistoricalSeasonRepository.ResolveDataDirectory(Program.LocateDataDirectory());

    private static PilotCreationBuilder CreateCompletedPilot(
        DateOnly dob,
        uint draw,
        MobileModularDownloadManager? dl = null,
        int permanentNumber = 19)
    {
        var b = new PilotCreationBuilder(dl);
        Assert.Equal(17, PilotCreationBuilder.Ordered17FieldLabelsPtBr.Count);
        Assert.Throws<InvalidOperationException>(() =>
            b.Step2FillRemaining16CustomizationFields(
                "Ayrton", "Silva", "Relâmpago", DriverGender.Male, "Morena", "Angular", "Castanhos",
                "Fortes", "Reto", "Firme", "Curto", "Sem barba", 175, 68, "Firme", "Punho erguido", "Clássico", permanentNumber));

        b.Step1SubmitBirthDate(dob, draw);
        b.Step2FillRemaining16CustomizationFields(
            "Ayrton", "Silva", "Relâmpago", DriverGender.Male, "Morena", "Angular", "Castanhos",
            "Fortes", "Reto", "Firme", "Curto", "Sem barba", 175, 68, "Firme", "Punho erguido", "Clássico", permanentNumber);
        return b;
    }

    [Fact]
    public void CreationRequiresBirthDateFirst_SilentDrawsRespectBounds_AndInverseTeamStrengthFavorsBackmarkers()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var mobile = new MobileModularDownloadManager(PlatformDistributionKind.MobileModular, repo);

        // Example 1 from prompt: born in 1946 + draw=2 (age 20) -> 1966
        var b1946 = CreateCompletedPilot(new DateOnly(1946, 7, 10), draw: 2u, mobile);
        Assert.Equal(1966, b1946.SilentDebutSeasonYear);
        Assert.Equal(20, b1946.SilentDebutAge);

        // Example 2 from prompt: born on 2008-01-29 -> clamped strictly to 2026 (age 18)
        var b2008 = CreateCompletedPilot(new DateOnly(2008, 1, 29), draw: 5u);
        Assert.Equal(2026, b2008.SilentDebutSeasonYear);
        Assert.Equal(18, b2008.SilentDebutAge);

        // Inverse-strength rookie team distribution across 200 deterministic draws in 2026:
        // Backmarkers (P9..P11) must be picked vastly more often than Top-2 (Mercedes/Ferrari)
        int top2Count = 0, back3Count = 0;
        for (uint seed = 1; seed <= 200; seed++)
        {
            var offer = DeepCareerSimulation.GenerateSilentInverseStrengthRookieOffers(repo, 2026, seed)[0];
            if (offer.HistoricalTeamPosition <= 2) top2Count++;
            if (offer.HistoricalTeamPosition >= 9) back3Count++;
        }
        Assert.True(back3Count > top2Count * 4, $"Expected backmarkers >> top2 in rookie draw, got back3={back3Count}, top2={top2Count}");
    }

    [Fact]
    public void LockedDifficultyAllowsFreeAssists_FreePracticeHasRealisticCeiling_AndRolesDifferentiateReserveAndTest()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var mobile = new MobileModularDownloadManager(PlatformDistributionKind.MobileModular, repo);
        var builder = CreateCompletedPilot(new DateOnly(1984, 3, 21), draw: 2u, mobile, permanentNumber: 27); // 2004 debut

        var career = DeepCareerSimulation.StartNewCareer(
            repo,
            builder,
            CareerDifficultyLevel.Hard,
            DrivingAssists.Defaults(mobile: true),
            silentTeamDrawSeed: 777u,
            downloadManager: mobile,
            explicitInitialRole: DriverContractRole.ReserveDriver);

        // Locked difficulty stays Hard while DrivingAssists remain 100% free to toggle
        Assert.Equal(CareerDifficultyLevel.Hard, career.LockedDifficulty);
        career.UpdateFreeDrivingAssists(DrivingAssists.All);
        Assert.True(career.CurrentDrivingAssists.AutomaticBraking);

        // Reserve driver can skip directly to 2005 (cleaning 2004 mobile assets automatically!)
        Assert.True(career.SkipReserveSeasonDirectlyToNextYear(rolloverDrawSeed: 1u, out var offers2005));
        Assert.Equal(2005, career.CurrentSeasonYear);
        Assert.NotEmpty(offers2005);

        // Sign as Test Driver first and run test program
        var testOffer = offers2005.First(o => o.Role == DriverContractRole.TestDriver);
        career.SignContractProposal(testOffer);
        long beforeTestPay = career.LifeAndEconomy.Wallet.Balance;
        career.CompleteTestDriverProgramSession(1.0f);
        Assert.True(career.LifeAndEconomy.Wallet.Balance > beforeTestPay);

        // Now test Free Practice R&D ceiling:
        // (a) Worst car in 2005 (Minardi P10) even after 15 full 100% FP interviews NEVER becomes #1 (caps around ~P5!)
        var minardi2005 = repo.GetSeason(2005).Constructors.OrderBy(c => c.ChampionshipPosition).Last();
        career.SignContractProposal(new CareerContractProposal(
            minardi2005.ConstructorId, minardi2005.ConstructorName, DriverContractRole.Titular, 1,
            120_000, 20_000, minardi2005.ChampionshipPosition, minardi2005.ProportionalPerformanceIndex));

        Assert.Throws<InvalidOperationException>(() =>
            career.CompleteFreePracticeTechnicalInterview(0.85f, FreePracticeTechnicalTopic.Understeer));

        FreePracticeEngineerDebriefResult lastMinardiDebrief = default!;
        for (int fp = 0; fp < 15; fp++)
        {
            lastMinardiDebrief = career.CompleteFreePracticeTechnicalInterview(
                1.0f, (FreePracticeTechnicalTopic)(fp % 6), accurateTelemetryCorrelation: true);
        }
        Assert.True(lastMinardiDebrief.EstimatedNewGridRank >= 5,
            $"Worst car must cap around ~P5, never reach P1; got P{lastMinardiDebrief.EstimatedNewGridRank}");

        // (b) 3rd-best car in 2005 (Ferrari P3) CAN develop to #1 best car of the championship!
        var ferrari2005 = repo.GetSeason(2005).Constructors.Single(c => c.ChampionshipPosition == 3);
        var builderContender = CreateCompletedPilot(new DateOnly(1985, 4, 10), draw: 2u); // 2005
        var contenderCareer = DeepCareerSimulation.StartNewCareer(
            repo, builderContender, CareerDifficultyLevel.Medium, DrivingAssists.All, 12u);
        contenderCareer.SignContractProposal(new CareerContractProposal(
            ferrari2005.ConstructorId, ferrari2005.ConstructorName, DriverContractRole.Titular, 2,
            400_000, 50_000, ferrari2005.ChampionshipPosition, ferrari2005.ProportionalPerformanceIndex));

        FreePracticeEngineerDebriefResult lastContenderDebrief = default!;
        for (int fp = 0; fp < 18; fp++)
        {
            lastContenderDebrief = contenderCareer.CompleteFreePracticeTechnicalInterview(
                1.0f, FreePracticeTechnicalTopic.OverallBalance, accurateTelemetryCorrelation: true);
        }
        Assert.Equal(1, lastContenderDebrief.EstimatedNewGridRank);
    }

    [Fact]
    public void Year1Dismissal_ChampionNumber1Lottery_30SeasonHardCap_ManagersSocialPhonesAndGolfGti_WorkEndToEnd()
    {
        var repo = new HistoricalSeasonRepository(DataDir);

        // 1. Awful Year 1 performance triggers real dismissal & career termination after Year 1;
        //    also verify hiring a Manager in Year 1 is strictly FORBIDDEN!
        var rookieBuilder = CreateCompletedPilot(new DateOnly(1980, 6, 1), draw: 0u); // 1998
        var dismissedCareer = DeepCareerSimulation.StartNewCareer(
            repo, rookieBuilder, CareerDifficultyLevel.Medium, DrivingAssists.All, 99u,
            explicitInitialRole: DriverContractRole.Titular);

        Assert.Throws<InvalidOperationException>(() =>
            dismissedCareer.LifeAndEconomy.HireSpecializedManager("mgr_commercial", dismissedCareer.CurrentCareerYearNumber));

        for (int r = 0; r < 6; r++)
            dismissedCareer.RecordGrandPrixClassification(finishingPosition: 21, remainingRacesInSeason: 10 - r);

        Assert.False(dismissedCareer.ConcludeSeasonAndNegotiate(false, 1u, out _));
        Assert.True(dismissedCareer.IsCareerEnded);

        // 2. Champion #1 lottery, Year 2+ Specialized Managers, Helmet Editor, Clothing,
        //    Social Media (incl. sensual posts + better smartphone boost + buying followers),
        //    Volkswagen Golf GTI purchase (online & Time Trial eligible), and 30-season hard cap!
        var legendBuilder = CreateCompletedPilot(new DateOnly(1950, 2, 15), draw: 0u, permanentNumber: 44); // 1968
        var legendCareer = DeepCareerSimulation.StartNewCareer(
            repo, legendBuilder, CareerDifficultyLevel.Hard, DrivingAssists.Defaults(false), 55u,
            explicitInitialRole: DriverContractRole.Titular);

        legendCareer.RecordGrandPrixClassification(1, 5, "trophy_1968_monza_p1");
        legendCareer.RecordGrandPrixClassification(1, 4, "trophy_1968_monaco_p1");
        Assert.True(legendCareer.ConcludeSeasonAndNegotiate(playerWonWorldDriversChampionship: true, deterministicRolloverSeed: 1u, out var topOffers));
        Assert.Equal(1, legendCareer.ActiveCarNumber); // Seed=1 (odd) -> Champion adopts #1!
        Assert.Contains(topOffers, o => o.DurationSeasons >= 3 && o.HistoricalTeamPosition <= 2);
        legendCareer.SignContractProposal(topOffers[0]);

        // Year 2: now allowed to hire specialized manager + upgrade helmet editor + buy clothes/phone/Golf GTI!
        Assert.Equal(2, legendCareer.CurrentCareerYearNumber);
        var hub = legendCareer.LifeAndEconomy;
        var intelMgr = hub.HireSpecializedManager("mgr_competitiveness_intel", legendCareer.CurrentCareerYearNumber);
        Assert.Equal(ManagerSpecialization.CompetitivenessIntelligence, intelMgr.Specialization);
        Assert.Equal(repo.GetSeason(1970).Constructors[0].ConstructorId,
            hub.PredictNextSeasonDominantConstructor(repo.GetSeason(1970), deterministicRoll01: 0.25f));

        var tier2 = hub.UpgradeHelmetEditorNextTier();
        Assert.Equal(2, tier2.TierLevel);
        hub.PurchaseAndEquipClothing("cloth_monaco_yacht");

        var postBasicPhone = hub.PublishSocialMediaPost(SocialPostType.SensualPublication, "Fim de semana em Mônaco");
        hub.PurchaseSmartphone("phone_ultra_3");
        var postUltraPhone = hub.PublishSocialMediaPost(SocialPostType.SensualPublication, "Ensaio exclusivo pós-vitória");
        Assert.True(postUltraPhone.PhotoQualityScore > postBasicPhone.PhotoQualityScore * 2.0f);
        Assert.True(postUltraPhone.NewFollowersGained > postBasicPhone.NewFollowersGained * 2.0f);

        long followersBeforeBuy = hub.FollowersCount;
        hub.BuyFollowersPackage(10_000, 5_000);
        Assert.Equal(followersBeforeBuy + 10_000, hub.FollowersCount);

        var golf = hub.PurchaseDrivableCollectionVehicle("vw_golf_gti");
        Assert.True(golf.IsFrontWheelDrive);
        Assert.True(golf.AllowedInMultiplayerOnline);
        Assert.Equal("standard_career_vehicles", golf.TimeTrialLeaderboardPool);
        Assert.True(golf.BuildPhysicsSpec().FrontWheelDrive);

        // Advance seasons winning to bypass soft retirement until the 30-season absolute hard cap triggers
        while (!legendCareer.IsCareerEnded)
        {
            legendCareer.RecordGrandPrixClassification(1, 2);
            legendCareer.ConcludeSeasonAndNegotiate(playerWonWorldDriversChampionship: true, deterministicRolloverSeed: 2u, out _);
        }
        Assert.Equal(DeepCareerSimulation.MaxCareerSeasonsHardCeiling, legendCareer.CompletedSeasonsCount);
    }
}
