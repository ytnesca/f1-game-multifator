using System;
using System.Globalization;
using System.Linq;
using F1Sim.EconomySocial;
using F1SimCore.Physics.Streaming;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class CharacterAndHelmetEditor : PilotStudio
{
    private enum Tab { Identity, Features, Clothing, Helmet }

    protected override string Title => "Personalizar piloto";
    protected override string ReturnTo => "CareerHub";
    private static readonly string[] Designs = ["Faixa", "Chevron", "V invertido", "Dupla"];
    private Tab _tab = Tab.Helmet;
    private int _layer;
    private string? _birth;
    private static string Price(long amount) => $"CR$ {amount.ToString("N0", Br)}";

    protected override void Build()
    {
        if (App.Career == null)
        {
            Body.AddChild(Txt("Crie um piloto para personalizar as roupas e o capacete."));
            Body.AddChild(Btn("NewPilot", "Criar piloto", () => Go("CharacterCreationDobFirst"), true));
            return;
        }

        if (_birth == null)
        {
            Draft = App.Profile.Draft();
            _birth = Draft.BirthDate.ToString("dd/MM/yyyy", Br);
        }

        var economy = App.Career.LifeAndEconomy;
        var tabs = Row(Body);
        void Page(Tab tab, string name) => tabs.AddChild(Btn("Edit" + tab, name, () =>
        {
            _tab = tab;
            Rebuild();
        }, _tab == tab));
        Page(Tab.Identity, "Identidade");
        Page(Tab.Features, "Aparência");
        Page(Tab.Clothing, "Roupas");
        Page(Tab.Helmet, "Capacete");
        var balance = Txt(Price(economy.Wallet.Balance), 27, CreditGreen, true);
        balance.HorizontalAlignment = HorizontalAlignment.Right;
        balance.VerticalAlignment = VerticalAlignment.Center;
        tabs.AddChild(balance);
        string heading = _tab switch
        {
            Tab.Identity => "Dados do piloto",
            Tab.Features => "Traços do rosto",
            Tab.Clothing => "Guarda-roupa",
            _ => $"Capacete    /    Nível {economy.CurrentHelmetEditorTier}"
        };
        var form = Layout(heading, _tab == Tab.Helmet, economy.EquippedCasualClothingId);
        switch (_tab)
        {
            case Tab.Identity:
                Identity(form, true);
                var date = Entry("EditBirthDate", _birth, 10);
                date.TextChanged += value => _birth = value;
                var row = Row(form);
                Cell(row, "Data de nascimento", date);
                row.AddChild(Txt($"A correção deve preservar a estreia em {App.Career.DebutSeasonYear} e a idade entre 18 e 23 anos.", 20, Broadcast.Muted));
                break;
            case Tab.Features: Features(form); break;
            case Tab.Clothing: Wardrobe(form, economy); break;
            case Tab.Helmet: Helmet(form, economy); break;
        }

        Body.AddChild(Btn("SavePilot", "Salvar piloto e voltar à carreira", SavePilot, true));
        Status.Text = "Salve para aplicar as alterações de perfil e pintura. Compras e trocas de roupa são imediatas.";
    }

    private void SavePilot()
    {
        if (!HasName()) return;
        if (!DateOnly.TryParseExact(_birth?.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ||
            CompetitionPolicy.DebutSeason(date, Draft.DebutDraw) != App.Career!.DebutSeasonYear)
        {
            Status.Text = $"Confira o nascimento em Identidade. A estreia em {App.Career!.DebutSeasonYear} deve ser preservada.";
            return;
        }
        Draft.BirthDate = date;
        App.Profile = Draft;
        App.Save();
        Go(ReturnTo);
    }

    private void Wardrobe(Container form, CareerLifeAndEconomyHub economy)
    {
        foreach (var item in CareerLifeAndEconomyHub.ClothingCatalog)
        {
            bool owned = economy.OwnedClothingIds.Contains(item.ClothingId);
            bool worn = economy.EquippedCasualClothingId == item.ClothingId;
            var row = Row(form);
            var details = Broadcast.VBox(4);
            details.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(details);
            details.AddChild(Txt(item.NamePtBr, 22, Broadcast.White, true));
            details.AddChild(Txt($"{item.StyleCategory}   /   +{item.SocialEngagementBonus01 * 100:0}% de engajamento", 19, Broadcast.Muted));
            string action = worn ? "Em uso" : owned ? "Vestir" : $"Comprar   {Price(item.PriceCareerMoney)}";
            var button = Btn("Wear_" + item.ClothingId, action, () =>
            {
                economy.PurchaseAndEquipClothing(item.ClothingId);
                App.Record("clothing", item.ClothingId);
                Rebuild();
                Status.Text = $"Em uso   /   {item.NamePtBr}";
            });
            button.Disabled = worn || (!owned && economy.Wallet.Balance < item.PriceCareerMoney);
            button.CustomMinimumSize = new(266, 62);
            row.AddChild(button);
        }
    }

    private void Helmet(Container form, CareerLifeAndEconomyHub economy)
    {
        var tier = economy.GetCurrentHelmetEditorSpec();
        var palette = Draft.Palette;
        var layers = Draft.Layers;
        string[] finishes = tier.UnlocksMetallicAndCarbonFinishes
            ? ["Fosco", "Metálico", "Carbono"] : ["Fosco"];
        var materials = Row(form);
        ColorField(materials, 0, "Cor da base");
        SelectField(materials, "HelmetFinish", "Acabamento", finishes, Draft.HelmetFinish,
            finish => Draft.HelmetFinish = finish);

        var toolbar = Row(form);
        var slots = Enumerable.Range(1, layers.Count).Select(i => $"Camada {i:00}").ToArray();
        Pick(toolbar, "HelmetLayer", $"Camadas   {layers.Count}/{tier.MaxDecalLayers}",
            slots.Length == 0 ? ["Sem decalques"] : slots, _layer, index => { _layer = index; Rebuild(); })
            .Disabled = slots.Length == 0;
        var add = Btn("AddLayer", "+ Camada", () =>
        {
            _layer = layers.Count;
            layers.Add(new HelmetLayer(Designs[_layer % Designs.Length], 1 + _layer % (palette.Count - 1)));
            Rebuild();
        });
        var remove = Btn("RemoveLayer", "Remover", () =>
        {
            layers.RemoveAt(_layer);
            _layer = Math.Max(0, Math.Min(_layer, layers.Count - 1));
            Rebuild();
        });
        add.Disabled = layers.Count >= tier.MaxDecalLayers;
        remove.Disabled = layers.Count == 0;
        add.SizeFlagsVertical = remove.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        toolbar.AddChild(add);
        toolbar.AddChild(remove);

        if (layers.Count != 0)
        {
            var paint = Row(form);
            var layer = layers[_layer];
            SelectField(paint, "LayerDesign", "Desenho", Designs, layer.Design,
                value => layers[_layer] = layers[_layer] with { Design = value });
            var colors = Enumerable.Range(0, palette.Count).Select(i => i == 0 ? "Base" : $"Cor {i + 1:00}").ToList();
            if (palette.Count < tier.MaxColorSlots) colors.Add("+ Nova cor");
            Pick(paint, "LayerColor", $"Paleta   {palette.Count}/{tier.MaxColorSlots}", colors.ToArray(), layer.ColorSlot, i =>
            {
                if (i == palette.Count) palette.Add("F7BB35");
                layers[_layer] = layers[_layer] with { ColorSlot = i };
                Rebuild();
            });
            ColorField(paint, layer.ColorSlot, "Editar cor");
        }

        if (tier.TierLevel == CareerLifeAndEconomyHub.HelmetEditorTiers.Count)
        {
            form.AddChild(Txt("Nível máximo do editor alcançado.", 22, CreditGreen, true));
            return;
        }
        var next = CareerLifeAndEconomyHub.HelmetEditorTiers[tier.TierLevel];
        var upgrade = Btn("HelmetUpgrade",
            $"Nível {next.TierLevel}    •    {next.MaxColorSlots} cores e {next.MaxDecalLayers} camadas    /    {Price(next.UpgradeCostCareerMoney)}",
            () =>
            {
                economy.UpgradeHelmetEditorNextTier();
                App.Record("helmet");
                Rebuild();
                Status.Text = next.NamePtBr;
            });
        upgrade.Disabled = economy.Wallet.Balance < next.UpgradeCostCareerMoney;
        form.AddChild(upgrade);
    }

    private void ColorField(Container row, int slot, string label)
    {
        var color = new ColorPickerButton
        {
            Name = slot == 0 && label == "Cor da base" ? "BaseColor" : "DecalColor",
            FocusMode = FocusModeEnum.None, EditAlpha = false, Color = new Color(Draft.Palette[slot])
        };
        color.ColorChanged += next =>
        {
            Draft.Palette[slot] = next.ToHtml(false);
            Draft.CustomHelmetPreset = "Personalizado";
            Redraw();
        };
        Cell(row, label, color);
    }
}
