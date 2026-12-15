using System;
using System.Collections.Generic;
using System.Linq;
using F1Sim.Core;
using F1SimCore.Physics.Streaming;

namespace F1Sim.TrophiesCollection;

public enum TrophySourceMode : byte
{
    CareerMode = 0,
    GrandPrixMode = 1
}

public sealed record HistoricalTrophyAward(
    string TrophyId,
    int SeasonYear,
    int RoundNumber,
    string OfficialRaceName,
    string CircuitId,
    int FinishingPosition,
    TrophySourceMode EarnedInMode,
    string Model3DPath);

public sealed record TeamMeritGiftedCarRecord(
    string GiftCarId,
    string DisplayName,
    string AwardingConstructorId,
    string AwardingConstructorName,
    int ModelOriginYear,
    int AwardedAfterSeasonYear,
    string MeritJustificationPtBr);

/// <summary>
/// Historical 3D Trophy Gallery &amp; Exclusive Team-Gifted F1 Car Collection (<c>/src/TrophiesCollection/</c>):
/// - Trophies are strictly validated against real historical Grand Prix calendars (<see cref="HistoricalSeasonRepository"/>),
///   blocking impossible editions such as Interlagos 1950 or Madrid 2025.
/// - Team-gifted F1 cars require genuine sporting merit (never granted on dismissal), exact constructor identity,
///   and strict chronological eligibility (e.g., Mercedes W11 strictly via <see cref="CompetitionPolicy.CanClaimW11"/>:
///   only Mercedes, only after 2020 completion, never Ferrari or pre-2021).
/// </summary>
public sealed class TrophiesAndTeamGiftCollectionService
{
    private static readonly IReadOnlyList<(string GiftCarId, string DisplayName, string RequiredConstructorId, string CanonicalTeamName, int OriginYear)>
        OfficialConstructorGiftCatalog = new[]
        {
            ("mercedes_w11_2020", "Mercedes-AMG F1 W11 EQ Performance (2020)", "mercedes", "Mercedes", 2020),
            ("ferrari_f2004_2004", "Scuderia Ferrari F2004 V10 (2004)", "ferrari", "Ferrari", 2004),
            ("mclaren_mp4_4_1988", "McLaren-Honda MP4/4 Turbo (1988)", "mclaren", "McLaren", 1988),
            ("williams_fw14b_1992", "Williams-Renault FW14B Active (1992)", "williams", "Williams", 1992),
            ("red_bull_rb19_2023", "Red Bull Racing RB19 Venturi (2023)", "red_bull", "Red Bull", 2023),
            ("alfa_158_1950", "Alfa Romeo 158 Alfetta Compressore (1950)", "alfa", "Alfa Romeo", 1950)
        };

    private readonly HistoricalSeasonRepository _repository;
    private readonly List<HistoricalTrophyAward> _trophies = new();
    private readonly Dictionary<string, TeamMeritGiftedCarRecord> _giftedCars = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<HistoricalTrophyAward> EarnedTrophies => _trophies;
    public IReadOnlyDictionary<string, TeamMeritGiftedCarRecord> GiftedF1Collection => _giftedCars;

    public TrophiesAndTeamGiftCollectionService(HistoricalSeasonRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        _repository = repository;
    }

    public HistoricalTrophyAward AwardGrandPrixTrophy(
        int seasonYear,
        string circuitId,
        int finishingPosition,
        TrophySourceMode sourceMode)
    {
        if (finishingPosition is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(finishingPosition), "Troféus de pódio exigem classificação entre P1 e P3.");

        var calendar = _repository.GetCalendar(seasonYear);
        var round = calendar.Rounds.FirstOrDefault(r =>
            string.Equals(r.CircuitId, circuitId?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(
                $"Anacronismo de troféu bloqueado: o circuito '{circuitId}' não sediou etapa oficial na temporada {seasonYear}.");

        string trophyId = $"trophy_{seasonYear}_r{round.Round:D2}_{round.CircuitId}_p{finishingPosition}";
        var award = new HistoricalTrophyAward(
            trophyId,
            seasonYear,
            round.Round,
            round.OfficialRaceName,
            round.CircuitId,
            finishingPosition,
            sourceMode,
            $"assets/trophies/{seasonYear}_{round.CircuitId}_p{finishingPosition}.glb");

        _trophies.Add(award);
        return award;
    }

    public bool TryEvaluateAndGrantTeamGiftCar(
        string giftCarId,
        string driverConstructorId,
        int currentPostCompletionSeasonYear,
        bool wasDismissedForPoorPerformance,
        int seasonsCompletedWithTeam,
        int winsWithTeam,
        bool wonWorldTitleWithTeam,
        out TeamMeritGiftedCarRecord? grantedRecord,
        out string denialReasonPtBr)
    {
        grantedRecord = null;
        var entry = OfficialConstructorGiftCatalog.FirstOrDefault(g =>
            string.Equals(g.GiftCarId, giftCarId, StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrEmpty(entry.GiftCarId))
        {
            denialReasonPtBr = $"Carro presenteável '{giftCarId}' não cadastrado.";
            return false;
        }

        bool hasMerit = !wasDismissedForPoorPerformance &&
                        (wonWorldTitleWithTeam || winsWithTeam >= 3 || (seasonsCompletedWithTeam >= 2 && winsWithTeam >= 1));

        // Delegate W11 directly to Codex's CompetitionPolicy.CanClaimW11 for 100% single-source truth!
        if (string.Equals(entry.GiftCarId, "mercedes_w11_2020", StringComparison.OrdinalIgnoreCase))
        {
            string normalizedTeam = string.Equals(driverConstructorId, "mercedes", StringComparison.OrdinalIgnoreCase)
                ? "Mercedes"
                : driverConstructorId;

            if (!CompetitionPolicy.CanClaimW11(normalizedTeam, currentPostCompletionSeasonYear, hasMerit))
            {
                denialReasonPtBr = "Inelegível para Mercedes W11: exige equipe Mercedes, temporada concluída após 2020 (>= 2021) e mérito esportivo real sem demissão.";
                return false;
            }
        }
        else
        {
            if (!hasMerit)
            {
                denialReasonPtBr = "Mérito insuficiente ou piloto demitido por mau desempenho.";
                return false;
            }
            if (!string.Equals(driverConstructorId, entry.RequiredConstructorId, StringComparison.OrdinalIgnoreCase))
            {
                denialReasonPtBr = $"Vínculo inválido: '{entry.DisplayName}' só pode ser presenteado pela construtora '{entry.CanonicalTeamName}'.";
                return false;
            }
            if (currentPostCompletionSeasonYear <= entry.OriginYear ||
                currentPostCompletionSeasonYear > HistoricalSeasonRepository.LastSeasonYear)
            {
                denialReasonPtBr = $"Incompatibilidade temporal: '{entry.DisplayName}' só pode ser entregue após a conclusão da temporada {entry.OriginYear}.";
                return false;
            }
        }

        string meritSummary = wonWorldTitleWithTeam
            ? $"Título Mundial conquistado pela {entry.CanonicalTeamName}"
            : $"{winsWithTeam} vitórias e {seasonsCompletedWithTeam} temporada(s) de mérito pela {entry.CanonicalTeamName}";

        grantedRecord = new TeamMeritGiftedCarRecord(
            entry.GiftCarId,
            entry.DisplayName,
            entry.RequiredConstructorId,
            entry.CanonicalTeamName,
            entry.OriginYear,
            currentPostCompletionSeasonYear,
            meritSummary);

        _giftedCars[entry.GiftCarId] = grantedRecord;
        denialReasonPtBr = string.Empty;
        return true;
    }
}
