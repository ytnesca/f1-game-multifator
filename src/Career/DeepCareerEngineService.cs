using System;
using System.Collections.Generic;
using System.Linq;
using F1Sim.Core;
using F1Sim.EconomySocial;
using F1Sim.ModularDownload;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Streaming;

namespace F1Sim.Career;

public enum CareerDifficultyLevel : byte
{
    Easy = 0,
    Medium = 1,
    Hard = 2
}

public enum DriverGender : byte
{
    Male = 0,
    Female = 1
}

public enum DriverContractRole : byte
{
    Titular = 0,
    TestDriver = 1,
    ReserveDriver = 2
}

public enum FreePracticeTechnicalTopic : byte
{
    Oversteer = 0,
    Understeer = 1,
    RearInstability = 2,
    FrontInstability = 3,
    OverallBalance = 4,
    SpecificMechanicalFailure = 5
}

/// <summary>
/// Enforces the mandatory 17-group pilot creation pipeline starting STRICTLY with Field #1: Birth Date.
/// Submitting Field #1 immediately triggers the silent 18–23 debut roll in [1950, 2026] and starts
/// background download of the debut season on Mobile while the player fills out the remaining 16 fields.
/// </summary>
public sealed class PilotCreationBuilder
{
    public static readonly IReadOnlyList<string> Ordered17FieldLabelsPtBr = new[]
    {
        "01. Data de nascimento",
        "02. Nome",
        "03. Sobrenome",
        "04. Apelido",
        "05. Gênero (M/F)",
        "06. Cor da pele",
        "07. Formato do rosto",
        "08. Olhos",
        "09. Sobrancelhas",
        "10. Nariz",
        "11. Boca",
        "12. Cabelo",
        "13. Barba",
        "14. Altura",
        "15. Peso",
        "16. Voz e Comemorações",
        "17. Capacete"
    };

    private readonly MobileModularDownloadManager? _downloadManager;

    public bool IsBirthDateSubmittedFirst { get; private set; }
    public DateOnly BirthDate { get; private set; }
    public int SilentDebutSeasonYear { get; private set; }
    public int SilentDebutAge { get; private set; }

    // Remaining customization attributes filled while debut season downloads in background
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public string Nickname { get; private set; } = string.Empty;
    public DriverGender Gender { get; private set; }
    public string SkinTone { get; private set; } = string.Empty;
    public string FaceShape { get; private set; } = string.Empty;
    public string Eyes { get; private set; } = string.Empty;
    public string Eyebrows { get; private set; } = string.Empty;
    public string Nose { get; private set; } = string.Empty;
    public string Mouth { get; private set; } = string.Empty;
    public string Hair { get; private set; } = string.Empty;
    public string Beard { get; private set; } = string.Empty;
    public int HeightCm { get; private set; }
    public int WeightKg { get; private set; }
    public string VoiceStyle { get; private set; } = string.Empty;
    public string PodiumCelebrationStyle { get; private set; } = string.Empty;
    public string CustomHelmetPreset { get; private set; } = string.Empty;
    public int PermanentRaceNumber { get; private set; } = 27;

    public PilotCreationBuilder(MobileModularDownloadManager? downloadManager = null)
    {
        _downloadManager = downloadManager;
    }

    public int Step1SubmitBirthDate(DateOnly birthDate, uint silentInternalDraw)
    {
        int debutYear = _downloadManager != null
            ? _downloadManager.TriggerCareerBirthDateParallelDownload(birthDate, silentInternalDraw)
            : (CompetitionPolicy.DebutSeason(birthDate, silentInternalDraw)
                ?? throw new ArgumentOutOfRangeException(nameof(birthDate),
                    "Data de nascimento fora da faixa elegível de 18–23 anos entre 1950 e 2026."));

        BirthDate = birthDate;
        SilentDebutSeasonYear = debutYear;
        SilentDebutAge = debutYear - birthDate.Year;
        IsBirthDateSubmittedFirst = true;
        return debutYear;
    }

    public void Step2FillRemaining16CustomizationFields(
        string firstName,
        string lastName,
        string nickname,
        DriverGender gender,
        string skinTone,
        string faceShape,
        string eyes,
        string eyebrows,
        string nose,
        string mouth,
        string hair,
        string beard,
        int heightCm,
        int weightKg,
        string voiceStyle,
        string podiumCelebrationStyle,
        string customHelmetPreset,
        int permanentRaceNumber = 27)
    {
        if (!IsBirthDateSubmittedFirst)
            throw new InvalidOperationException("A Data de Nascimento é obrigatoriamente a 1ª informação antes dos demais 16 campos.");
        ArgumentException.ThrowIfNullOrWhiteSpace(firstName);
        ArgumentException.ThrowIfNullOrWhiteSpace(lastName);
        if (permanentRaceNumber is < 2 or > 99)
            throw new ArgumentOutOfRangeException(nameof(permanentRaceNumber), "Número permanente deve estar entre 2 e 99 (nº 1 é exclusivo do Campeão Mundial).");

        FirstName = firstName.Trim();
        LastName = lastName.Trim();
        Nickname = string.IsNullOrWhiteSpace(nickname) ? firstName.Trim() : nickname.Trim();
        Gender = gender;
        SkinTone = skinTone;
        FaceShape = faceShape;
        Eyes = eyes;
        Eyebrows = eyebrows;
        Nose = nose;
        Mouth = mouth;
        Hair = hair;
        Beard = beard;
        HeightCm = Math.Clamp(heightCm, 150, 205);
        WeightKg = Math.Clamp(weightKg, 48, 105);
        VoiceStyle = voiceStyle;
        PodiumCelebrationStyle = podiumCelebrationStyle;
        CustomHelmetPreset = customHelmetPreset;
        PermanentRaceNumber = permanentRaceNumber;
    }
}

public sealed record CareerContractProposal(
    string ConstructorId,
    string ConstructorName,
    DriverContractRole Role,
    int DurationSeasons,
    long AnnualSalaryCareerMoney,
    long PodiumBonusCareerMoney,
    int HistoricalTeamPosition,
    float BaseTeamPerformanceIndex);

public sealed record FreePracticeEngineerDebriefResult(
    FreePracticeTechnicalTopic DiagnosedTopic,
    float UpgradeGainPerformanceIndex,
    float NewEffectiveTeamPerformanceIndex,
    int EstimatedNewGridRank);

/// <summary>
/// Deep Career Mode Engine (<c>/src/Career/</c>):
/// - Silent inverse-strength rookie team draw + locked difficulty (with free driving assists)
/// - Rubens Barrichello ~20-season longevity reference (hard ceiling: 30 seasons)
/// - Titular, Test Driver (telemetry test programs), and Reserve Driver (1-click skip to next season)
/// - Dynamic multi-year 2–4 season top-team contracts vs. Year-1 dismissal &amp; career termination
/// - Annual reigning World Champion Number #1 internal draw (<see cref="CompetitionPolicy.ChampionUsesNumberOne"/>)
/// - Free Practice Technical Interview with realistic chassis R&amp;D ceiling (worst car caps around ~P5; P3/P4 can reach #1).
/// </summary>
public sealed class DeepCareerSimulation
{
    public const int BarrichelloReferenceSeasons = 20;
    public const int MaxCareerSeasonsHardCeiling = 30;

    private readonly HistoricalSeasonRepository _repository;
    private readonly MobileModularDownloadManager? _downloadManager;
    private readonly List<int> _currentSeasonFinishPositions = new();
    private readonly List<string> _currentSeasonTrophies = new();

    // Difficulty is permanently locked per save; DrivingAssists remain 100% freely modifiable!
    public CareerDifficultyLevel LockedDifficulty { get; }
    public DrivingAssists CurrentDrivingAssists { get; private set; }

    public string DriverFullName { get; }
    public DateOnly BirthDate { get; }
    public int PermanentNumber { get; }
    public int ActiveCarNumber { get; private set; }
    public int DebutAge { get; }
    public int DebutSeasonYear { get; }
    public int CurrentSeasonYear { get; private set; }
    public int CurrentCareerYearNumber => (CurrentSeasonYear - DebutSeasonYear) + 1;
    public int CompletedSeasonsCount { get; private set; }

    public string CurrentConstructorId { get; private set; } = string.Empty;
    public string CurrentConstructorName { get; private set; } = string.Empty;
    public DriverContractRole CurrentRole { get; private set; }
    public int ContractSeasonsRemaining { get; private set; }
    public long AnnualSalaryCareerMoney { get; private set; }
    public long PodiumBonusCareerMoney { get; private set; }

    public float CurrentSeasonRdPerformanceBonus { get; private set; }
    public int CurrentSeasonWins { get; private set; }
    public int CurrentSeasonPodiums { get; private set; }
    public float CurrentSeasonPoints { get; private set; }
    public int TestDriverProgramsCompletedThisSeason { get; private set; }
    public bool ReigningChampionUsesNumberOneThisSeason { get; private set; }
    public bool ImminentDismissalRiskNextRace { get; private set; }
    public bool IsCareerEnded { get; private set; }
    public string CareerEndReasonPtBr { get; private set; } = string.Empty;

    public CareerLifeAndEconomyHub LifeAndEconomy { get; }
    public IReadOnlyList<int> CurrentSeasonFinishPositions => _currentSeasonFinishPositions;

    private DeepCareerSimulation(
        HistoricalSeasonRepository repository,
        MobileModularDownloadManager? downloadManager,
        PilotCreationBuilder builder,
        CareerDifficultyLevel lockedDifficulty,
        DrivingAssists initialAssists,
        CareerContractProposal signedDebutContract)
    {
        _repository = repository;
        _downloadManager = downloadManager;
        LockedDifficulty = lockedDifficulty;
        CurrentDrivingAssists = initialAssists;

        DriverFullName = $"{builder.FirstName} {builder.LastName}";
        BirthDate = builder.BirthDate;
        PermanentNumber = builder.PermanentRaceNumber;
        ActiveCarNumber = builder.PermanentRaceNumber;
        DebutAge = builder.SilentDebutAge;
        DebutSeasonYear = builder.SilentDebutSeasonYear;
        CurrentSeasonYear = builder.SilentDebutSeasonYear;

        LifeAndEconomy = new CareerLifeAndEconomyHub(new CareerMoneyWallet(initialSigningAdvance: 20_000));
        ApplySignedContract(signedDebutContract);
    }

    /// <summary>
    /// Creates a new Career Save after the 17-field creation flow and performs the 100% silent
    /// inverse-strength first-team draw (backmarkers high probability, midfield moderate, top teams rare).
    /// </summary>
    public static DeepCareerSimulation StartNewCareer(
        HistoricalSeasonRepository repository,
        PilotCreationBuilder completedBuilder,
        CareerDifficultyLevel lockedDifficulty,
        DrivingAssists initialFreeAssists,
        uint silentTeamDrawSeed,
        MobileModularDownloadManager? downloadManager = null,
        DriverContractRole? explicitInitialRole = null)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(completedBuilder);
        if (!completedBuilder.IsBirthDateSubmittedFirst || string.IsNullOrWhiteSpace(completedBuilder.FirstName))
            throw new InvalidOperationException("Conclua os 17 campos iniciando pela Data de Nascimento antes de iniciar a carreira.");

        var debutOffers = GenerateSilentInverseStrengthRookieOffers(
            repository,
            completedBuilder.SilentDebutSeasonYear,
            silentTeamDrawSeed,
            explicitInitialRole);

        return new DeepCareerSimulation(
            repository,
            downloadManager,
            completedBuilder,
            lockedDifficulty,
            initialFreeAssists,
            debutOffers[0]);
    }

    /// <summary>
    /// Assists remain 100% freely configurable at any point (Main Menu or Pause Menu) even though Career Difficulty is permanently locked.
    /// </summary>
    public void UpdateFreeDrivingAssists(DrivingAssists updatedAssists)
    {
        CurrentDrivingAssists = updatedAssists;
    }

    public static IReadOnlyList<CareerContractProposal> GenerateSilentInverseStrengthRookieOffers(
        HistoricalSeasonRepository repository,
        int seasonYear,
        uint deterministicSeed,
        DriverContractRole? forcedRole = null)
    {
        var season = repository.GetSeason(seasonYear);
        var constructors = season.Constructors.OrderBy(c => c.ChampionshipPosition).ToList();

        // Weight inversely proportional to historical team strength
        double totalWeight = constructors.Sum(c => Math.Max(0.01, c.RookieOfferProbabilityWeight));
        uint h = deterministicSeed * 0x9E3779B1u ^ (uint)seasonYear;
        double pick = ((h & 0xFFFFFF) / (double)0x1000000) * totalWeight;

        HistoricalConstructorDto chosen = constructors[^1];
        double cumulative = 0;
        foreach (var team in constructors)
        {
            cumulative += Math.Max(0.01, team.RookieOfferProbabilityWeight);
            if (pick <= cumulative)
            {
                chosen = team;
                break;
            }
        }

        DriverContractRole role = forcedRole ?? (chosen.ChampionshipPosition <= 2
            ? DriverContractRole.ReserveDriver
            : DriverContractRole.Titular);

        long baseSalary = role switch
        {
            DriverContractRole.Titular => 110_000,
            DriverContractRole.TestDriver => 65_000,
            _ => 48_000
        };

        return new[]
        {
            new CareerContractProposal(
                chosen.ConstructorId,
                chosen.ConstructorName,
                role,
                DurationSeasons: 1,
                AnnualSalaryCareerMoney: baseSalary,
                PodiumBonusCareerMoney: 22_000,
                chosen.ChampionshipPosition,
                chosen.ProportionalPerformanceIndex)
        };
    }

    /// <summary>
    /// Free Practice Development with Realistic Ceiling:
    /// Requires 100% Free Practice completion (<paramref name="practiceCompletion01"/> &gt;= 1.0) to unlock
    /// the engineer interview. Worst car on grid can climb up to ~P5 ceiling (never #1 automatically),
    /// whereas a P3 or P4 contender can develop to surpass #1 by season end!
    /// </summary>
    public FreePracticeEngineerDebriefResult CompleteFreePracticeTechnicalInterview(
        float practiceCompletion01,
        FreePracticeTechnicalTopic feedbackTopic,
        bool accurateTelemetryCorrelation = true)
    {
        EnsureCareerActive();
        if (practiceCompletion01 < 1.0f)
            throw new InvalidOperationException("É obrigatório participar integralmente dos Treinos Livres (100%) para liberar a entrevista técnica.");

        var season = _repository.GetSeason(CurrentSeasonYear);
        var ordered = season.Constructors.OrderBy(c => c.ChampionshipPosition).ToList();
        var myTeam = ordered.Single(c => string.Equals(c.ConstructorId, CurrentConstructorId, StringComparison.OrdinalIgnoreCase));

        // Realistic R&D ceiling calculation:
        // - Backmarker (rank >= 7): capped just below historical P5 (or median team if < 6 teams), NEVER reaching P1!
        // - Upper-midfield / contender (rank 3 or 4): ceiling reaches leader + 0.008 (can become #1 best car of the season!).
        float ceilingPerfIndex;
        if (myTeam.ChampionshipPosition >= 7 && ordered.Count >= 6)
        {
            float p5Perf = ordered[4].ProportionalPerformanceIndex;
            float p4Perf = ordered[3].ProportionalPerformanceIndex;
            ceilingPerfIndex = MathF.Min(p4Perf - 0.002f, MathF.Max(myTeam.ProportionalPerformanceIndex + 0.015f, p5Perf + 0.0005f));
        }
        else if (myTeam.ChampionshipPosition is 3 or 4)
        {
            ceilingPerfIndex = ordered[0].ProportionalPerformanceIndex + 0.008f;
        }
        else if (myTeam.ChampionshipPosition <= 2)
        {
            ceilingPerfIndex = ordered[0].ProportionalPerformanceIndex + 0.010f;
        }
        else
        {
            float p3Perf = ordered[Math.Min(2, ordered.Count - 1)].ProportionalPerformanceIndex;
            ceilingPerfIndex = p3Perf - 0.001f;
        }

        float maxAllowedBonus = MathF.Max(0f, ceilingPerfIndex - myTeam.ProportionalPerformanceIndex);
        float rawStepGain = accurateTelemetryCorrelation ? 0.0075f : 0.0030f;
        float previousBonus = CurrentSeasonRdPerformanceBonus;
        CurrentSeasonRdPerformanceBonus = MathF.Min(maxAllowedBonus, CurrentSeasonRdPerformanceBonus + rawStepGain);
        float actualGain = CurrentSeasonRdPerformanceBonus - previousBonus;

        float effectivePerf = myTeam.ProportionalPerformanceIndex + CurrentSeasonRdPerformanceBonus;
        int estimatedRank = 1 + ordered.Count(other =>
            !string.Equals(other.ConstructorId, myTeam.ConstructorId, StringComparison.OrdinalIgnoreCase) &&
            other.ProportionalPerformanceIndex > effectivePerf);

        return new FreePracticeEngineerDebriefResult(feedbackTopic, actualGain, effectivePerf, estimatedRank);
    }

    public void CompleteTestDriverProgramSession(float targetTelemetryConsistency01)
    {
        EnsureCareerActive();
        if (CurrentRole != DriverContractRole.TestDriver)
            throw new InvalidOperationException("Sessões exclusivas de programa de testes destinam-se ao papel de Piloto de Testes.");

        TestDriverProgramsCompletedThisSeason++;
        long payout = (long)MathF.Round(12_000f * Math.Clamp(targetTelemetryConsistency01, 0.4f, 1.5f));
        LifeAndEconomy.Wallet.CreditSalaryOrSponsorship(payout, "TEST_DRIVER_PROGRAM_PAYOUT");
    }

    /// <summary>
    /// Reserve Driver exclusive capability: immediately skips the remainder of the current championship
    /// and advances directly to the next season (triggering automatic Mobile asset cleanup of the old season).
    /// </summary>
    public bool SkipReserveSeasonDirectlyToNextYear(uint rolloverDrawSeed, out IReadOnlyList<CareerContractProposal> nextOffers)
    {
        EnsureCareerActive();
        if (CurrentRole != DriverContractRole.ReserveDriver)
            throw new InvalidOperationException("Apenas o Piloto Reserva possui a opção de pular diretamente para a temporada seguinte.");

        return RolloverToNextSeasonInternal(
            playerWonWorldTitle: false,
            severeUnderperformanceDismissal: false,
            rolloverDrawSeed,
            out nextOffers);
    }

    public void RecordGrandPrixClassification(int finishingPosition, int remainingRacesInSeason, string? trophyIdIfPodium = null)
    {
        EnsureCareerActive();
        if (CurrentRole != DriverContractRole.Titular)
            throw new InvalidOperationException("Apenas Pilotos Titulares disputam classificação oficial de Grande Prêmio.");
        if (finishingPosition < 1)
            throw new ArgumentOutOfRangeException(nameof(finishingPosition));

        _currentSeasonFinishPositions.Add(finishingPosition);
        if (finishingPosition == 1) CurrentSeasonWins++;
        if (finishingPosition <= 3)
        {
            CurrentSeasonPodiums++;
            float commMult = LifeAndEconomy.ActiveManager?.CommercialRevenueMultiplier ?? 1.0f;
            long bonus = (long)MathF.Round(PodiumBonusCareerMoney * commMult);
            LifeAndEconomy.Wallet.CreditSalaryOrSponsorship(bonus, $"PODIUM_P{finishingPosition}_BONUS");
            if (!string.IsNullOrWhiteSpace(trophyIdIfPodium))
                _currentSeasonTrophies.Add(trophyIdIfPodium);
        }

        int[] fiaModernPoints = { 25, 18, 15, 12, 10, 8, 6, 4, 2, 1 };
        if (finishingPosition <= fiaModernPoints.Length)
            CurrentSeasonPoints += fiaModernPoints[finishingPosition - 1];

        // Flag imminent dismissal risk if back-to-back last-place / terrible results occur
        ImminentDismissalRiskNextRace = _currentSeasonFinishPositions.Count >= 4 &&
                                        _currentSeasonFinishPositions.TakeLast(4).Average() >= 19.5;

        _downloadManager?.EvaluatePredictiveCareerPreDownload(
            CurrentSeasonYear,
            remainingRacesInSeason,
            ImminentDismissalRiskNextRace);
    }

    /// <summary>
    /// Concludes the current season: pays salary + commercial sponsorship, checks Year-1 dismissal or
    /// Barrichello (~20 avg / 30 max seasons) retirement, executes the World Champion #1 lottery,
    /// cleans up previous season Mobile assets, and generates dynamic 1–4 year contract proposals.
    /// </summary>
    public bool ConcludeSeasonAndNegotiate(
        bool playerWonWorldDriversChampionship,
        uint deterministicRolloverSeed,
        out IReadOnlyList<CareerContractProposal> contractOffers)
    {
        EnsureCareerActive();

        bool awfulFirstYear = CurrentCareerYearNumber == 1 &&
                              CurrentRole == DriverContractRole.Titular &&
                              _currentSeasonFinishPositions.Count >= 5 &&
                              CurrentSeasonPoints <= 0f &&
                              _currentSeasonFinishPositions.Average() >= 19.5;

        return RolloverToNextSeasonInternal(
            playerWonWorldDriversChampionship,
            awfulFirstYear,
            deterministicRolloverSeed,
            out contractOffers);
    }

    public void SignContractProposal(CareerContractProposal proposal)
    {
        EnsureCareerActive();
        ArgumentNullException.ThrowIfNull(proposal);
        ApplySignedContract(proposal);
    }

    private bool RolloverToNextSeasonInternal(
        bool playerWonWorldTitle,
        bool severeUnderperformanceDismissal,
        uint drawSeed,
        out IReadOnlyList<CareerContractProposal> offers)
    {
        offers = Array.Empty<CareerContractProposal>();
        int finishedYear = CurrentSeasonYear;

        // Credit annual salary + commercial sponsorship + WDC prize bonus multiplied by Commercial Manager if active
        float commMult = LifeAndEconomy.ActiveManager?.CommercialRevenueMultiplier ?? 1.0f;
        long titleBonus = playerWonWorldTitle ? 250_000L : 0L;
        long totalPayout = AnnualSalaryCareerMoney + titleBonus + (long)MathF.Round(30_000f * commMult);
        LifeAndEconomy.Wallet.CreditSalaryOrSponsorship(totalPayout, $"ANNUAL_CONTRACT_SETTLEMENT_{finishedYear}");

        CompletedSeasonsCount++;

        if (severeUnderperformanceDismissal)
        {
            IsCareerEnded = true;
            CareerEndReasonPtBr = "Demissão por desempenho muito abaixo da meta no 1º ano sem novas propostas de equipe.";
            return false;
        }

        // Rubens Barrichello longevity reference (~20 seasons baseline, dynamic up to absolute ceiling of 30 seasons)
        bool reachedHard30Cap = CompletedSeasonsCount >= MaxCareerSeasonsHardCeiling;
        bool reachedHistorical2026End = finishedYear >= HistoricalSeasonRepository.LastSeasonYear;
        bool naturalBarrichelloRetirement = CompletedSeasonsCount >= BarrichelloReferenceSeasons &&
                                            !playerWonWorldTitle &&
                                            CurrentSeasonWins == 0 &&
                                            ContractSeasonsRemaining <= 1 &&
                                            (drawSeed % 3u == 0u);

        if (reachedHard30Cap || reachedHistorical2026End || naturalBarrichelloRetirement)
        {
            IsCareerEnded = true;
            CareerEndReasonPtBr = reachedHard30Cap
                ? "Aposentadoria histórica ao atingir o teto absoluto de 30 temporadas disputadas."
                : (reachedHistorical2026End
                    ? "Encerramento de carreira ao concluir a temporada 2026."
                    : $"Aposentadoria natural após {CompletedSeasonsCount} temporadas (referência de longevidade Rubens Barrichello).");
            return false;
        }

        int nextYear = finishedYear + 1;
        _downloadManager?.AdvanceCareerSeasonAndEvictOldAssets(
            completedSeasonYear: finishedYear,
            nextSeasonYear: nextYear,
            playerTeamId: CurrentConstructorId,
            playerFinishingPositions: _currentSeasonFinishPositions,
            wins: CurrentSeasonWins,
            podiums: CurrentSeasonPodiums,
            points: CurrentSeasonPoints,
            awardsEarned: playerWonWorldTitle ? new[] { $"Campeão Mundial {finishedYear}" } : Array.Empty<string>(),
            trophyIds: _currentSeasonTrophies);

        // Internal Number #1 draw for reigning World Champion
        ReigningChampionUsesNumberOneThisSeason = CompetitionPolicy.ChampionUsesNumberOne(drawSeed);
        ActiveCarNumber = (playerWonWorldTitle && ReigningChampionUsesNumberOneThisSeason) ? 1 : PermanentNumber;

        bool exceptionalSeason = playerWonWorldTitle || CurrentSeasonWins >= 2 || CurrentSeasonPodiums >= 4;
        CurrentSeasonYear = nextYear;
        CurrentSeasonRdPerformanceBonus = 0f;
        CurrentSeasonWins = 0;
        CurrentSeasonPodiums = 0;
        CurrentSeasonPoints = 0f;
        TestDriverProgramsCompletedThisSeason = 0;
        ImminentDismissalRiskNextRace = false;
        _currentSeasonFinishPositions.Clear();
        _currentSeasonTrophies.Clear();

        ContractSeasonsRemaining = Math.Max(0, ContractSeasonsRemaining - 1);
        offers = BuildNextSeasonContractProposals(nextYear, exceptionalSeason);
        return true;
    }

    private IReadOnlyList<CareerContractProposal> BuildNextSeasonContractProposals(int nextYear, bool exceptionalSeason)
    {
        var season = _repository.GetSeason(nextYear);
        var ordered = season.Constructors.OrderBy(c => c.ChampionshipPosition).ToList();
        var list = new List<CareerContractProposal>();

        float topMgrMult = LifeAndEconomy.ActiveManager?.TopTeamNegotiationMultiplier ?? 1.0f;

        if (exceptionalSeason)
        {
            // Multiple multi-year (2-4 years) top-team proposals!
            foreach (var topTeam in ordered.Take(Math.Min(3, ordered.Count)))
            {
                int duration = topTeam.ChampionshipPosition == 1 ? 3 : 4;
                long salary = (long)MathF.Round((650_000 + (4 - topTeam.ChampionshipPosition) * 180_000) * topMgrMult);
                list.Add(new CareerContractProposal(
                    topTeam.ConstructorId,
                    topTeam.ConstructorName,
                    DriverContractRole.Titular,
                    duration,
                    salary,
                    PodiumBonusCareerMoney: 75_000,
                    topTeam.ChampionshipPosition,
                    topTeam.ProportionalPerformanceIndex));
            }
        }
        else
        {
            // Midfield / renewal + optional top-team negotiation opening if TopTeamContracts manager is hired
            if (topMgrMult > 1.15f && ordered.Count >= 3)
            {
                var p3 = ordered[2];
                list.Add(new CareerContractProposal(
                    p3.ConstructorId, p3.ConstructorName, DriverContractRole.Titular, 2,
                    380_000, 45_000, p3.ChampionshipPosition, p3.ProportionalPerformanceIndex));
            }

            var mid = ordered[ordered.Count / 2];
            var back = ordered[^1];
            list.Add(new CareerContractProposal(
                mid.ConstructorId, mid.ConstructorName, DriverContractRole.Titular, 2,
                210_000, 30_000, mid.ChampionshipPosition, mid.ProportionalPerformanceIndex));
            list.Add(new CareerContractProposal(
                back.ConstructorId, back.ConstructorName, DriverContractRole.TestDriver, 1,
                95_000, 15_000, back.ChampionshipPosition, back.ProportionalPerformanceIndex));
        }

        return list;
    }

    private void ApplySignedContract(CareerContractProposal contract)
    {
        CurrentConstructorId = contract.ConstructorId;
        CurrentConstructorName = contract.ConstructorName;
        CurrentRole = contract.Role;
        ContractSeasonsRemaining = contract.DurationSeasons;
        AnnualSalaryCareerMoney = contract.AnnualSalaryCareerMoney;
        PodiumBonusCareerMoney = contract.PodiumBonusCareerMoney;
    }

    private void EnsureCareerActive()
    {
        if (IsCareerEnded)
            throw new InvalidOperationException($"Carreira já encerrada: {CareerEndReasonPtBr}");
    }
}
