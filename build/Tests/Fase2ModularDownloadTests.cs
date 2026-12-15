using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using F1Sim.Core;
using F1Sim.ModularDownload;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Streaming;
using F1SimCore.Physics.Weather;
using Xunit;

namespace F1Sim.Tests.CoreGemini;

public sealed class Fase2ModularDownloadTests
{
    private static readonly string DataDir = HistoricalSeasonRepository.ResolveDataDirectory(Program.LocateDataDirectory());

    [Fact]
    public void PcUncappedFullInstall_Vs_Mobile30GbCeilingAndFullGameOfflineOption_IntegrateWithPagedAssetReader()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var pcManager = new MobileModularDownloadManager(PlatformDistributionKind.PcFullInstallation, repo);
        var mobileManager = new MobileModularDownloadManager(PlatformDistributionKind.MobileModular, repo);

        // PC: No 30 GB cap; full installation exceeds 30 GB on disk while PagedAssetReader caps RAM to 8 MiB
        Assert.False(pcManager.IsModularDownloadActive);
        Assert.Null(pcManager.MaxStorageCeilingBytes);
        Assert.True(pcManager.InstalledVerifiedBytes > PagedAssetReader.MobileStorageBytes);

        using var dummyStream = new MemoryStream(new byte[3 * 1024 * 1024]);
        using var pcReader = pcManager.OpenPackPagedReader(dummyStream, leaveOpen: true);
        using var mobileReader = mobileManager.OpenPackPagedReader(dummyStream, leaveOpen: true);
        Assert.True(mobileReader.ReservedPageBytes <= PagedAssetReader.MobileBudgetBytes);
        Assert.True(pcReader.ReservedPageBytes <= PagedAssetReader.DesktopBudgetBytes);

        // Mobile default: only protected base installed initially; "Baixar jogo completo" fits strictly <= 30 GB!
        Assert.True(mobileManager.IsModularDownloadActive);
        Assert.Equal(PagedAssetReader.MobileStorageBytes, mobileManager.MaxStorageCeilingBytes);
        Assert.Equal(MobileModularDownloadManager.ProtectedBaseBytes, mobileManager.InstalledVerifiedBytes);

        mobileManager.SetMobileInstallPreference(MobileInstallPreference.DownloadFullGameOffline, completeImmediately: true);
        Assert.True(mobileManager.InstalledVerifiedBytes <= PagedAssetReader.MobileStorageBytes,
            $"Mobile full offline install {mobileManager.InstalledVerifiedBytes} exceeded 30 GB ceiling!");
        Assert.All(mobileManager.Packages, p => Assert.Equal(ModularPackState.InstalledVerified, p.State));
    }

    [Fact]
    public void CareerBirthDateTrigger_PredictiveNextSeason_And_PreviousSeasonCleanup_PreserveChampionAndPlayerStats()
    {
        var repo = new HistoricalSeasonRepository(DataDir);
        var mobile = new MobileModularDownloadManager(PlatformDistributionKind.MobileModular, repo);

        // 1. Birth date entered (1976-05-12) -> silent debut roll in [1994..1999] starts immediate parallel download!
        int debutYear = mobile.TriggerCareerBirthDateParallelDownload(new DateOnly(1976, 5, 12), silentDeterministicDraw: 2u);
        Assert.Equal(1996, debutYear);
        var pack1996 = mobile.Packages.Single(p => p.PackageId == MobileModularDownloadManager.SeasonPackageId(1996));
        Assert.Equal(ModularPackState.DownloadingInBackground, pack1996.State);

        // Downloads complete while player finishes filling out the remaining 16 character fields
        mobile.AdvanceBackgroundDownloads(1.0f);
        Assert.Equal(ModularPackState.InstalledVerified, pack1996.State);
        Assert.False(mobile.TryRemovePackageSafely(pack1996.PackageId, out _), "Active career season must be protected from accidental deletion.");

        // 2. Predictive pre-download when dismissal risk is imminent on next race
        Assert.True(mobile.EvaluatePredictiveCareerPreDownload(1996, remainingRacesInSeason: 8, imminentDismissalRiskNextRace: true));
        var pack1997 = mobile.Packages.Single(p => p.PackageId == MobileModularDownloadManager.SeasonPackageId(1997));
        Assert.Equal(ModularPackState.DownloadingInBackground, pack1997.State);

        // 3. Advancing from 1996 to 1997 (or Reserve Driver season skip) evicts 1996 heavy pack
        //    while preserving player results (P1..Last), wins, podiums, points, trophies, and 1996 World Champion!
        long freed = mobile.AdvanceCareerSeasonAndEvictOldAssets(
            completedSeasonYear: 1996,
            nextSeasonYear: 1997,
            playerTeamId: "minardi",
            playerFinishingPositions: new[] { 12, 9, 6, 1, 3, 15 },
            wins: 1,
            podiums: 2,
            points: 17f,
            awardsEarned: new[] { "Piloto Revelação 1996" },
            trophyIds: new[] { "trophy_1996_monaco_p1" });

        Assert.True(freed >= MobileModularDownloadManager.MobileSeasonPackBytes);
        Assert.Equal(ModularPackState.RemoteNotInstalled, pack1996.State);

        var summary = Assert.Single(mobile.PreservedSeasonHistory);
        Assert.Equal(1996, summary.SeasonYear);
        Assert.Equal(new[] { 12, 9, 6, 1, 3, 15 }, summary.PlayerRaceFinishingPositions);
        Assert.Equal(1, summary.Wins);
        Assert.Equal(2, summary.Podiums);
        Assert.Equal(17f, summary.Points);
        Assert.Contains("Damon Hill", summary.WorldDriversChampionName);
        Assert.False(summary.FullAiPointsTableRetained);
    }

    [Fact]
    public void StepWizard_DownloadsInBackgroundAcrossSteps_AndWaitsCleanlyOnSlowNetworkWithoutFidelityDowngrade()
    {
        var repo = new HistoricalSeasonRepository(DataDir);

        // Fast network: finishes during Step 1 -> Step 2 -> Step 3 configuration -> immediate launch!
        var fastMobile = new MobileModularDownloadManager(PlatformDistributionKind.MobileModular, repo);
        var fastWizard = new ModularSessionStepWizard(fastMobile, repo);
        fastWizard.Step1SelectHistoricalContent(SessionGameMode.GrandPrix, 1974, "interlagos", "mclaren", backgroundProgressDuringStep1: 0.35f);
        fastWizard.Step2SelectWeather(WeatherCondition.LightDrizzle, backgroundProgressDuringStep2: 0.35f);
        fastWizard.Step3SelectDifficultyAndRules("Dificil", raceLaps: 15, backgroundProgressDuringStep3: 0.35f);
        Assert.Equal(WizardLaunchResolution.ImmediateSessionLaunch, fastWizard.EvaluateLaunchReadiness(out float fastProg));
        Assert.Equal(1f, fastProg, 3);

        // Slow network: only 45% done after Step 3 -> waits cleanly without downgrading graphics or historical fidelity
        var slowMobile = new MobileModularDownloadManager(PlatformDistributionKind.MobileModular, repo);
        var slowWizard = new ModularSessionStepWizard(slowMobile, repo);
        Assert.Throws<InvalidOperationException>(() =>
            slowWizard.Step1SelectHistoricalContent(SessionGameMode.QuickRace, 1950, "interlagos", "alfa"));

        slowWizard.Step1SelectHistoricalContent(SessionGameMode.TimeTrial, 2026, "madring", "cadillac", backgroundProgressDuringStep1: 0.15f);
        slowWizard.Step2SelectWeather(WeatherCondition.Dry, backgroundProgressDuringStep2: 0.15f);
        slowWizard.Step3SelectDifficultyAndRules("Medio", raceLaps: 5, backgroundProgressDuringStep3: 0.10f);

        Assert.Equal(WizardLaunchResolution.CleanWaitForBackgroundDownload, slowWizard.EvaluateLaunchReadiness(out float slowProg));
        Assert.InRange(slowProg, 0.40f, 0.50f);
        Assert.False(slowWizard.GraphicsOrHistoricalFidelityDowngraded);

        slowMobile.AdvanceBackgroundDownloads(1.0f);
        Assert.Equal(WizardLaunchResolution.ImmediateSessionLaunch, slowWizard.EvaluateLaunchReadiness(out _));

        // Verify SHA-256 staging integrity check via PagedAssetReader.VerifyModule
        byte[] payload = Encoding.UTF8.GetBytes("verified-modular-pack-binary");
        byte[] sha = SHA256.HashData(payload);
        using var ms = new MemoryStream(payload);
        Assert.True(slowMobile.CommitVerifiedStagedStream("pkg_season_2026", ms, payload.Length, sha));
    }
}
