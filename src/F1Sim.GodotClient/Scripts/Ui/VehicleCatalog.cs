using System;
using System.Collections.Generic;
using System.Linq;
using F1Sim.EconomySocial;
using F1Sim.StorePremium;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Config;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Unowned vehicles can be inspected. Admission is checked separately before driving.</summary>
public static class VehicleCatalog
{
    public static IEnumerable<(string Id, string Label)> List(GameAppState app)
    {
        yield return ("formula", $"Monoposto   /   {Resolve(app, "formula").IpSafeCarName}");
        foreach (var item in CareerLifeAndEconomyHub.SalaryVehicleDealership)
            yield return (item.VehicleId, $"Concessionária   /   {item.DisplayName}");
        foreach (var gift in TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog)
            yield return (gift.GiftCarId, $"Prêmio   /   {gift.DisplayName}");
        foreach (var item in EthicalPremiumStoreService.Catalog)
            if (item.Category == PremiumStoreCategory.ExclusiveTimeTrialVehicle)
                yield return (item.ItemId, $"Premium   /   {item.DisplayNamePtBr}");
    }

    public static EraPhysicsConfig Resolve(GameAppState app, string vehicleId)
    {
        var db = app.Repository;
        if (vehicleId == "formula")
        {
            var teams = db.GetSeason(app.Year).Constructors;
            string teamId = teams[Math.Clamp(app.TeamIndex, 0, teams.Count - 1)].ConstructorId;
            return db.BuildAnnualProportionalCarConfig(app.Year, teamId);
        }

        foreach (var model in CareerLifeAndEconomyHub.SalaryVehicleDealership)
        {
            if (model.VehicleId != vehicleId) continue;
            var spec = model.BuildPhysicsSpec();
            spec.IpSafeCarName = model.DisplayName;
            if (!model.IsFrontWheelDrive) spec.PrimaryLiveryHex = 0x2B82E0;
            return spec;
        }

        foreach (var gift in TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog)
        {
            if (gift.GiftCarId != vehicleId) continue;
            var spec = db.BuildAnnualProportionalCarConfig(gift.ModelOriginYear, gift.RequiredConstructorId);
            spec.EraId = vehicleId;
            spec.IpSafeCarName = gift.DisplayName;
            return spec;
        }

        var exclusive = EthicalPremiumStoreService.Catalog.FirstOrDefault(item =>
            item.ItemId == vehicleId && item.Category == PremiumStoreCategory.ExclusiveTimeTrialVehicle)
            ?? throw new ArgumentException("Veículo desconhecido na coleção.", nameof(vehicleId));
        // The premium service supplies a catalog, not physics. Use dedicated client profiles
        // based on the existing supercharged historical car and the naturally aspirated RWD.
        bool vintage = vehicleId == "milano_tipo_159_oro_edition";
        var prototype = vintage ? db.BuildAnnualProportionalCarConfig(1951, "alfa") :
            CareerLifeAndEconomyHub.SalaryVehicleDealership.Single(m => m.VehicleId == "stuttgart_gt_clubsport").BuildPhysicsSpec();
        prototype.EraId = vehicleId;
        prototype.IpSafeCarName = prototype.EraTitlePtBr = exclusive.DisplayNamePtBr;
        prototype.PrimaryLiveryHex = vintage ? 0xD59B37u : 0x138075u;
        prototype.SecondaryLiveryHex = vintage ? 0x901F18u : 0xD1FF42u;
        if (!vintage)
        {
            prototype.EngineLayoutLabel = "V12";
            prototype.EngineCylinderCount = 12;
            prototype.DryMassKg = 1150;
            prototype.MaxRpm = 10300f;
            prototype.TorqueCurveRpmNm = [[900, 225], [3000, 450], [6500, 615], [8800, 650], [10300, 570]];
            prototype.BaseClFront = 0.98f;
            prototype.BaseClRear = 1.30f;
            prototype.BaseCd = 0.49f;
            prototype.AllowedTireCompounds = [TireCompoundType.Soft, TireCompoundType.Medium, TireCompoundType.Hard];
            prototype.DefaultTireCompound = TireCompoundType.Medium;
        }
        return prototype;
    }
}
