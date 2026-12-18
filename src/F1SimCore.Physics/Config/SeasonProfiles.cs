using System;
using System.IO;
using System.Text.Json;
using F1SimCore.Physics.Math;
using static F1SimCore.Physics.Config.TireCompoundType;
using static F1SimCore.Physics.Config.TireSupplierType;

namespace F1SimCore.Physics.Config;

/// <summary>Annual engineering estimates, read once on selection, never in the physics tick.</summary>
public static class SeasonProfiles
{
    public static int TeamCount(int year) => year == 2026 ? 11 : 10;

    // Teams are numbered performance slots. Model the suppliers present in each period
    // without assuming those slots identify named historical constructors.
    private static TireSupplierType SupplierFor(int year, int team) => year switch
    {
        1954 or 1955 when team % 3 == 0 => Continental,
        <= 1957 => team % 2 == 1 ? Pirelli : Englebert,
        1958 when team % 2 == 0 => Englebert,
        <= 1964 => Dunlop,
        <= 1970 when team % 3 == 0 => Dunlop,
        <= 1974 => team % 2 == 1 ? Goodyear : Firestone,
        <= 1976 => Goodyear,
        1981 or 1982 when team == 10 => Avon,
        >= 1981 and <= 1984 when team % 3 == 0 => Pirelli,
        <= 1984 => team % 2 == 1 ? Goodyear : Michelin,
        <= 1996 => Goodyear,
        <= 1998 => team % 2 == 1 ? Goodyear : Bridgestone,
        >= 2001 and <= 2006 when team % 2 == 0 => Michelin,
        <= 2010 => Bridgestone,
        _ => Pirelli
    };

    private static void ConfigureTireProfile(EraPhysicsConfig car, int year, int team)
    {
        car.TireSupplier = SupplierFor(year, team);
        // Independent integer cycles give reproducible chassis estimates across runtimes.
        // Team 1 keeps the reference heat balance regardless of upgrades.
        if (team == 1)
        {
            car.TireHeatGenerationScale = car.TireCoolingDuctEfficiency = 1f;
            car.FrontRearThermalBias = 0f;
            return;
        }
        car.TireHeatGenerationScale = 1f + 0.032f * (5 - (year * 7 + team * 3) % 11);
        car.FrontRearThermalBias = 0.025f * ((year * 5 + team * 7) % 13 - 6);
        car.TireCoolingDuctEfficiency = 1f + 0.010f * ((year * 3 + team * 5) % 17 - 8);
    }

    internal static JsonDocument ReadProfile(string key)
    {
        using Stream file = typeof(SeasonProfiles).Assembly.GetManifestResourceStream(key)
            ?? throw new InvalidDataException($"Perfil não encontrado: {key}");
        return JsonDocument.Parse(file);
    }

    public static EraPhysicsConfig Formula(EraPhysicsConfig basis, int year, int team = 1, float upgrades = 0f)
    {
        if (year < 1950 || year > 2026 || year < basis.YearStart || year > basis.YearEnd)
            throw new ArgumentOutOfRangeException(nameof(year));
        if (team < 1 || team > TeamCount(year)) throw new ArgumentOutOfRangeException(nameof(team));
        if (!(upgrades >= 0f && upgrades <= 1f)) throw new ArgumentOutOfRangeException(nameof(upgrades));

        using JsonDocument data = ReadProfile($"Seasons.{year}.json");
        var p = data.RootElement;
        if (p.GetProperty("year").GetInt32() != year) throw new InvalidDataException("Temporada inconsistente");
        float Value(string name) => p.GetProperty(name).GetSingle();

        // Every selection owns its list. Keep the order used by the garage, softest first through 2018.
        var car = basis.CopyForSeason(year switch
        {
            <= 1967 => [HistoricalBiasPly],
            <= 1982 => [WideSlickClassic, ExtremeWet],
            <= 1988 => [Soft, Medium, Hard, ExtremeWet],
            <= 1997 => [Soft, Medium, Hard, Intermediate, ExtremeWet],
            <= 2008 => [GroovedSoft, GroovedHard, Intermediate, ExtremeWet],
            <= 2015 => [Supersoft, Soft, Medium, Hard, Intermediate, ExtremeWet],
            <= 2017 => [Ultrasoft, Supersoft, Soft, Medium, Hard, Intermediate, ExtremeWet],
            2018 => [Hypersoft, Ultrasoft, Supersoft, Soft, Medium, Hard, Superhard, Intermediate, ExtremeWet],
            _ => [PirelliC1, PirelliC2, PirelliC3, PirelliC4, PirelliC5, Soft, Medium, Hard, Intermediate, ExtremeWet]
        });
        // Retain the benchmark tyre. AllowsCompound also accepts this legacy ID outside the selector.
        car.DefaultTireCompound = year switch
        {
            <= 1967 => HistoricalBiasPly,
            <= 1982 => WideSlickClassic,
            >= 1998 and <= 2008 => Grooved1998_2008,
            _ => Soft
        };
        ConfigureTireProfile(car, year, team);
        car.EraId = FormattableString.Invariant($"formula_{year}_team{team}_rd{upgrades:R}");
        car.YearStart = car.YearEnd = year;
        car.EraTitlePtBr = $"Temporada {year} • Equipe {team:D2}";
        car.IpSafeCarName = $"Fórmula {year} • Equipe {team:D2}";
        car.HistoricalFichaPtBr = $"Perfil anual estimado. Desenvolvimento da equipe {upgrades:P0}.";
        car.ReferenceBenchmarks = new() { HistoricalSourceCitation = $"Estimativa de engenharia • seasons/{year}.json" };

        float rank = (team - 1f) / (TeamCount(year) - 1);
        float mass = Value("mass");
        float massScale = mass / (basis.DryMassKg + basis.DefaultFuelLoadKg);
        car.DryMassKg = mass - car.DefaultFuelLoadKg;
        car.WheelbaseM = Value("wheelbase");
        car.FrontTrackM = car.RearTrackM = Value("track_width");
        car.CgHeightM = Value("cg_height");
        car.FrontWeightDistribution = Value("front_weight");
        car.WheelRadiusFrontM = car.WheelRadiusRearM = Value("wheel_radius");
        float lengthScale = car.WheelbaseM / basis.WheelbaseM;
        car.InertiaPitchKgM2 *= massScale * lengthScale * lengthScale;
        car.InertiaYawKgM2 *= massScale * lengthScale * lengthScale;
        car.InertiaRollKgM2 *= massScale;
        car.EraMechanicalGripScale = Value("grip") * (1f - 0.030f * rank + 0.009f * upgrades)
                                     / TireCompoundSpec.Get(car.DefaultTireCompound).BaseMuLat;
        float totalBrakeTorque = Value("brake_power") * mass * car.WheelRadiusFrontM;
        car.MaxBrakeTorqueFrontNm = totalBrakeTorque * car.DefaultBrakeBiasFront * 0.5f;
        car.MaxBrakeTorqueRearNm = totalBrakeTorque * (1f - car.DefaultBrakeBiasFront) * 0.5f;

        float aeroBalance = basis.BaseClFront / MathF.Max(0.001f, basis.BaseClFront + basis.BaseClRear);
        float lift = Value("downforce_area") * (1f - 0.102f * rank + 0.042f * upgrades)
                     / (car.FrontalAreaM2 * MathF.Max(1f, car.GroundEffectPeakMultiplier));
        car.BaseClFront = lift * aeroBalance;
        car.BaseClRear = lift * (1f - aeroBalance);
        car.BaseCd = Value("drag_area") * (1f + 0.022f * rank - 0.018f * upgrades) / car.FrontalAreaM2;
        if (year >= 2022) car.PorpoisingSensitivity = Value("porpoising") * (0.96f / 0.106f);
        car.Has2026ActiveAeroXZ = p.GetProperty("active_aero").GetBoolean();
        car.HasDrs = p.GetProperty("drs").GetBoolean();
        car.HasKers = year < 2014 && Value("ers_kw") > 0f;
        car.KersPowerKw = car.HasKers ? Value("ers_kw") : 0f;
        car.MguKPowerKw = year >= 2014 ? Value("ers_kw") : 0f;
        if (year is >= 2006 and <= 2013) car.EngineCylinderCount = 8;

        // Keep the shape of the period torque curve. Normalize peak ICE power separately from ERS.
        car.MaxRpm = Value("redline");
        float rpmScale = car.MaxRpm / basis.MaxRpm;
        car.IdleRpm *= rpmScale;
        float peakKw = 0f;
        foreach (float[] point in car.TorqueCurveRpmNm)
        {
            point[0] *= rpmScale;
            peakKw = MathF.Max(peakKw, point[0] * point[1] * DetMath.RpmToRadS * 0.001f);
        }
        if (peakKw <= 0f) throw new InvalidDataException("Curva de torque inválida");
        float powerScale = Value("power_kw") * (1f - 0.067f * rank + 0.026f * upgrades) / peakKw;
        foreach (float[] point in car.TorqueCurveRpmNm) point[1] *= powerScale;

        int count = p.GetProperty("gears").GetInt32();
        float topRatio = car.MaxRpm * DetMath.RpmToRadS * car.WheelRadiusRearM * 3.6f
                         / (Value("top_gear_kmh") * car.FinalDriveRatio);
        car.GearRatios.Clear();
        for (int g = 0; g < count; g++)
            car.GearRatios.Add(topRatio / DetMath.Lerp(0.34f + 0.0125f * (count - 4), 1f, g / (count - 1f)));
        if (!p.GetProperty("adjustable_gears").GetBoolean()) car.AllowedSetupParameters.Remove("final_drive_scale");
        return car;
    }

    public static EraPhysicsConfig GolfGti() => new()
    {
        EraId = "vw_golf_gti", YearStart = 2020, YearEnd = 2020, EraNumber = 13,
        EraTitlePtBr = "Coleção • Hatch esportivo FWD", IpSafeCarName = "GTI 2.0 • FWD",
        HistoricalFichaPtBr = "2.0 turbo, tração dianteira, pneus de rua, câmbio manual de seis marchas.",
        ReferenceBenchmarks = new() { HistoricalSourceCitation = "Estimativa Mk8 de 180 kW e 1.365 kg em ordem de marcha" },
        HudStyle = HudEraStyle.ModernOled_2009_2026, PrimaryLiveryHex = 0xDE3322,
        DryMassKg = 1335, MaxFuelTankKg = 38, DefaultFuelLoadKg = 30,
        FrontWheelDrive = true, WheelbaseM = 2.636f, FrontTrackM = 1.54f, RearTrackM = 1.54f,
        FrontWeightDistribution = 0.61f, CgHeightM = 0.52f, MaxSteerAngleDeg = 32f,
        InertiaPitchKgM2 = 2020, InertiaYawKgM2 = 2200, InertiaRollKgM2 = 590,
        WheelRadiusFrontM = 0.322f, WheelRadiusRearM = 0.322f, PlankThicknessM = 0,
        FrontSpringRateNPerM = 36500, RearSpringRateNPerM = 30000, SuspensionTravelM = 0.17f,
        NominalRideHeightFrontM = 0.132f, NominalRideHeightRearM = 0.136f,
        StaticCamberFrontRad = -0.014f, StaticCamberRearRad = -0.020f,
        SlowBumpNsPerM = 2500, FastBumpNsPerM = 1650, SlowReboundNsPerM = 3900, FastReboundNsPerM = 2400,
        FrontArbRateNPerM = 14000, RearArbRateNPerM = 11000, AntiDiveFraction = 0.1f, AntiSquatFraction = 0.08f,
        FrontalAreaM2 = 2.21f, BaseCd = 0.312f,
        EngineLayoutLabel = "2.0 turbo", EngineCylinderCount = 4, IdleRpm = 850, MaxRpm = 6700,
        TorqueCurveRpmNm = [[850, 125], [1500, 270], [1800, 370], [4500, 370], [5000, 344], [6200, 277], [6700, 237]],
        EngineBrakingTorqueNm = 44f, IsTurbocharged = true, TurboLagTimeConstantSec = 0.18f,
        TurboSpoolThresholdRpm = 1650, MinBoostBar = 1f, MaxBoostBar = 2.1f, DefaultBoostBar = 2.1f,
        BaseFuelBurnKgPerMinFullThrottle = 0.8f, GearboxType = GearboxMechanismType.ManualHPattern,
        ShiftDurationSec = 0.29f, FinalDriveRatio = 1f, GearRatios = [13.92f, 8.37f, 5.73f, 4.23f, 3.37f, 2.83f],
        DiffPreloadNm = 45f, DiffPowerLockFraction = 0.28f, DiffCoastLockFraction = 0.12f,
        BrakeType = BrakeMaterialType.VentedSteelDisc, MaxBrakeTorqueFrontNm = 1880f, MaxBrakeTorqueRearNm = 930f,
        DefaultBrakeBiasFront = 0.67f, BrakeOptimalTempC = 160, BrakeFadeStartTempC = 510,
        DefaultTireCompound = TireCompoundType.StreetPerformance,
        AllowedTireCompounds = [TireCompoundType.StreetPerformance],
        AllowedSetupParameters = ["brake_bias_front", "spring_stiffness_scale", "diff_power_lock"]
    };
}
