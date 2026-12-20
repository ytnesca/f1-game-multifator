using System;
using System.Globalization;
using System.Linq;
using F1Sim.Core;
using F1Sim.ModularDownload;
using F1Sim.StorePremium;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Inspection is open to everyone. Only an eligible choice is committed to the grid.</summary>
public partial class CarSelection : StudioPage
{
    protected override string Title => "Garagem e pneus";
    protected override string ReturnTo => App.GarageReturn;
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private readonly GarageTurntable _view = new() { Name = "GarageView", CustomMinimumSize = new(0, 365),
        SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly Label _name = Txt("", 30, Broadcast.White, true);
    private readonly Label _description = Txt("", 21, Broadcast.Muted);
    private VBoxContainer _setup = null!;
    private float _opening;

    protected override void Build()
    {
        var cars = VehicleCatalog.List(App).ToArray();
        int initial = Math.Max(0, Array.FindIndex(cars, car => car.Id == App.VehicleId));
        _opening = Math.Clamp(App.DuctOpening, 0, 1);
        var layout = Broadcast.HBox(22);
        Body.AddChild(layout);
        var inspection = Card(layout, 1.42f);
        _setup = Card(layout);
        SessionFields.Choice(inspection, "Veículo", "GarageVehicle", cars.Select(car => car.Label),
            initial, index => Inspect(cars[index].Id));
        inspection.AddChild(_name);
        inspection.AddChild(_description);
        inspection.AddChild(_view);
        var controls = Broadcast.HBox(12);
        inspection.AddChild(controls);
        controls.AddChild(Txt("Arraste para girar e inclinar.", 20, Broadcast.Muted));
        controls.AddChild(Btn("GarageReset", "Centralizar", _view.ResetView));
        Inspect(cars[initial].Id);
    }

    private void Inspect(string id)
    {
        foreach (var item in _setup.GetChildren())
        {
            _setup.RemoveChild(item);
            item.QueueFree();
        }

        var spec = VehicleCatalog.Resolve(App, id);
        if (id == "formula")
        {
            var team = App.Repository.GetSeason(App.Year).Constructors[App.TeamIndex];
            var presentation = App.Mods.ResolveSeasonTeamOverlay(App.Year, team);
            spec.IpSafeCarName = $"{presentation.DisplayConstructorName} {presentation.DisplayChassisCode}";
            spec.PrimaryLiveryHex = presentation.PrimaryLiveryHex;
            spec.SecondaryLiveryHex = presentation.SecondaryLiveryHex;
        }
        _view.Display(spec, id);
        _name.Text = spec.IpSafeCarName;
        string drive = spec.FrontWheelDrive ? "Tração dianteira" : "Tração traseira";
        _description.Text = $"{drive}     /     {spec.DryMassKg:0} kg a seco     /     {spec.MaxRpm.ToString("N0", Pt)} rpm";

        bool premium = EthicalPremiumStoreService.Catalog.Any(item => item.ItemId == id &&
            item.Category == PremiumStoreCategory.ExclusiveTimeTrialVehicle);
        bool historic = id == "formula" || TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog
            .Any(gift => gift.GiftCarId == id) || id == "milano_tipo_159_oro_edition";
        bool allowedMode = id == "formula" || (ReturnTo != "CareerHub" && App.Mode == SessionGameMode.TimeTrial);
        bool owned = App.CanDrive(id);
        if (premium)
            _setup.AddChild(Txt(EthicalPremiumStoreService.ExclusiveVehicleBadgePtBr, 20, new Color("F1C40F"), true));

        var round = App.Repository.GetCalendar(App.Year).Rounds[App.RoundIndex];
        var brand = TireSupplierSpec.Get(spec.TireSupplier);
        var supplier = Broadcast.HBox(12);
        _setup.AddChild(supplier);
        supplier.AddChild(new ColorRect { CustomMinimumSize = new(7, 32), Color = Color.FromHtml($"{brand.BrandAccentHex:X6}") });
        string manufacturer = spec.TireSupplier == TireSupplierType.Generic ? "Pneu de série" : spec.TireSupplier.ToString();
        supplier.AddChild(Txt($"{manufacturer}    /    {round.Locality}", 25, Broadcast.White, true));

        // A reward retains its own homologation year, even when driven on a modern circuit.
        var weekend = historic ? App.Repository.GetWeekendTireAllocation(spec.YearStart, round.CircuitId) : null;
        var season = weekend == null ? null :
            HistoricalSeasonRepository.GetSeasonTireAllocation(spec.YearStart, weekend.TrackAbrasion01);
        var options = (weekend?.WeekendSelectableCompounds ?? spec.AllowedTireCompounds)
            .Where(spec.AllowedTireCompounds.Contains).Distinct().ToArray();
        if (options.Length == 0) options = [spec.DefaultTireCompound];
        if (season != null)
            _setup.AddChild(Txt($"{season.SeasonYear}   /   {season.SeasonAllowedCompounds.Count} opções anuais   /   Abrasão {season.TrackAbrasion01:0%}", 20, Broadcast.Muted));

        TireCompoundType Role(TireCompoundType compound) =>
            compound == weekend?.WeekendSoftCompound ? TireCompoundType.Soft :
            compound == weekend?.WeekendMediumCompound ? TireCompoundType.Medium :
            compound == weekend?.WeekendHardCompound ? TireCompoundType.Hard : compound;
        string NameOf(TireCompoundType compound) => compound == Role(compound)
            ? RaceHud.CompoundName(compound)
            : $"{RaceHud.CompoundName(compound)}   /   {RaceHud.CompoundName(Role(compound))}";

        var preferred = App.Weather switch
        {
            WeatherCondition.HeavyRain => TireCompoundType.ExtremeWet,
            WeatherCondition.LightDrizzle => TireCompoundType.Intermediate,
            _ => spec.DefaultTireCompound
        };
        int initial = Math.Max(0, Array.IndexOf(options,
            id == App.VehicleId ? App.SelectedCompound ?? preferred : preferred));
        var selected = options[initial];
        var window = Txt("", 21, Broadcast.White, true);
        var stripe = new ColorRect { CustomMinimumSize = new(7, 25) };
        void SelectTire(int index)
        {
            selected = options[index];
            var tire = TireCompoundSpec.Get(selected);
            stripe.Color = Color.FromHtml($"{TireCompoundSpec.Get(Role(selected)).SidewallColorHex:X6}");
            _view.SetStripe(stripe.Color);
            window.Text = $"Janela ideal     {tire.OptTempMinC:F0} – {tire.OptTempMaxC:F0} °C";
        }
        SessionFields.Choice(_setup, "Composto para a etapa", "GarageCompound", options.Select(NameOf), initial, SelectTire);
        var thermal = Broadcast.HBox(12);
        thermal.AddChild(stripe);
        thermal.AddChild(window);
        _setup.AddChild(thermal);
        SelectTire(initial);
        _setup.AddChild(new ColorRect { Color = Broadcast.Line, CustomMinimumSize = new(0, 2) });
        Metric("Geração de calor", spec.TireHeatGenerationScale.ToString("0.0%", Pt));
        float bias = spec.FrontRearThermalBias;
        string axle = bias > 0 ? "Dianteiro" : "Traseiro";
        Metric("Viés por eixo", bias == 0 ? "Neutro" : $"{axle}   {MathF.Abs(bias).ToString("0.0%", Pt)}");
        Metric("Eficiência dos dutos", spec.TireCoolingDuctEfficiency.ToString("0.0%", Pt));
        var value = Metric("Abertura dos dutos", _opening.ToString("0%", Pt));
        var slider = new HSlider { Name = "GarageDuct", MinValue = 0, MaxValue = 1, Step = 0.01,
            Value = _opening, FocusMode = FocusModeEnum.None, CustomMinimumSize = new(0, 46),
            SizeFlagsHorizontal = SizeFlags.ExpandFill };
        slider.ValueChanged += v =>
        {
            _opening = (float)v;
            value.Text = _opening.ToString("0%", Pt);
        };
        var adjust = Broadcast.HBox(16);
        adjust.AddChild(slider);
        adjust.AddChild(Btn("GarageNeutral", "Neutro   50%", () => slider.Value = 0.5));
        _setup.AddChild(adjust);
        _setup.AddChild(Txt("Abrir os dutos aumenta o resfriamento e o arrasto.", 19, Broadcast.Muted));

        var apply = Btn("GarageApply", ReturnTo is "PremiumStore" or "TrophyAndVehicleCollection"
            ? "Preparar Time Trial" : "Aplicar configuração", () =>
        {
            if (!allowedMode || !App.CanDrive(id)) return;
            App.VehicleId = id;
            App.SelectedCompound = selected;
            App.DuctOpening = _opening;
            if (ReturnTo == "CareerHub") App.SaveCareerGarage();
            Go(ReturnTo is "PremiumStore" or "TrophyAndVehicleCollection" ? "SessionStepWizard" : ReturnTo);
        }, true);
        apply.Disabled = !allowedMode || !owned;
        _setup.AddChild(apply);
        Status.Text = !owned ? "Somente inspeção. Este veículo ainda não está na sua coleção." :
            !allowedMode ? "Para dirigir um veículo da coleção, selecione Time Trial." :
            "A configuração será aplicada ao carro na próxima largada.";
    }

    private Label Metric(string label, string value)
    {
        var row = Broadcast.HBox(8);
        row.AddChild(Txt(label, 22, Broadcast.Muted));
        var reading = Broadcast.Text(value, 22, Broadcast.White, true);
        row.AddChild(reading);
        _setup.AddChild(row);
        return reading;
    }
}
