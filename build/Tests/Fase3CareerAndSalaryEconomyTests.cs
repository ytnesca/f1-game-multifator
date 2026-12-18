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

    [Fact]
    public void CareerReliabilityPool_PersistsWearAndDnf_AppliesEraGridPenalties_AndResetsOnSeasonRollover()
    {
        var repo = new HistoricalSeasonRepository(DataDir);

        // 1. Modern era (2025 debut): wear accumulates across GPs, mechanical DNF awards 0 pts without triggering pure-slowness auto-dismissal,
        //    replacing worn/failed parts resets wear and computes +10/+5 grid penalties beyond quota, and season rollover resets the pool.
        var modernBuilder = CreateCompletedPilot(new DateOnly(2005, 5, 14), draw: 2u, permanentNumber: 27); // 2025
        Assert.Equal(2025, modernBuilder.SilentDebutSeasonYear);
        var career = DeepCareerSimulation.StartNewCareer(
            repo, modernBuilder, CareerDifficultyLevel.Hard, DrivingAssists.Defaults(false), 11u,
            explicitInitialRole: DriverContractRole.Titular);

        var eraCatalog = F1SimCore.Physics.Config.EraCatalog.LoadFromFile(
            System.IO.Path.Combine(DataDir, "eras", "eras_1950_2026.json"));
        var carSpec = repo.BuildAnnualConstructorCarConfig(eraCatalog, 2025, career.CurrentConstructorId).BakeToZeroAllocStruct();
        var setup = F1SimCore.Physics.Config.GarageSetupStruct.CreateDefault(carSpec);

        // Race 1: Apply initial pool, accumulate real wear across all 8 components, finish P4 (12 pts)
        var gp1Car = VehiclePhysicsState.Create(carId: 7, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);
        career.PowertrainPool.CarId = 7;
        career.PowertrainPool.FailureSeed = 0xCAFE_2025u;
        career.ApplyPersistedComponentsToCar(ref gp1Car);

        gp1Car.FailureTick = 14_400u;
        gp1Car.Components.IceWear01 = 0.34f;
        gp1Car.Components.TurboWear01 = 0.28f;
        gp1Car.Components.MguKWear01 = 0.22f;
        gp1Car.Components.MguHWear01 = 0.19f;
        gp1Car.Components.BatteryWear01 = 0.16f;
        gp1Car.Components.GearboxWear01 = 0.31f;
        gp1Car.Components.HydraulicsWear01 = 0.21f;
        gp1Car.Components.RadiatorWear01 = 0.14f;
        gp1Car.Powertrain.CoolantTempC = 109.5f;
        gp1Car.Damage.FrontWingLeftDamage01 = 0.25f;

        // Mid-session save/resume snapshot preserves Damage + Powertrain + Components + Seed/Tick
        career.CaptureSessionReliabilitySnapshot(in gp1Car);
        var resumedCar = VehiclePhysicsState.Create(carId: 0, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);
        career.ApplyPersistedComponentsToCar(ref resumedCar, resumeMidSession: true);
        Assert.Equal(7, resumedCar.CarId);
        Assert.Equal(0xCAFE_2025u, resumedCar.FailureSeed);
        Assert.Equal(14_400u, resumedCar.FailureTick);
        Assert.Equal(0.34f, resumedCar.Components.IceWear01, 4);
        Assert.Equal(0.25f, resumedCar.Damage.FrontWingLeftDamage01, 4);
        Assert.Equal(109.5f, resumedCar.Powertrain.CoolantTempC, 3);

        career.RecordGrandPrixClassification(finishingPosition: 4, remainingRacesInSeason: 20, in gp1Car);
        Assert.Equal(12f, career.CurrentSeasonPoints);
        Assert.Equal(0, career.CurrentSeasonDnfs);

        // Race 2: ApplyPersistedComponentsToCar restores GP1 wear + seed + carId + tick; then engine blows terminally (DNF)
        var gp2Car = VehiclePhysicsState.Create(carId: 0, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);
        career.ApplyPersistedComponentsToCar(ref gp2Car);
        Assert.Equal(7, gp2Car.CarId);
        Assert.Equal(0xCAFE_2025u, gp2Car.FailureSeed);
        Assert.Equal(14_400u, gp2Car.FailureTick);
        Assert.Equal(0.34f, gp2Car.Components.IceWear01, 4);
        Assert.Equal(0.31f, gp2Car.Components.GearboxWear01, 4);
        Assert.Equal(0.14f, gp2Car.Components.RadiatorWear01, 4);

        gp2Car.FailureTick = 28_800u;
        gp2Car.Components.IceWear01 = 1.0f;
        gp2Car.Components.GearboxWear01 = 0.62f;
        gp2Car.Components.ActiveFailureFlags |= MechanicalFailureFlags.IceBlownTerminal;
        gp2Car.IsRetiredDnf = true;
        gp2Car.FailureSeverity01 = 1.0f;

        career.RecordGrandPrixClassification(finishingPosition: 1, remainingRacesInSeason: 19, in gp2Car, trophyIdIfPodium: "invalid_dnf_trophy");
        Assert.Equal(1, career.CurrentSeasonDnfs);
        Assert.Equal(1, career.CurrentSeasonMechanicalDnfs);
        Assert.Equal(12f, career.CurrentSeasonPoints); // DNF grants 0 points
        Assert.Equal(0, career.CurrentSeasonWins);
        Assert.Equal(0, career.CurrentSeasonPodiums);
        Assert.True(career.CurrentSeasonReliabilityImpactScore >= 1.0f);
        Assert.Equal(0.62f, career.PowertrainPool.Components.GearboxWear01, 4);
        Assert.Equal(1.0f, career.PowertrainPool.Components.IceWear01, 4);
        Assert.False(career.ImminentDismissalRiskNextRace);

        // Repeated mechanical DNFs via explicit ComponentHealthState overload never fabricate pure-slowness P21 pace dismissal
        for (int i = 0; i < 4; i++)
        {
            var dnfComponents = new ComponentHealthState
            {
                IceWear01 = 0.05f,
                HydraulicsWear01 = 0.10f,
                ActiveFailureFlags = MechanicalFailureFlags.HydraulicSteeringHeavy
            };
            career.RecordGrandPrixClassification(
                finishingPosition: 20,
                remainingRacesInSeason: 15 - i,
                in dnfComponents,
                isRetiredDnf: true,
                failureSeverity01: 0.75f);
        }
        Assert.Equal(5, career.CurrentSeasonDnfs);
        Assert.False(career.ImminentDismissalRiskNextRace);
        Assert.True(career.PowertrainPool.Components.HydraulicsWear01 > 0.55f);

        // Component replacement in 2025 (ICE quota = 4, Gearbox quota = 4):
        // Units #2, #3, #4 within quota => 0 grid penalty; ICE wear & IceBlownTerminal reset to 0!
        var ice2 = career.ReplacePowertrainComponent(PowertrainPoolComponentKind.Ice);
        Assert.Equal(0, ice2.GridPenaltyPositions);
        Assert.False(ice2.ExceededSeasonPoolQuota);
        Assert.Equal(0f, career.PowertrainPool.Components.IceWear01);
        Assert.False(career.PowertrainPool.Components.Has(MechanicalFailureFlags.IceBlownTerminal));

        Assert.Equal(0, career.ReplacePowertrainComponent(PowertrainPoolComponentKind.Ice).GridPenaltyPositions); // #3
        Assert.Equal(0, career.ReplacePowertrainComponent(PowertrainPoolComponentKind.Ice).GridPenaltyPositions); // #4
        var ice5 = career.ReplacePowertrainComponent(PowertrainPoolComponentKind.Ice); // #5 -> 1st excess = +10
        Assert.True(ice5.ExceededSeasonPoolQuota);
        Assert.Equal(10, ice5.GridPenaltyPositions);
        var ice6 = career.ReplacePowertrainComponent(PowertrainPoolComponentKind.Ice); // #6 -> subsequent excess = +5
        Assert.True(ice6.ExceededSeasonPoolQuota);
        Assert.Equal(5, ice6.GridPenaltyPositions);
        Assert.Equal(15, career.PowertrainPool.PendingNextRaceGridPenaltyPositions);

        // Applying persisted components to Race 3 car restores fresh ICE (wear 0, not DNF) while keeping worn gearbox
        var gp3Car = VehiclePhysicsState.Create(carId: 0, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);
        career.ApplyPersistedComponentsToCar(ref gp3Car);
        Assert.Equal(0f, gp3Car.Components.IceWear01);
        Assert.False(gp3Car.IsRetiredDnf);
        Assert.Equal(0.62f, gp3Car.Components.GearboxWear01, 4);

        // Season rollover (2025 -> 2026) resets PowertrainPool, units used, grid penalties, and DNF counters
        Assert.True(career.ConcludeSeasonAndNegotiate(false, 3u, out _));
        Assert.Equal(2026, career.CurrentSeasonYear);
        Assert.Equal(0, career.CurrentSeasonDnfs);
        Assert.Equal(0, career.CurrentSeasonMechanicalDnfs);
        Assert.Equal(0f, career.CurrentSeasonReliabilityImpactScore);
        Assert.Equal(0f, career.PowertrainPool.Components.GearboxWear01);
        Assert.Equal(0u, career.PowertrainPool.FailureTick);
        Assert.Equal(0, career.PowertrainPool.PendingNextRaceGridPenaltyPositions);
        Assert.Equal(1, career.PowertrainPool.UnitsUsedThisSeason[PowertrainPoolComponentKind.Ice]);

        // 2. Pre-2004 classic era (e.g. 1988): unlimited pool => 0 grid penalty even after 6 engine changes
        var classicBuilder = CreateCompletedPilot(new DateOnly(1968, 3, 21), draw: 2u, permanentNumber: 12); // 1988
        Assert.Equal(1988, classicBuilder.SilentDebutSeasonYear);
        var classicCareer = DeepCareerSimulation.StartNewCareer(
            repo, classicBuilder, CareerDifficultyLevel.Hard, DrivingAssists.Defaults(false), 7u,
            explicitInitialRole: DriverContractRole.Titular);
        for (int swap = 0; swap < 6; swap++)
        {
            var r = classicCareer.ReplacePowertrainComponent(PowertrainPoolComponentKind.Ice);
            Assert.Equal(0, r.GridPenaltyPositions);
            Assert.False(r.ExceededSeasonPoolQuota);
        }
        Assert.Equal(0, classicCareer.PowertrainPool.PendingNextRaceGridPenaltyPositions);
    }

    [Fact]
    public void CareerMidSessionResume_RestoresPitStopCompoundFuelAndFourWheels_AndTryRequestCareerPitStop()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var builder = CreateCompletedPilot(new DateOnly(2005, 7, 19), draw: 2u, permanentNumber: 33); // 2025
        var career = DeepCareerSimulation.StartNewCareer(
            repo, builder, CareerDifficultyLevel.Hard, DrivingAssists.Defaults(false), 19u,
            explicitInitialRole: DriverContractRole.Titular);

        var eraCatalog = F1SimCore.Physics.Config.EraCatalog.LoadFromFile(
            System.IO.Path.Combine(DataDir, "eras", "eras_1950_2026.json"));
        var carSpec = repo.BuildAnnualConstructorCarConfig(eraCatalog, 2025, career.CurrentConstructorId).BakeToZeroAllocStruct();
        var setup = F1SimCore.Physics.Config.GarageSetupStruct.CreateDefault(carSpec);

        var carA = VehiclePhysicsState.Create(carId: 4, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);
        var carB = VehiclePhysicsState.Create(carId: 4, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);

        // 1. TryRequestCareerPitStop delegates to PitStopExecutionSystem.TryRequestStop with deterministic seed
        var validOrder = new F1SimCore.Physics.Contracts.PitStopOrderStruct
        {
            NextCompound = F1SimCore.Physics.Config.TireCompoundType.Hard,
            FrontWingAngleDelta = 0.05f,
            RefuelTargetKg = 0f,
            RepairFrontWing = true
        };
        Assert.True(career.TryRequestCareerPitStop(ref carA, in carSpec, in validOrder, humanErrorProbability01: 0.04f));
        Assert.True(career.TryRequestCareerPitStop(ref carB, in carSpec, in validOrder, humanErrorProbability01: 0.04f));
        Assert.True(carA.PitStop.Requested);
        Assert.Equal(F1SimCore.Physics.Config.TireCompoundType.Hard, carA.PitStop.Order.NextCompound);
        Assert.Equal(carA.PitStop.DeterministicSeed, carB.PitStop.DeterministicSeed);

        // Advancing PitStopsCompleted produces a distinct deterministic seed
        var carC = VehiclePhysicsState.Create(carId: 4, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);
        carC.PitStop.PitStopsCompleted = 1;
        Assert.True(career.TryRequestCareerPitStop(ref carC, in carSpec, in validOrder, humanErrorProbability01: 0.04f));
        Assert.NotEqual(carA.PitStop.DeterministicSeed, carC.PitStop.DeterministicSeed);

        // Illegal compound rejected cleanly
        var illegalOrder = new F1SimCore.Physics.Contracts.PitStopOrderStruct
        {
            NextCompound = F1SimCore.Physics.Config.TireCompoundType.HistoricalBiasPly
        };
        var carIllegal = VehiclePhysicsState.Create(carId: 4, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);
        Assert.False(career.TryRequestCareerPitStop(ref carIllegal, in carSpec, in illegalOrder));

        // 2. Capture mid-session snapshot with active pit stop, compound, fuel load, component wear, and 4 distinct wheels
        carA.Components.IceWear01 = 0.29f;
        carA.Setup.Compound = F1SimCore.Physics.Config.TireCompoundType.Medium;
        carA.Setup.FuelLoadKg = 46.5f;
        carA.Setup.BrakeTireDuctOpening01 = 0.78f;
        carA.PitStop.Phase = PitStopPhase.Servicing;
        carA.PitStop.RemainingStationarySec = 1.85f;
        carA.PitStop.PitStopsCompleted = 2;

        for (int i = 0; i < 4; i++)
        {
            ref var w = ref carA.Wheels[i];
            w.Wear01 = 0.30f + i * 0.07f;
            w.FlatSpot01 = 0.04f + i * 0.02f;
            w.Marbles01 = 0.11f + i * 0.03f;
            w.Graining01 = 0.18f + i * 0.04f;
            w.Blistering01 = 0.12f + i * 0.05f;
            w.SurfaceTempC = 96.0f + i * 2.5f;
            w.CarcassTempC = 89.0f + i * 1.8f;
        }

        career.CaptureSessionReliabilitySnapshot(in carA);
        Assert.Equal(4, career.PowertrainPool.LastSessionWheels.Count);
        Assert.Equal(F1SimCore.Physics.Config.TireCompoundType.Medium, career.PowertrainPool.LastSessionTireCompound);
        Assert.Equal(46.5f, career.PowertrainPool.LastSessionFuelLoadKg, 3);
        Assert.Equal(0.78f, career.PowertrainPool.LastSessionBrakeTireDuctOpening01, 3);
        Assert.Equal(PitStopPhase.Servicing, career.PowertrainPool.LastSessionPitStop.Phase);

        // Resume mid-session restores pit stop, compound, fuel, brake/tire duct opening, and all 7 tire fields across all 4 wheels
        var resumed = VehiclePhysicsState.Create(carId: 0, eraIndex: 10, carSpec, true, setup, AssistSettingsStruct.ProAuthentic);
        career.ApplyPersistedComponentsToCar(ref resumed, resumeMidSession: true);
        Assert.Equal(PitStopPhase.Servicing, resumed.PitStop.Phase);
        Assert.Equal(1.85f, resumed.PitStop.RemainingStationarySec, 3);
        Assert.Equal(2, resumed.PitStop.PitStopsCompleted);
        Assert.Equal(F1SimCore.Physics.Config.TireCompoundType.Medium, resumed.Setup.Compound);
        Assert.Equal(46.5f, resumed.Setup.FuelLoadKg, 3);
        Assert.Equal(0.78f, resumed.Setup.BrakeTireDuctOpening01, 3);
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(0.30f + i * 0.07f, resumed.Wheels[i].Wear01, 4);
            Assert.Equal(0.04f + i * 0.02f, resumed.Wheels[i].FlatSpot01, 4);
            Assert.Equal(0.11f + i * 0.03f, resumed.Wheels[i].Marbles01, 4);
            Assert.Equal(0.18f + i * 0.04f, resumed.Wheels[i].Graining01, 4);
            Assert.Equal(0.12f + i * 0.05f, resumed.Wheels[i].Blistering01, 4);
            Assert.Equal(96.0f + i * 2.5f, resumed.Wheels[i].SurfaceTempC, 3);
            Assert.Equal(89.0f + i * 1.8f, resumed.Wheels[i].CarcassTempC, 3);
        }

        // 3. Starting a fresh GP (resumeMidSession: false) zeroes car.PitStop while preserving accumulated component wear
        var nextGpCar = resumed;
        career.ApplyPersistedComponentsToCar(ref nextGpCar, resumeMidSession: false);
        Assert.Equal(PitStopPhase.None, nextGpCar.PitStop.Phase);
        Assert.Equal(0, nextGpCar.PitStop.PitStopsCompleted);
        Assert.False(nextGpCar.PitStop.Requested);
        Assert.Equal(0.29f, nextGpCar.Components.IceWear01, 4);

        // 4. Season rollover resets persisted pit stop, fuel, brake/tire duct opening, and 4-wheel tire snapshots
        Assert.True(career.ConcludeSeasonAndNegotiate(false, 5u, out _));
        Assert.Equal(PitStopPhase.None, career.PowertrainPool.LastSessionPitStop.Phase);
        Assert.Equal(0, career.PowertrainPool.LastSessionPitStop.PitStopsCompleted);
        Assert.Equal(0f, career.PowertrainPool.LastSessionFuelLoadKg);
        Assert.Equal(0.5f, career.PowertrainPool.LastSessionBrakeTireDuctOpening01, 3);
        Assert.All(career.PowertrainPool.LastSessionWheels, w =>
        {
            Assert.Equal(0f, w.Wear01);
            Assert.Equal(0f, w.Graining01);
            Assert.Equal(0f, w.Blistering01);
        });
    }
}
