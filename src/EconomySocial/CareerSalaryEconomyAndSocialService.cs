using System;
using System.Collections.Generic;
using System.Linq;
using F1Sim.Core;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Streaming;

namespace F1Sim.EconomySocial;

public enum ManagerSpecialization : byte
{
    TopTeamContracts = 1,
    CommercialSponsorships = 2,
    CompetitivenessIntelligence = 3
}

public enum SocialPostType : byte
{
    PaddockPhoto = 0,
    VariedLifestyleContent = 1,
    SensualPublication = 2
}

public enum SmartphoneTierLevel : byte
{
    BasicEntryPhone = 0,
    MidRangeDualLens = 1,
    ProCameraFlagship = 2,
    UltraCinemaStudioPhone = 3
}

public sealed record HelmetEditorTierSpec(
    int TierLevel,
    string NamePtBr,
    long UpgradeCostCareerMoney,
    int MaxColorSlots,
    int MaxDecalLayers,
    bool UnlocksMetallicAndCarbonFinishes);

public sealed record SpecializedManagerProfile(
    string ManagerId,
    string FullName,
    ManagerSpecialization Specialization,
    long AnnualFeeCareerMoney,
    float TopTeamNegotiationMultiplier,
    float CommercialRevenueMultiplier,
    float DominantCarForecastAccuracy01,
    string DescriptionPtBr);

public sealed record OffTrackClothingItem(
    string ClothingId,
    string NamePtBr,
    string StyleCategory,
    long PriceCareerMoney,
    float SocialEngagementBonus01);

public sealed record SmartphoneSpec(
    string PhoneId,
    SmartphoneTierLevel Tier,
    string ModelNamePtBr,
    long PriceCareerMoney,
    float PhotoQualityMultiplier,
    float EngagementMultiplier);

public sealed record SocialMediaPostResult(
    int PostId,
    SocialPostType PostType,
    string CaptionPtBr,
    SmartphoneTierLevel PhoneTierUsed,
    float PhotoQualityScore,
    long LikesReceived,
    long NewFollowersGained,
    long TotalFollowersAfterPost);

public sealed record CareerDrivableVehicleSpec(
    string VehicleId,
    string DisplayName,
    long PriceCareerMoney,
    bool IsFrontWheelDrive,
    Func<EraPhysicsConfig> BuildPhysicsSpec)
{
    public VehicleOrigin Origin => VehicleOrigin.CareerMoney;
    public bool AllowedInMultiplayerOnline => CompetitionPolicy.CanEnterOnline(Origin);
    public string TimeTrialLeaderboardPool => CompetitionPolicy.TimeTrialPool(Origin)!;
}

/// <summary>
/// Strictly isolated Career Salary Wallet (<c>CareerMoney</c>).
/// Earned ONLY via team contracts, driver salaries, podium bonuses, and commercial sponsorships.
/// Zero real-money purchase endpoints and zero conversion routes to/from <c>PremiumCurrency</c>.
/// </summary>
public sealed class CareerMoneyWallet
{
    public long Balance { get; private set; }
    public long LifetimeEarned { get; private set; }
    public long LifetimeSpent { get; private set; }

    public CareerMoneyWallet(long initialSigningAdvance = 0L)
    {
        if (initialSigningAdvance < 0)
            throw new ArgumentOutOfRangeException(nameof(initialSigningAdvance));
        Balance = initialSigningAdvance;
        LifetimeEarned = initialSigningAdvance;
    }

    public void CreditSalaryOrSponsorship(long amount, string sourceAuditTag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceAuditTag);
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Créditos salariais devem ser positivos.");
        if (sourceAuditTag.Contains("REAL_MONEY", StringComparison.OrdinalIgnoreCase) ||
            sourceAuditTag.Contains("PREMIUM", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Violação de isolamento econômico: proibido injetar dinheiro real ou moeda premium em CareerMoney.");
        }

        Balance = checked(Balance + amount);
        LifetimeEarned = checked(LifetimeEarned + amount);
    }

    public void DebitCareerPurchase(long cost, string itemAuditTag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemAuditTag);
        if (cost <= 0)
            throw new ArgumentOutOfRangeException(nameof(cost));
        if (itemAuditTag.Contains("PREMIUM", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Violação de isolamento econômico: proibido converter CareerMoney em PremiumCurrency.");
        if (Balance < cost)
            throw new InvalidOperationException($"Saldo insuficiente de CareerMoney: necessário CR$ {cost}, atual CR$ {Balance}.");

        Balance -= cost;
        LifetimeSpent = checked(LifetimeSpent + cost);
    }
}

/// <summary>
/// Practical Salary Economy &amp; Public Life Hub (<c>/src/EconomySocial/</c>):
/// 1. Progressive Custom Helmet Editor (Levels 1..5 unlocked with salary)
/// 2. Specialized Managers (strictly locked in Year 1; available from Year 2; no 'most expensive = best at all')
/// 3. Off-Track Wardrobe beyond team race suits
/// 4. Simplified Social Network (BitLife / Instagram style: photos, varied content, sensual posts, buying followers) + Smartphones
/// 5. Drivable Collection Vehicles bought with salary (incl. Volkswagen Golf GTI FWD usable in Time Trial &amp; Online Multiplayer).
/// </summary>
public sealed class CareerLifeAndEconomyHub
{
    public static readonly IReadOnlyList<HelmetEditorTierSpec> HelmetEditorTiers = new[]
    {
        new HelmetEditorTierSpec(1, "Nível 1 — Pintura Básica de Estreia", 0, 3, 2, false),
        new HelmetEditorTierSpec(2, "Nível 2 — Aerografia Multi-Faixas", 35_000, 6, 5, false),
        new HelmetEditorTierSpec(3, "Nível 3 — Acabamento Metálico & Cromado", 95_000, 10, 9, true),
        new HelmetEditorTierSpec(4, "Nível 4 — Fibra de Carbono Exposta & Flocos", 210_000, 16, 14, true),
        new HelmetEditorTierSpec(5, "Nível 5 — Estúdio Custom Master Ilimitado", 420_000, 32, 24, true)
    };

    /// <summary>
    /// Notice non-dominated specialization trade-offs: the highest fee does NOT grant commercial or forecast bonuses!
    /// </summary>
    public static readonly IReadOnlyList<SpecializedManagerProfile> ManagersCatalog = new[]
    {
        new SpecializedManagerProfile(
            "mgr_top_teams",
            "Marco Bellini",
            ManagerSpecialization.TopTeamContracts,
            AnnualFeeCareerMoney: 160_000,
            TopTeamNegotiationMultiplier: 1.32f,
            CommercialRevenueMultiplier: 1.00f,
            DominantCarForecastAccuracy01: 0.30f,
            "Especialista em Contratos com Equipes de Ponta: amplia moderadamente (+32%) chances de negociação com equipes líderes."),
        new SpecializedManagerProfile(
            "mgr_commercial",
            "Camila Vasconcelos",
            ManagerSpecialization.CommercialSponsorships,
            AnnualFeeCareerMoney: 115_000,
            TopTeamNegotiationMultiplier: 1.00f,
            CommercialRevenueMultiplier: 1.55f,
            DominantCarForecastAccuracy01: 0.30f,
            "Especialista em Patrocínios e Oportunidades Comerciais: amplia em +55% receitas comerciais e bônus de imagem."),
        new SpecializedManagerProfile(
            "mgr_competitiveness_intel",
            "Dr. Henrik Lindqvist",
            ManagerSpecialization.CompetitivenessIntelligence,
            AnnualFeeCareerMoney: 140_000,
            TopTeamNegotiationMultiplier: 1.00f,
            CommercialRevenueMultiplier: 1.00f,
            DominantCarForecastAccuracy01: 0.86f,
            "Especialista em Inteligência de Competitividade: 86% de precisão ao prever qual construtora terá o carro dominante no ano seguinte.")
    };

    public static readonly IReadOnlyList<OffTrackClothingItem> ClothingCatalog = new[]
    {
        new OffTrackClothingItem("cloth_paddock_street", "Conjunto Streetwear Paddock", "Casual", 4_500, 0.05f),
        new OffTrackClothingItem("cloth_tailored_blazer", "Blazer Alfaiataria Milão", "Executivo", 18_000, 0.12f),
        new OffTrackClothingItem("cloth_monaco_yacht", "Coleção Riviera & Óculos Polarizados", "Luxo", 42_000, 0.22f),
        new OffTrackClothingItem("cloth_gala_fia", "Traje de Gala Premiação Mundial", "Gala", 75_000, 0.30f)
    };

    public static readonly IReadOnlyList<SmartphoneSpec> SmartphoneCatalog = new[]
    {
        new SmartphoneSpec("phone_basic_0", SmartphoneTierLevel.BasicEntryPhone, "Celular Básico Padrão (720p)", 0, 1.00f, 1.00f),
        new SmartphoneSpec("phone_dual_1", SmartphoneTierLevel.MidRangeDualLens, "Smartphone Lente Dupla HDR", 3_800, 1.35f, 1.40f),
        new SmartphoneSpec("phone_pro_2", SmartphoneTierLevel.ProCameraFlagship, "Flagship Pro Telefoto 4K", 11_500, 1.85f, 1.95f),
        new SmartphoneSpec("phone_ultra_3", SmartphoneTierLevel.UltraCinemaStudioPhone, "Ultra Cinema ProRAW 8K", 26_000, 2.50f, 2.75f)
    };

    public static readonly IReadOnlyList<CareerDrivableVehicleSpec> SalaryVehicleDealership = new[]
    {
        new CareerDrivableVehicleSpec(
            "vw_golf_gti",
            "Volkswagen Golf GTI 2.0 TSI (FWD)",
            PriceCareerMoney: 48_000,
            IsFrontWheelDrive: true,
            BuildPhysicsSpec: SeasonProfiles.GolfGti),
        new CareerDrivableVehicleSpec(
            "stuttgart_gt_clubsport",
            "Stuttgart GT Clubsport 4.0 RWD",
            PriceCareerMoney: 245_000,
            IsFrontWheelDrive: false,
            BuildPhysicsSpec: BuildClubsportRwdSpec)
    };

    private readonly HashSet<string> _ownedClothingIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CareerDrivableVehicleSpec> _ownedSalaryVehicles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SocialMediaPostResult> _socialFeed = new();

    public CareerMoneyWallet Wallet { get; }
    public int CurrentHelmetEditorTier { get; private set; } = 1;
    public SpecializedManagerProfile? ActiveManager { get; private set; }
    public SmartphoneSpec EquippedSmartphone { get; private set; } = SmartphoneCatalog[0];
    public string? EquippedCasualClothingId { get; private set; }
    public long FollowersCount { get; private set; } = 1_200;

    public IReadOnlyCollection<string> OwnedClothingIds => _ownedClothingIds;
    public IReadOnlyDictionary<string, CareerDrivableVehicleSpec> OwnedSalaryVehicles => _ownedSalaryVehicles;
    public IReadOnlyList<SocialMediaPostResult> SocialFeed => _socialFeed;

    public CareerLifeAndEconomyHub(CareerMoneyWallet wallet)
    {
        ArgumentNullException.ThrowIfNull(wallet);
        Wallet = wallet;
    }

    public HelmetEditorTierSpec GetCurrentHelmetEditorSpec() => HelmetEditorTiers[CurrentHelmetEditorTier - 1];

    public HelmetEditorTierSpec UpgradeHelmetEditorNextTier()
    {
        if (CurrentHelmetEditorTier >= HelmetEditorTiers.Count)
            throw new InvalidOperationException("O Editor de Capacetes já atingiu o nível máximo.");

        var nextSpec = HelmetEditorTiers[CurrentHelmetEditorTier];
        Wallet.DebitCareerPurchase(nextSpec.UpgradeCostCareerMoney, $"HELMET_EDITOR_TIER_{nextSpec.TierLevel}");
        CurrentHelmetEditorTier = nextSpec.TierLevel;
        return nextSpec;
    }

    /// <summary>
    /// Enforces Year-1 prohibition from <c>schemas/economy_isolation_contract.json</c> (<c>manager_hiring_allowed_in_year_1: false</c>).
    /// </summary>
    public SpecializedManagerProfile HireSpecializedManager(string managerId, int currentCareerYearNumber)
    {
        if (currentCareerYearNumber < 2)
            throw new InvalidOperationException("Regra de Carreira: é proibido contratar empresários no 1º ano (disponível apenas a partir do 2º ano).");

        var manager = ManagersCatalog.FirstOrDefault(m => string.Equals(m.ManagerId, managerId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Empresário '{managerId}' não encontrado.");

        Wallet.DebitCareerPurchase(manager.AnnualFeeCareerMoney, $"HIRE_MANAGER_{manager.ManagerId}_Y{currentCareerYearNumber}");
        ActiveManager = manager;
        return manager;
    }

    /// <summary>
    /// Uses the Competitiveness Intelligence specialist (when hired) to predict next season's dominant constructor.
    /// </summary>
    public string PredictNextSeasonDominantConstructor(HistoricalSeasonDto nextSeasonTruth, float deterministicRoll01)
    {
        ArgumentNullException.ThrowIfNull(nextSeasonTruth);
        float accuracy = ActiveManager?.DominantCarForecastAccuracy01 ?? 0.30f;
        var ordered = nextSeasonTruth.Constructors.OrderBy(c => c.ChampionshipPosition).ToList();
        if (ordered.Count == 0) return string.Empty;

        if (deterministicRoll01 <= accuracy || ordered.Count == 1)
            return ordered[0].ConstructorId;

        int fallbackIdx = Math.Min(ordered.Count - 1, 1 + (int)(deterministicRoll01 * 3f));
        return ordered[fallbackIdx].ConstructorId;
    }

    public OffTrackClothingItem PurchaseAndEquipClothing(string clothingId)
    {
        var item = ClothingCatalog.FirstOrDefault(c => string.Equals(c.ClothingId, clothingId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Roupa '{clothingId}' não encontrada.");

        if (!_ownedClothingIds.Contains(item.ClothingId))
        {
            Wallet.DebitCareerPurchase(item.PriceCareerMoney, $"WARDROBE_{item.ClothingId}");
            _ownedClothingIds.Add(item.ClothingId);
        }

        EquippedCasualClothingId = item.ClothingId;
        return item;
    }

    public SmartphoneSpec PurchaseSmartphone(string phoneId)
    {
        var phone = SmartphoneCatalog.FirstOrDefault(p => string.Equals(p.PhoneId, phoneId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Celular '{phoneId}' não encontrado.");

        if (phone.Tier <= EquippedSmartphone.Tier)
            throw new InvalidOperationException("O piloto já possui um celular igual ou superior.");

        Wallet.DebitCareerPurchase(phone.PriceCareerMoney, $"SMARTPHONE_{phone.PhoneId}");
        EquippedSmartphone = phone;
        return phone;
    }

    public SocialMediaPostResult PublishSocialMediaPost(SocialPostType postType, string captionPtBr)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(captionPtBr);

        float baseEngagement = postType switch
        {
            SocialPostType.PaddockPhoto => 380f,
            SocialPostType.VariedLifestyleContent => 520f,
            SocialPostType.SensualPublication => 1_250f, // Higher viral reach (BitLife/Instagram style)
            _ => 350f
        };

        float outfitBonus = 1f;
        if (EquippedCasualClothingId != null)
        {
            var outfit = ClothingCatalog.First(c => c.ClothingId == EquippedCasualClothingId);
            outfitBonus += outfit.SocialEngagementBonus01;
        }

        float photoQuality = 50f * EquippedSmartphone.PhotoQualityMultiplier;
        long newFollowers = (long)MathF.Round(baseEngagement * EquippedSmartphone.EngagementMultiplier * outfitBonus);
        long likes = (long)MathF.Round((FollowersCount * 0.14f + newFollowers * 1.8f) * EquippedSmartphone.PhotoQualityMultiplier);

        FollowersCount = checked(FollowersCount + newFollowers);
        var record = new SocialMediaPostResult(
            _socialFeed.Count + 1,
            postType,
            captionPtBr.Trim(),
            EquippedSmartphone.Tier,
            photoQuality,
            likes,
            newFollowers,
            FollowersCount);

        _socialFeed.Add(record);
        return record;
    }

    public long BuyFollowersPackage(long followersToAdd, long costCareerMoney)
    {
        if (followersToAdd <= 0) throw new ArgumentOutOfRangeException(nameof(followersToAdd));
        Wallet.DebitCareerPurchase(costCareerMoney, $"SOCIAL_BUY_FOLLOWERS_{followersToAdd}");
        FollowersCount = checked(FollowersCount + followersToAdd);
        return FollowersCount;
    }

    public CareerDrivableVehicleSpec PurchaseDrivableCollectionVehicle(string vehicleId)
    {
        var spec = SalaryVehicleDealership.FirstOrDefault(v => string.Equals(v.VehicleId, vehicleId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Veículo '{vehicleId}' não encontrado na concessionária de CareerMoney.");

        if (_ownedSalaryVehicles.ContainsKey(spec.VehicleId))
            throw new InvalidOperationException($"O veículo '{spec.DisplayName}' já pertence à coleção do piloto.");

        Wallet.DebitCareerPurchase(spec.PriceCareerMoney, $"BUY_COLLECTION_VEHICLE_{spec.VehicleId}");
        _ownedSalaryVehicles[spec.VehicleId] = spec;
        return spec;
    }

    private static EraPhysicsConfig BuildClubsportRwdSpec()
    {
        var gti = SeasonProfiles.GolfGti();
        gti.EraId = "stuttgart_gt_clubsport";
        gti.IpSafeCarName = "Stuttgart GT Clubsport 4.0 RWD";
        gti.FrontWheelDrive = false;
        gti.DryMassKg = 1410f;
        gti.FrontWeightDistribution = 0.39f;
        gti.EngineCylinderCount = 6;
        gti.MaxRpm = 8800f;
        gti.IsTurbocharged = false;
        return gti;
    }
}
