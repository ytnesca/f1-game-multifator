using System;

namespace F1SimCore.Physics.Streaming;

// Values describe inventory records verified by the host, never a client-provided flag.
public enum VehicleOrigin : byte { Unknown, CareerMoney, PremiumCurrency }

/// <summary>Pure admission rules for a session loaded from a modular collection.</summary>
public static class CompetitionPolicy
{
    public static bool CanEnterOnline(VehicleOrigin origin) => origin == VehicleOrigin.CareerMoney;

    public static string? TimeTrialPool(VehicleOrigin origin) => origin switch
    {
        VehicleOrigin.CareerMoney => "standard_career_vehicles",
        VehicleOrigin.PremiumCurrency => "exclusive_premium_only",
        _ => null
    };

    // Calendar-year eligibility. Reject impossible dates rather than inventing a debut
    // at an age outside 18–23. The host supplies a deterministic draw from its replay.
    public static int? DebutSeason(DateOnly birth, uint draw)
    {
        int first = System.Math.Max(1950, birth.Year + 18);
        int last = System.Math.Min(2026, birth.Year + 23);
        return first <= last ? first + (int)(draw % (uint)(last - first + 1)) : null;
    }

    // The host supplies the constructor and origin year from the season's meritGiftCar record.
    public static bool CanClaimTeamGiftCar(string requiredConstructorId, string driverConstructorId,
        int modelOriginYear, int completedSeasonYear, bool hasMerit) =>
        hasMerit && modelOriginYear >= 1950 && completedSeasonYear > modelOriginYear && completedSeasonYear <= 2026 &&
        !string.IsNullOrWhiteSpace(requiredConstructorId) && !string.IsNullOrWhiteSpace(driverConstructorId) &&
        string.Equals(requiredConstructorId, driverConstructorId, StringComparison.OrdinalIgnoreCase);

    public static bool CanClaimW11(string team, int season, bool hasMerit) =>
        CanClaimTeamGiftCar("mercedes", team, 2020, season, hasMerit);

    public static bool ChampionUsesNumberOne(uint draw) => (draw & 1) != 0;
}
