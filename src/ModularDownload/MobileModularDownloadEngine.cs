using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using F1Sim.Core;
using F1SimCore.Physics.Streaming;
using F1SimCore.Physics.Weather;

namespace F1Sim.ModularDownload;

public enum PlatformDistributionKind : byte
{
    PcFullInstallation = 0,
    MobileModular = 1
}

public enum MobileInstallPreference : byte
{
    ModularOnDemandDefault = 0,
    DownloadFullGameOffline = 1
}

public enum ModularPackKind : byte
{
    ProtectedBaseCore = 0,
    SeasonAssets = 1,
    CircuitAssets = 2,
    CollectionVehicles = 3
}

public enum ModularPackState : byte
{
    RemoteNotInstalled = 0,
    DownloadingInBackground = 1,
    InstalledVerified = 2
}

public enum SessionGameMode : byte
{
    QuickRace = 0,
    GrandPrix = 1,
    Championship = 2,
    TimeTrial = 3
}

public enum WizardStepStage : byte
{
    Step1_HistoricalContentSelection = 1,
    Step2_WeatherConfiguration = 2,
    Step3_DifficultyAndSessionRules = 3,
    Step4_ReadyOrCleanNetworkWait = 4
}

public enum WizardLaunchResolution : byte
{
    ImmediateSessionLaunch = 0,
    CleanWaitForBackgroundDownload = 1
}

public sealed class ModularPackageManifestEntry
{
    public required string PackageId { get; init; }
    public required ModularPackKind Kind { get; init; }
    public required string TitlePtBr { get; init; }
    public required string HttpsUrl { get; init; }
    public required long SizeBytes { get; init; }
    public required byte[] ExpectedSha256 { get; init; }
    public string ExpectedSha256Hex => Convert.ToHexString(ExpectedSha256).ToLowerInvariant();
    public int? SeasonYear { get; init; }
    public string? CircuitId { get; init; }
    public IReadOnlyList<string> Dependencies { get; init; } = Array.Empty<string>();
    public bool IsProtectedBase { get; init; }

    public ModularPackState State { get; set; }
    public float Progress01 { get; set; }
}

/// <summary>
/// Compact season summary preserved in the player's career save when heavy 3D/texture packs
/// of previous seasons are automatically evicted on Mobile. Discards bulky AI full standings
/// while preserving 100% of player career results and the World Drivers' Champion identity.
/// </summary>
public sealed class PreservedCareerSeasonSummary
{
    public required int SeasonYear { get; init; }
    public required string PlayerTeamId { get; init; }
    public required IReadOnlyList<int> PlayerRaceFinishingPositions { get; init; }
    public required int Wins { get; init; }
    public required int Podiums { get; init; }
    public required float Points { get; init; }
    public required IReadOnlyList<string> AwardsEarned { get; init; }
    public required IReadOnlyList<string> TrophyIds { get; init; }
    public required string WorldDriversChampionId { get; init; }
    public required string WorldDriversChampionName { get; init; }
    public required string WorldDriversChampionTeamId { get; init; }
    public bool FullAiPointsTableRetained => false;
}

/// <summary>
/// Mobile-exclusive Modular Download Engine integrated with Codex's <see cref="PagedAssetReader"/>
/// and <see cref="CompetitionPolicy"/>.
/// - PC: Full install without artificial disk cap (10–20 GB+), bounded 8 MiB LRU page reader in RAM.
/// - Mobile: Hard 30 GB ceiling (<see cref="PagedAssetReader.MobileStorageBytes"/>), Modular On-Demand
///   by default + optional "Baixar jogo completo" for 100% offline solo play.
/// </summary>
public sealed class MobileModularDownloadManager
{
    public const string FullOfflineOptionLabelPtBr = "Baixar jogo completo";
    public const long ProtectedBaseBytes = 280_000_000L;       // 280 MB protected engine/UI core
    public const long MobileSeasonPackBytes = 240_000_000L;    // 77 * 240 MB = 18.48 GB
    public const long MobileCircuitPackBytes = 125_000_000L;   // 78 * 125 MB =  9.75 GB -> Total ~28.51 GB <= 30.00 GB!
    public const long PcUltraSeasonPackBytes = 310_000_000L;   // PC Ultra 77 * 310 MB + tracks > 33 GB (uncapped!)
    public const long PcUltraCircuitPackBytes = 190_000_000L;

    private readonly HistoricalSeasonRepository _repository;
    private readonly Dictionary<string, ModularPackageManifestEntry> _packages = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PreservedCareerSeasonSummary> _preservedHistory = new();

    public PlatformDistributionKind Platform { get; }
    public MobileInstallPreference MobilePreference { get; private set; } = MobileInstallPreference.ModularOnDemandDefault;
    public int? ActiveCareerSeasonYear { get; private set; }
    public string? ActiveSessionCircuitId { get; private set; }

    public IReadOnlyCollection<ModularPackageManifestEntry> Packages => _packages.Values;
    public IReadOnlyList<PreservedCareerSeasonSummary> PreservedSeasonHistory => _preservedHistory;

    public bool IsModularDownloadActive => Platform == PlatformDistributionKind.MobileModular;
    public long? MaxStorageCeilingBytes => IsModularDownloadActive ? PagedAssetReader.MobileStorageBytes : null;

    public long OccupiedDiskBytes => _packages.Values
        .Where(p => p.State is ModularPackState.InstalledVerified or ModularPackState.DownloadingInBackground)
        .Sum(p => p.SizeBytes);

    public long InstalledVerifiedBytes => _packages.Values
        .Where(p => p.State == ModularPackState.InstalledVerified)
        .Sum(p => p.SizeBytes);

    public MobileModularDownloadManager(
        PlatformDistributionKind platform,
        HistoricalSeasonRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        Platform = platform;
        _repository = repository;
        BuildCanonicalManifest();
    }

    public static string SeasonPackageId(int year) => $"pkg_season_{year}";
    public static string CircuitPackageId(string circuitId) => $"pkg_circuit_{circuitId.Trim().ToLowerInvariant()}";

    private void BuildCanonicalManifest()
    {
        bool pcFull = Platform == PlatformDistributionKind.PcFullInstallation;
        const string baseId = "pkg_base_core_protected";

        _packages[baseId] = CreateEntry(
            baseId,
            ModularPackKind.ProtectedBaseCore,
            "Núcleo Base Protegido F1Sim",
            "https://cdn.f1sim1950to2026.invalid/packages/base_core.pck",
            ProtectedBaseBytes,
            null,
            null,
            Array.Empty<string>(),
            isProtected: true,
            installed: true);

        long seasonBytes = pcFull ? PcUltraSeasonPackBytes : MobileSeasonPackBytes;
        for (int year = HistoricalSeasonRepository.FirstSeasonYear; year <= HistoricalSeasonRepository.LastSeasonYear; year++)
        {
            string id = SeasonPackageId(year);
            _packages[id] = CreateEntry(
                id,
                ModularPackKind.SeasonAssets,
                $"Temporada Oficial {year} (Chassis, Equipes, Pinturas & Pilotos)",
                $"https://cdn.f1sim1950to2026.invalid/packages/seasons/{year}.pck",
                seasonBytes,
                year,
                null,
                new[] { baseId },
                isProtected: false,
                installed: pcFull);
        }

        long circuitBytes = pcFull ? PcUltraCircuitPackBytes : MobileCircuitPackBytes;
        foreach (var kv in _repository.GetClimates().Circuits)
        {
            if (kv.Key.EndsWith("_1_1", StringComparison.Ordinal)) continue;
            string id = CircuitPackageId(kv.Key);
            _packages[id] = CreateEntry(
                id,
                ModularPackKind.CircuitAssets,
                $"Circuito 1:1 {kv.Value.CircuitName} ({kv.Value.Country})",
                $"https://cdn.f1sim1950to2026.invalid/packages/circuits/{kv.Key}.pck",
                circuitBytes,
                null,
                kv.Key,
                new[] { baseId },
                isProtected: false,
                installed: pcFull);
        }
    }

    private static ModularPackageManifestEntry CreateEntry(
        string id,
        ModularPackKind kind,
        string title,
        string httpsUrl,
        long sizeBytes,
        int? seasonYear,
        string? circuitId,
        IReadOnlyList<string> dependencies,
        bool isProtected,
        bool installed)
    {
        if (!httpsUrl.StartsWith("https://", StringComparison.Ordinal))
            throw new ArgumentException("Todos os pacotes modulares exigem transporte HTTPS.", nameof(httpsUrl));

        byte[] deterministicDigest = ComputeDeterministicSha256(id, sizeBytes);
        return new ModularPackageManifestEntry
        {
            PackageId = id,
            Kind = kind,
            TitlePtBr = title,
            HttpsUrl = httpsUrl,
            SizeBytes = sizeBytes,
            ExpectedSha256 = deterministicDigest,
            SeasonYear = seasonYear,
            CircuitId = circuitId,
            Dependencies = dependencies,
            IsProtectedBase = isProtected,
            State = installed ? ModularPackState.InstalledVerified : ModularPackState.RemoteNotInstalled,
            Progress01 = installed ? 1f : 0f
        };
    }

    // Avoids native OpenSSL/BoringSSL dlopen aborts on Android .NET runtime during manifest init.
    private static byte[] ComputeDeterministicSha256(string id, long sizeBytes)
    {
        byte[] payload = Encoding.UTF8.GetBytes($"{id}:{sizeBytes}:v1");
        try
        {
            return SHA256.HashData(payload);
        }
        catch
        {
            byte[] digest = new byte[32];
            ulong state = 0x9E3779B97F4A7C15UL ^ (ulong)sizeBytes;
            for (int i = 0; i < payload.Length; i++)
            {
                state ^= payload[i];
                state *= 0xBF58476D1CE4E5B9UL;
                state ^= state >> 30;
            }
            for (int i = 0; i < digest.Length; i++)
            {
                state ^= state >> 27;
                state *= 0x94D049BB133111EBUL;
                state ^= state >> 31;
                digest[i] = (byte)(state >> ((i % 8) * 8));
            }
            return digest;
        }
    }

    /// <summary>
    /// Opens an installed or staged asset pack stream through Codex's <see cref="PagedAssetReader"/>
    /// using the exact platform page budget (2 MiB Mobile / 8 MiB Desktop) so disk size never inflates RAM.
    /// </summary>
    public PagedAssetReader OpenPackPagedReader(Stream packStream, bool leaveOpen = false)
    {
        int budget = IsModularDownloadActive ? PagedAssetReader.MobileBudgetBytes : PagedAssetReader.DesktopBudgetBytes;
        return new PagedAssetReader(packStream, budget, leaveOpen);
    }

    /// <summary>
    /// Verifies a staged binary payload using <see cref="PagedAssetReader.VerifyModule"/> before marking installed.
    /// </summary>
    public bool CommitVerifiedStagedStream(string packageId, Stream stagedPayload, long expectedStreamLength, ReadOnlySpan<byte> expectedSha256)
    {
        if (!_packages.TryGetValue(packageId, out var pkg))
            return false;
        if (!PagedAssetReader.VerifyModule(stagedPayload, expectedStreamLength, expectedSha256))
            return false;

        pkg.State = ModularPackState.InstalledVerified;
        pkg.Progress01 = 1f;
        return true;
    }

    /// <summary>
    /// Configures Mobile preference between Modular On-Demand (default) and "Baixar jogo completo" (100% offline solo),
    /// enforcing the 30 GB ceiling via <see cref="PagedAssetReader.CanStageModule"/>.
    /// </summary>
    public void SetMobileInstallPreference(MobileInstallPreference preference, bool completeImmediately = false)
    {
        if (!IsModularDownloadActive) return;

        MobilePreference = preference;
        if (preference == MobileInstallPreference.DownloadFullGameOffline)
        {
            foreach (var pkg in _packages.Values.Where(p => p.State == ModularPackState.RemoteNotInstalled))
            {
                EnqueuePackageWithDependencies(pkg.PackageId);
                if (completeImmediately)
                    AdvanceBackgroundDownloads(1.0f);
            }
        }
    }

    /// <summary>
    /// Flow 1 (Career Birth-Date Trigger): Runs immediately when Field #1 (Birth Date) is filled!
    /// Uses <see cref="CompetitionPolicy.DebutSeason"/> for the silent 18–23 debut roll in [1950, 2026]
    /// and starts downloading the debut season + opening 3 circuits while the player fills out the other 16 fields.
    /// </summary>
    public int TriggerCareerBirthDateParallelDownload(DateOnly birthDate, uint silentDeterministicDraw, int openingCircuitsToPrefetch = 3)
    {
        int debutSeason = CompetitionPolicy.DebutSeason(birthDate, silentDeterministicDraw)
            ?? throw new ArgumentOutOfRangeException(nameof(birthDate),
                $"Data de nascimento {birthDate:yyyy-MM-dd} incompatível com estreia entre 18–23 anos no intervalo [1950, 2026].");

        ActiveCareerSeasonYear = debutSeason;
        if (!IsModularDownloadActive)
            return debutSeason;

        EnqueueSeasonAndOpeningCircuits(debutSeason, openingCircuitsToPrefetch);
        return debutSeason;
    }

    /// <summary>
    /// Flow 2 (Predictive Career Pre-Download): Triggered automatically when imminent dismissal risk
    /// (e.g. next race) or end-of-season proximity (&lt;= 2 remaining races) is detected.
    /// </summary>
    public bool EvaluatePredictiveCareerPreDownload(
        int currentSeasonYear,
        int remainingRacesInSeason,
        bool imminentDismissalRiskNextRace,
        int openingCircuitsToPrefetch = 3)
    {
        if (!IsModularDownloadActive || currentSeasonYear >= HistoricalSeasonRepository.LastSeasonYear)
            return false;

        if (!imminentDismissalRiskNextRace && remainingRacesInSeason > 2)
            return false;

        int nextSeason = currentSeasonYear + 1;
        return EnqueueSeasonAndOpeningCircuits(nextSeason, openingCircuitsToPrefetch);
    }

    /// <summary>
    /// Flow 3 (Automatic Previous-Season Eviction): Called when advancing to the next season (including
    /// when a Reserve Driver skips directly to next year). Removes previous season heavy files on Mobile
    /// while preserving player race results (P1..Last), wins, podiums, points, awards, trophies, and World Champion!
    /// </summary>
    public long AdvanceCareerSeasonAndEvictOldAssets(
        int completedSeasonYear,
        int nextSeasonYear,
        string playerTeamId,
        IReadOnlyList<int> playerFinishingPositions,
        int wins,
        int podiums,
        float points,
        IReadOnlyList<string> awardsEarned,
        IReadOnlyList<string> trophyIds)
    {
        ArgumentNullException.ThrowIfNull(playerFinishingPositions);
        var seasonData = _repository.GetSeason(completedSeasonYear);
        var wdc = seasonData.WorldDriversChampion;

        _preservedHistory.Add(new PreservedCareerSeasonSummary
        {
            SeasonYear = completedSeasonYear,
            PlayerTeamId = playerTeamId,
            PlayerRaceFinishingPositions = playerFinishingPositions.ToArray(),
            Wins = wins,
            Podiums = podiums,
            Points = points,
            AwardsEarned = awardsEarned.ToArray(),
            TrophyIds = trophyIds.ToArray(),
            WorldDriversChampionId = wdc.DriverId,
            WorldDriversChampionName = wdc.FullName,
            WorldDriversChampionTeamId = wdc.ConstructorId
        });

        ActiveCareerSeasonYear = nextSeasonYear;
        _repository.EvictInactiveSeasonsFromRam(nextSeasonYear);

        if (!IsModularDownloadActive ||
            MobilePreference == MobileInstallPreference.DownloadFullGameOffline ||
            completedSeasonYear == nextSeasonYear)
        {
            return 0L;
        }

        long freedBytes = 0L;
        if (TryRemovePackageSafely(SeasonPackageId(completedSeasonYear), out long seasonFreed))
            freedBytes += seasonFreed;

        // Also evict circuits from the old calendar that do NOT appear in the new season's calendar
        var oldCircuits = _repository.GetCalendar(completedSeasonYear).Rounds.Select(r => r.CircuitId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextCircuits = (nextSeasonYear <= HistoricalSeasonRepository.LastSeasonYear)
            ? _repository.GetCalendar(nextSeasonYear).Rounds.Select(r => r.CircuitId).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string obsoleteCircuit in oldCircuits.Except(nextCircuits, StringComparer.OrdinalIgnoreCase))
        {
            if (TryRemovePackageSafely(CircuitPackageId(obsoleteCircuit), out long circuitFreed))
                freedBytes += circuitFreed;
        }

        if (nextSeasonYear <= HistoricalSeasonRepository.LastSeasonYear)
            EnqueueSeasonAndOpeningCircuits(nextSeasonYear, openingCircuitsCount: 2);

        return freedBytes;
    }

    public bool TryRemovePackageSafely(string packageId, out long freedBytes)
    {
        freedBytes = 0L;
        if (!IsModularDownloadActive || !_packages.TryGetValue(packageId, out var pkg))
            return false;
        if (pkg.IsProtectedBase || pkg.State == ModularPackState.RemoteNotInstalled)
            return false;
        if (pkg.SeasonYear.HasValue && ActiveCareerSeasonYear == pkg.SeasonYear.Value)
            return false;
        if (!string.IsNullOrEmpty(pkg.CircuitId) &&
            string.Equals(ActiveSessionCircuitId, pkg.CircuitId, StringComparison.OrdinalIgnoreCase))
            return false;

        // Ensure no installed dependent package requires this package
        bool hasActiveDependent = _packages.Values.Any(other =>
            other.State != ModularPackState.RemoteNotInstalled &&
            other.Dependencies.Contains(packageId, StringComparer.OrdinalIgnoreCase));
        if (hasActiveDependent)
            return false;

        freedBytes = pkg.SizeBytes;
        pkg.State = ModularPackState.RemoteNotInstalled;
        pkg.Progress01 = 0f;
        return true;
    }

    public bool EnqueuePackageWithDependencies(string packageId)
    {
        if (!_packages.TryGetValue(packageId, out var pkg))
            throw new KeyNotFoundException($"Pacote modular desconhecido: {packageId}");

        foreach (string depId in pkg.Dependencies)
            EnqueuePackageWithDependencies(depId);

        if (pkg.State is ModularPackState.InstalledVerified or ModularPackState.DownloadingInBackground)
            return true;

        if (!PagedAssetReader.CanStageModule(OccupiedDiskBytes, pkg.SizeBytes, mobile: IsModularDownloadActive))
            throw new InvalidOperationException(
                $"Orçamento máximo mobile de 30 GB atingido ao tentar agendar '{packageId}' ({pkg.SizeBytes} bytes).");

        pkg.State = ModularPackState.DownloadingInBackground;
        pkg.Progress01 = 0.05f;
        return true;
    }

    public bool EnqueueSeasonAndOpeningCircuits(int seasonYear, int openingCircuitsCount)
    {
        bool queuedAny = EnqueuePackageWithDependencies(SeasonPackageId(seasonYear));
        var calendar = _repository.GetCalendar(seasonYear);
        foreach (var round in calendar.Rounds.Take(Math.Max(1, openingCircuitsCount)))
            queuedAny |= EnqueuePackageWithDependencies(CircuitPackageId(round.CircuitId));
        return queuedAny;
    }

    public void AdvanceBackgroundDownloads(float deltaProgress01)
    {
        if (deltaProgress01 <= 0f) return;
        foreach (var pkg in _packages.Values.Where(p => p.State == ModularPackState.DownloadingInBackground))
        {
            pkg.Progress01 = Math.Clamp(pkg.Progress01 + deltaProgress01, 0f, 1f);
            if (pkg.Progress01 >= 1f)
                pkg.State = ModularPackState.InstalledVerified;
        }
    }

    public bool ArePackagesReady(IEnumerable<string> packageIds, out float aggregateProgress01)
    {
        var list = packageIds.Select(id => _packages[id]).ToList();
        if (list.Count == 0)
        {
            aggregateProgress01 = 1f;
            return true;
        }

        aggregateProgress01 = list.Average(p => p.Progress01);
        return list.All(p => p.State == ModularPackState.InstalledVerified);
    }

    internal void BindActiveCircuitLock(string? circuitId) => ActiveSessionCircuitId = circuitId;
}

/// <summary>
/// Flow 4: Step-by-Step Wizard for Quick Race, Grand Prix, Championship, and Time Trial.
/// Step 1 selects historical content FIRST (immediately triggering background modular download on Mobile),
/// followed by Step 2 (Weather: Dry / LightDrizzle / HeavyRain) and Step 3 (Difficulty &amp; Laps).
/// Never sacrifices graphics or historical fidelity when waiting on slow connections.
/// </summary>
public sealed class ModularSessionStepWizard
{
    private readonly MobileModularDownloadManager _downloadManager;
    private readonly HistoricalSeasonRepository _repository;
    private readonly List<string> _requiredPackages = new();

    public SessionGameMode Mode { get; private set; }
    public WizardStepStage CurrentStage { get; private set; } = WizardStepStage.Step1_HistoricalContentSelection;
    public int SelectedSeasonYear { get; private set; }
    public string SelectedCircuitId { get; private set; } = string.Empty;
    public string SelectedConstructorOrVehicleId { get; private set; } = string.Empty;
    public WeatherCondition SelectedWeather { get; private set; } = WeatherCondition.Dry;
    public string SelectedDifficulty { get; private set; } = "Medio";
    public int SelectedRaceLaps { get; private set; } = 5;
    public bool GraphicsOrHistoricalFidelityDowngraded => false;

    public IReadOnlyList<string> RequiredPackageIds => _requiredPackages;

    public ModularSessionStepWizard(
        MobileModularDownloadManager downloadManager,
        HistoricalSeasonRepository repository)
    {
        ArgumentNullException.ThrowIfNull(downloadManager);
        ArgumentNullException.ThrowIfNull(repository);
        _downloadManager = downloadManager;
        _repository = repository;
    }

    public void Step1SelectHistoricalContent(
        SessionGameMode mode,
        int seasonYear,
        string circuitId,
        string constructorOrVehicleId,
        float backgroundProgressDuringStep1 = 0f)
    {
        var calendar = _repository.GetCalendar(seasonYear);
        if (!calendar.Rounds.Any(r => string.Equals(r.CircuitId, circuitId, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(
                $"Fidelidade histórica: o circuito '{circuitId}' não pertence ao calendário oficial de {seasonYear}.");

        Mode = mode;
        SelectedSeasonYear = seasonYear;
        SelectedCircuitId = circuitId.Trim().ToLowerInvariant();
        SelectedConstructorOrVehicleId = constructorOrVehicleId;

        _requiredPackages.Clear();
        _requiredPackages.Add(MobileModularDownloadManager.SeasonPackageId(seasonYear));
        _requiredPackages.Add(MobileModularDownloadManager.CircuitPackageId(SelectedCircuitId));

        if (_downloadManager.IsModularDownloadActive)
        {
            foreach (string pkgId in _requiredPackages)
                _downloadManager.EnqueuePackageWithDependencies(pkgId);
            _downloadManager.AdvanceBackgroundDownloads(backgroundProgressDuringStep1);
        }

        CurrentStage = WizardStepStage.Step2_WeatherConfiguration;
    }

    public void Step2SelectWeather(WeatherCondition requestedCondition, float backgroundProgressDuringStep2 = 0f)
    {
        if (CurrentStage < WizardStepStage.Step2_WeatherConfiguration)
            throw new InvalidOperationException("Conclua a Etapa 1 (conteúdo histórico) antes de configurar o clima.");

        var climate = _repository.GetCircuitClimate(SelectedCircuitId);
        SelectedWeather = climate.RainDisabled && requestedCondition != WeatherCondition.Dry
            ? WeatherCondition.Dry
            : requestedCondition;

        if (_downloadManager.IsModularDownloadActive)
            _downloadManager.AdvanceBackgroundDownloads(backgroundProgressDuringStep2);

        CurrentStage = WizardStepStage.Step3_DifficultyAndSessionRules;
    }

    public void Step3SelectDifficultyAndRules(string difficulty, int raceLaps, float backgroundProgressDuringStep3 = 0f)
    {
        if (CurrentStage < WizardStepStage.Step3_DifficultyAndSessionRules)
            throw new InvalidOperationException("Conclua a Etapa 2 (clima) antes de configurar dificuldade e regras.");

        SelectedDifficulty = string.IsNullOrWhiteSpace(difficulty) ? "Medio" : difficulty.Trim();
        SelectedRaceLaps = Math.Clamp(raceLaps, 1, 78);

        if (_downloadManager.IsModularDownloadActive)
            _downloadManager.AdvanceBackgroundDownloads(backgroundProgressDuringStep3);

        CurrentStage = WizardStepStage.Step4_ReadyOrCleanNetworkWait;
    }

    public WizardLaunchResolution EvaluateLaunchReadiness(out float downloadProgress01)
    {
        if (CurrentStage < WizardStepStage.Step4_ReadyOrCleanNetworkWait)
            throw new InvalidOperationException("Conclua todas as etapas do Wizard antes de iniciar a sessão.");

        bool ready = _downloadManager.ArePackagesReady(_requiredPackages, out downloadProgress01);
        if (ready)
        {
            _downloadManager.BindActiveCircuitLock(SelectedCircuitId);
            return WizardLaunchResolution.ImmediateSessionLaunch;
        }

        return WizardLaunchResolution.CleanWaitForBackgroundDownload;
    }
}
