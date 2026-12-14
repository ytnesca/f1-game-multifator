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

    // A reward is granted after completing 2020, so 2021 is its first usable season.
    public static bool CanClaimW11(string team, int season, bool hasMerit) =>
        hasMerit && team == "Mercedes" && season is > 2020 and <= 2026;

    public static bool ChampionUsesNumberOne(uint draw) => (draw & 1) != 0;
}
