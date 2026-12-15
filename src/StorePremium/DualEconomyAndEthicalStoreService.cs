using System;
using System.Collections.Generic;
using System.Linq;
using F1Sim.EconomySocial;
using F1SimCore.Physics.Streaming;

namespace F1Sim.StorePremium;

public enum PremiumStoreCategory : byte
{
    HistoricalLegendHelmetReplica = 0,
    SpecialPodiumCelebration = 1,
    ExclusiveTimeTrialVehicle = 2
}

public sealed record PremiumCurrencyRechargePack(
    string PackId,
    string TitlePtBr,
    decimal FiatPriceBrl,
    long GrantedPremiumCurrency);

public sealed record PremiumStoreCatalogItem(
    string ItemId,
    PremiumStoreCategory Category,
    string DisplayNamePtBr,
    string InspiredLegendOrTag,
    long PricePremiumCurrency,
    string GlbAssetPath,
    string UiComplianceBadgePtBr);

public sealed record TimeTrialLapRecord(
    string PlayerName,
    string VehicleId,
    string CircuitId,
    int LapTimeMilliseconds,
    string LeaderboardPool);

public interface IRealMoneyBillingGateway
{
    bool ValidateSignedStoreReceipt(string packId, string signedReceiptToken);
}

public sealed class SandboxSignedReceiptBillingGateway : IRealMoneyBillingGateway
{
    public const string RequiredReceiptPrefix = "VERIFIED_FIAT_RECEIPT_";

    public bool ValidateSignedStoreReceipt(string packId, string signedReceiptToken) =>
        !string.IsNullOrWhiteSpace(packId) &&
        !string.IsNullOrWhiteSpace(signedReceiptToken) &&
        signedReceiptToken.StartsWith(RequiredReceiptPrefix, StringComparison.Ordinal) &&
        signedReceiptToken.Contains(packId, StringComparison.Ordinal);
}

/// <summary>
/// Strictly isolated <c>PremiumCurrency</c> wallet.
/// Per <c>schemas/economy_isolation_contract.json</c>:
/// - Acquired EXCLUSIVELY with real money via verified currency recharge packs.
/// - ZERO gameplay/salary/reward credit methods.
/// - ZERO conversion methods to or from <see cref="CareerMoneyWallet"/>.
/// </summary>
public sealed class PremiumCurrencyVault
{
    public static readonly IReadOnlyList<PremiumCurrencyRechargePack> RechargePacks = new[]
    {
        new PremiumCurrencyRechargePack("pm_pack_500", "Pacote 500 Créditos Premium", 14.90m, 500),
        new PremiumCurrencyRechargePack("pm_pack_1500", "Pacote 1.500 Créditos Premium", 39.90m, 1_500),
        new PremiumCurrencyRechargePack("pm_pack_4000", "Pacote 4.000 Créditos Premium", 94.90m, 4_000),
        new PremiumCurrencyRechargePack("pm_pack_9500", "Pacote 9.500 Créditos Premium", 199.90m, 9_500)
    };

    private readonly IRealMoneyBillingGateway _billingGateway;
    private readonly HashSet<string> _consumedReceipts = new(StringComparer.Ordinal);

    public long Balance { get; private set; }
    public int VerifiedFiatTransactionsCount { get; private set; }

    public PremiumCurrencyVault(IRealMoneyBillingGateway? billingGateway = null)
    {
        _billingGateway = billingGateway ?? new SandboxSignedReceiptBillingGateway();
    }

    public long RechargeViaVerifiedRealMoneyPack(string packId, string signedFiatReceiptToken)
    {
        var pack = RechargePacks.FirstOrDefault(p => string.Equals(p.PackId, packId, StringComparison.Ordinal))
            ?? throw new KeyNotFoundException($"Pacote de recarga '{packId}' inexistente.");

        if (!_billingGateway.ValidateSignedStoreReceipt(pack.PackId, signedFiatReceiptToken))
            throw new InvalidOperationException("Recibo de pagamento real inválido ou não autorizado.");

        if (!_consumedReceipts.Add(signedFiatReceiptToken))
            throw new InvalidOperationException("Recibo de recarga já utilizado anteriormente (proteção anti-replay).");

        Balance = checked(Balance + pack.GrantedPremiumCurrency);
        VerifiedFiatTransactionsCount++;
        return Balance;
    }

    internal void DebitForPremiumStoreItemOnly(long amountPremiumCurrency)
    {
        if (amountPremiumCurrency <= 0)
            throw new ArgumentOutOfRangeException(nameof(amountPremiumCurrency));
        if (Balance < amountPremiumCurrency)
            throw new InvalidOperationException(
                $"Saldo insuficiente de PremiumCurrency: necessário PM {amountPremiumCurrency}, disponível PM {Balance}.");

        Balance -= amountPremiumCurrency;
    }
}

/// <summary>
/// Ethical Zero Pay-to-Win Store (<c>/src/StorePremium/</c>):
/// - Every store item is purchasable ONLY using <see cref="PremiumCurrencyVault"/> (direct real-money item purchases are forbidden).
/// - Includes historical legend helmet replicas (Senna, Schumacher, Alonso, Hamilton, Räikkönen, Leclerc, Prost, Fangio, Lauda, Piquet)
///   and special celebrations.
/// - Exclusive <c>PremiumCurrency</c> vehicles are strictly blocked from Online Multiplayer via <see cref="CompetitionPolicy.CanEnterOnline"/>
///   and isolated in <c>exclusive_premium_only</c> Time Trial leaderboards.
/// </summary>
public sealed class EthicalPremiumStoreService
{
    public const string ExclusiveVehicleBadgePtBr = "Apenas Time Trial Exclusivo — Bloqueado no Multiplayer";

    public static readonly IReadOnlyList<PremiumStoreCatalogItem> Catalog = new[]
    {
        // Historical Legend Helmet Replicas
        new PremiumStoreCatalogItem("helmet_legend_senna", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Ayrton Senna", "Ayrton Senna", 950,
            "assets/helmets_store/helmet_legend_senna.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_schumacher", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Michael Schumacher", "Michael Schumacher", 950,
            "assets/helmets_store/helmet_legend_schumacher.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_alonso", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Fernando Alonso", "Fernando Alonso", 850,
            "assets/helmets_store/helmet_legend_alonso.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_hamilton", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Lewis Hamilton", "Lewis Hamilton", 950,
            "assets/helmets_store/helmet_legend_hamilton.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_raikkonen", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Kimi Räikkönen", "Kimi Räikkönen", 850,
            "assets/helmets_store/helmet_legend_raikkonen.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_leclerc", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Charles Leclerc", "Charles Leclerc", 800,
            "assets/helmets_store/helmet_legend_leclerc.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_prost", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Alain Prost", "Alain Prost", 900,
            "assets/helmets_store/helmet_legend_prost.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_fangio", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Juan Manuel Fangio", "Juan Manuel Fangio", 900,
            "assets/helmets_store/helmet_legend_fangio.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_lauda", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Niki Lauda", "Niki Lauda", 850,
            "assets/helmets_store/helmet_legend_lauda.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("helmet_legend_piquet", PremiumStoreCategory.HistoricalLegendHelmetReplica,
            "Capacete Histórico Lenda — Tributo Nelson Piquet", "Nelson Piquet", 850,
            "assets/helmets_store/helmet_legend_piquet.glb", "Item Cosmético Histórico — Zero Pay-to-Win"),

        // Special Podium Celebrations
        new PremiumStoreCatalogItem("celebration_champagne_dive", PremiumStoreCategory.SpecialPodiumCelebration,
            "Comemoração Especial — Salto Histórico no Pódio", "Pódio Clássico", 450,
            "assets/characters/celebration_champagne_dive.glb", "Animação de Pódio — Zero Pay-to-Win"),
        new PremiumStoreCatalogItem("celebration_samba_flag", PremiumStoreCategory.SpecialPodiumCelebration,
            "Comemoração Especial — Volta da Vitória com Bandeira", "Volta da Vitória", 500,
            "assets/characters/celebration_victory_flag.glb", "Animação de Pódio — Zero Pay-to-Win"),

        // Exclusive Premium Vehicles (Strictly Time Trial Isolated — Hard-Blocked in Online Multiplayer!)
        new PremiumStoreCatalogItem("hyperion_valkyrie_track_pro", PremiumStoreCategory.ExclusiveTimeTrialVehicle,
            "Hyperion V12 AMR Track Prototype", "Protótipo Exclusivo Time Trial", 2_800,
            "assets/models_3d/collection_cars/hyperion_valkyrie_track_pro.glb", ExclusiveVehicleBadgePtBr),
        new PremiumStoreCatalogItem("milano_tipo_159_oro_edition", PremiumStoreCategory.ExclusiveTimeTrialVehicle,
            "Milano Tipo 159 Supercharged Oro Edition", "Edição Histórica Exclusiva Time Trial", 2_400,
            "assets/models_3d/collection_cars/milano_tipo_159_oro_edition.glb", ExclusiveVehicleBadgePtBr)
    };

    private readonly HashSet<string> _ownedItemIds = new(StringComparer.OrdinalIgnoreCase);
    public PremiumCurrencyVault Vault { get; }
    public IReadOnlyCollection<string> OwnedItemIds => _ownedItemIds;

    public EthicalPremiumStoreService(PremiumCurrencyVault vault)
    {
        ArgumentNullException.ThrowIfNull(vault);
        Vault = vault;
    }

    public PremiumStoreCatalogItem PurchaseItemWithPremiumCurrencyOnly(string itemId)
    {
        var item = Catalog.FirstOrDefault(i => string.Equals(i.ItemId, itemId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Item '{itemId}' não encontrado na Loja de Moeda Premium.");

        if (_ownedItemIds.Contains(item.ItemId))
            throw new InvalidOperationException($"Item '{item.DisplayNamePtBr}' já adquirido.");

        Vault.DebitForPremiumStoreItemOnly(item.PricePremiumCurrency);
        _ownedItemIds.Add(item.ItemId);
        return item;
    }

    public VehicleOrigin GetOwnedVehicleOrigin(string vehicleId)
    {
        var item = Catalog.FirstOrDefault(i =>
            i.Category == PremiumStoreCategory.ExclusiveTimeTrialVehicle &&
            string.Equals(i.ItemId, vehicleId, StringComparison.OrdinalIgnoreCase));

        if (item != null && _ownedItemIds.Contains(item.ItemId))
            return VehicleOrigin.PremiumCurrency;

        return VehicleOrigin.Unknown;
    }
}

/// <summary>
/// Strictly partitioned Time Trial Leaderboard manager enforcing <see cref="CompetitionPolicy.TimeTrialPool"/>:
/// Premium-Currency vehicles NEVER mix with Volkswagen Golf GTI (<c>standard_career_vehicles</c>) or standard F1 cars!
/// </summary>
public sealed class SegregatedTimeTrialLeaderboardService
{
    public const string OfficialF1PoolPrefix = "official_f1_season_";
    private readonly Dictionary<string, List<TimeTrialLapRecord>> _boards = new(StringComparer.Ordinal);

    public TimeTrialLapRecord SubmitTimeTrialLap(
        string playerName,
        string vehicleId,
        string circuitId,
        int lapTimeMilliseconds,
        VehicleOrigin origin,
        int? officialF1SeasonYear = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerName);
        ArgumentException.ThrowIfNullOrWhiteSpace(vehicleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(circuitId);
        if (lapTimeMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(lapTimeMilliseconds));

        string pool;
        if (officialF1SeasonYear.HasValue)
        {
            if (origin == VehicleOrigin.PremiumCurrency)
                throw new InvalidOperationException("Veículos de Moeda Premium não podem entrar em tabelas oficiais de F1.");
            pool = $"{OfficialF1PoolPrefix}{officialF1SeasonYear.Value}";
        }
        else
        {
            pool = CompetitionPolicy.TimeTrialPool(origin)
                ?? throw new InvalidOperationException("Origem de veículo desconhecida ou não verificada para Time Trial.");
        }

        string boardKey = $"{pool}::{circuitId.Trim().ToLowerInvariant()}::{vehicleId.Trim().ToLowerInvariant()}";
        string aggregatePoolKey = $"{pool}::{circuitId.Trim().ToLowerInvariant()}";

        var record = new TimeTrialLapRecord(playerName.Trim(), vehicleId.Trim(), circuitId.Trim().ToLowerInvariant(), lapTimeMilliseconds, pool);
        AddSorted(boardKey, record);
        AddSorted(aggregatePoolKey, record);
        return record;
    }

    public IReadOnlyList<TimeTrialLapRecord> GetPoolLeaderboard(string leaderboardPool, string circuitId)
    {
        string key = $"{leaderboardPool}::{circuitId.Trim().ToLowerInvariant()}";
        return _boards.TryGetValue(key, out var list) ? list : Array.Empty<TimeTrialLapRecord>();
    }

    private void AddSorted(string key, TimeTrialLapRecord rec)
    {
        if (!_boards.TryGetValue(key, out var list))
        {
            list = new List<TimeTrialLapRecord>();
            _boards[key] = list;
        }
        list.Add(rec);
        list.Sort((a, b) => a.LapTimeMilliseconds.CompareTo(b.LapTimeMilliseconds));
    }
}
